using System.IO.Compression;
using System.Net;
using Treetop.Core;

namespace Treetop.Tests;

/// <summary>Azure DevOps as far as Treetop asks it, answered from here.</summary>
internal sealed class FakeAzure : HttpMessageHandler
{
    public List<(Uri Uri, bool WithToken)> Asked { get; } = [];
    public bool Breaks { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
    {
        var uri = request.RequestUri!;
        Asked.Add((uri, request.Headers.Authorization is not null));
        if (Breaks)
            return Task.FromResult(new HttpResponseMessage { Content = new StreamContent(new Broken()) });
        if (uri.Host == "elsewhere.blob.core.windows.net")
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(Zip("drop/Server/Server.exe", "drop/readme.txt")) });
        var path = uri.AbsolutePath;
        if (path.EndsWith("/_apis/build/definitions") || path.EndsWith("/_apis/projects"))
            return Json("""{"value":[{"id":7,"name":"product ci"}]}""");
        if (path.EndsWith("/_apis/build/builds"))
            return Json("""{"value":[{"id":12,"buildNumber":"4.2.7"},{"id":11,"buildNumber":"4.2.6"}]}""");
        if (path.EndsWith("/artifacts"))
            return Json("""{"value":[{"name":"drop","resource":{"downloadUrl":"https://artprod.artifacts.visualstudio.com/x/content?format=zip"}}]}""");
        var there = new HttpResponseMessage(HttpStatusCode.Redirect);
        there.Headers.Location = new("https://elsewhere.blob.core.windows.net/file.zip");
        return Task.FromResult(there);
    }

    private static Task<HttpResponseMessage> Json(string text) => Task.FromResult(new HttpResponseMessage { Content = new StringContent(text) });

    private static byte[] Zip(params string[] files)
    {
        var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var file in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(file).Open());
                writer.Write(file);
            }
        return bytes.ToArray();
    }

    /// <summary>A connection that drops while the answer is read.</summary>
    private sealed class Broken : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken stop = default) => throw new IOException("dropped");
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken stop) => throw new IOException("dropped");
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("dropped");
    }
}

public class AzureTests
{
    private readonly FakeAzure _azure = new();
    private readonly Rule _rule = new() { Folder = "4.2", Pipeline = "product ci", Branch = "release/4.2", Tag = "ok", Artifact = "drop" };

    private AzureClient Client() => new(new HttpClient(_azure), "contoso", "My Product", "secret");

    [Fact]
    public async Task Runs_are_asked_for_with_the_rules_filters()
    {
        Assert.Equal([(12, "4.2.7"), (11, "4.2.6")], await Client().Find(_rule, TestContext.Current.CancellationToken));
        var asked = _azure.Asked[^1].Uri.AbsoluteUri;
        Assert.StartsWith("https://dev.azure.com/contoso/My%20Product/_apis/build/builds?definitions=7&", asked);
        Assert.Contains("branchName=refs%2Fheads%2Frelease%2F4.2", asked);
        Assert.Contains("tagFilters=ok", asked);
    }

    [Fact]
    public async Task The_lists_to_pick_from()
    {
        var stop = TestContext.Current.CancellationToken;
        Assert.Equal(["product ci"], await Client().Pipelines(stop));
        Assert.Equal(["drop"], await Client().Artifacts("product ci", stop));
        Assert.Equal(["product ci"], await AzureClient.Projects(new HttpClient(_azure), "contoso", "secret", stop));
        Assert.Equal("https://dev.azure.com/contoso/_apis/projects?$top=500&api-version=7.1", _azure.Asked[^1].Uri.AbsoluteUri);
    }

    [Fact]
    public async Task A_token_is_tried_on_the_first_project()
    {
        Assert.True(await AzureClient.MayReadBuilds(new HttpClient(_azure), "contoso", "secret", TestContext.Current.CancellationToken));
        Assert.Equal("contoso", AzureClient.Organization("https://dev.azure.com/contoso/"));
        Assert.Equal("contoso", AzureClient.Organization("contoso"));
        Assert.Null(AzureClient.Organization("https://example.com"));
    }

    [Fact]
    public async Task An_artifact_is_unpacked_and_the_token_stays_with_Azure_DevOps()
    {
        var folder = Path.Combine(Directory.CreateTempSubdirectory("treetop").FullName, "4.2.7");
        Directory.CreateDirectory(folder);
        await Client().Fetch(12, _rule, folder, new Progress<int>(), TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(folder, "Server", "Server.exe")));
        Assert.False(File.Exists(folder + ".zip"));
        Assert.All(_azure.Asked, a => Assert.Equal(!a.Uri.Host.EndsWith("windows.net"), a.WithToken));
    }

    [Fact]
    public async Task A_connection_that_drops_is_a_problem_and_not_a_crash()
    {
        _azure.Breaks = true;
        await Assert.ThrowsAsync<AzureException>(() => Client().Find(_rule, TestContext.Current.CancellationToken));
    }
}
