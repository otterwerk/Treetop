using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Treetop.Core;

public sealed class AzureException(string message) : Exception(message);

/// <summary>What Treetop asks Azure DevOps. It only reads.</summary>
public sealed partial class AzureClient : IBuildSource
{
    private const string Version = "api-version=7.1";
    private readonly HttpClient _http;
    private readonly string _root;
    private readonly AuthenticationHeaderValue _key;

    public AzureClient(HttpClient http, string organization, string project, string token)
    {
        if (!Name().IsMatch(organization))
            throw new ArgumentException("Not the name of an organization", nameof(organization));
        (_http, _root) = (http, $"https://dev.azure.com/{organization}/{Uri.EscapeDataString(project)}/_apis/build/");
        _key = new("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + token.Trim())));
    }

    /// <summary>Redirects are followed by hand, so the token never leaves Azure DevOps.</summary>
    public static HttpClient Web() => new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>
    /// Organization and project out of what someone pastes: an address like https://dev.azure.com/contoso/Product,
    /// or "contoso/Product".
    /// </summary>
    public static (string Organization, string Project)? Place(string text)
    {
        text = text.Trim().TrimEnd('/');
        if (!text.Contains("://") && !text.Contains("dev.azure.com") && !text.Contains(".visualstudio.com"))
            text = "https://dev.azure.com/" + text;
        else if (!text.Contains("://"))
            text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            return null;
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToList();
        string? organization = null;
        if (uri.Host.Equals("dev.azure.com", StringComparison.OrdinalIgnoreCase) && parts.Count >= 2)
            (organization, parts) = (parts[0], parts[1..]);
        else if (uri.Host.EndsWith(".visualstudio.com", StringComparison.OrdinalIgnoreCase) && parts.Count >= 1)
            organization = uri.Host.Split('.')[0];
        return organization is not null && Name().IsMatch(organization) ? (organization, parts[0]) : null;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9\-]*$")]
    private static partial Regex Name();

    private static bool Trusted(Uri uri) => uri.Scheme == "https"
        && (uri.Host == "dev.azure.com" || uri.Host.EndsWith(".dev.azure.com") || uri.Host.EndsWith(".visualstudio.com"));

    private async Task<HttpResponseMessage> Get(Uri uri, CancellationToken stop)
    {
        for (var hop = 0; hop < 5; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (Trusted(uri))
                request.Headers.Authorization = _key;
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                throw new AzureException(Texts.T("Azure DevOps can't be reached.", "Azure DevOps ist nicht erreichbar."));
            }
            if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.RedirectKeepVerb or HttpStatusCode.SeeOther
                && response.Headers.Location is { } next)
            {
                var to = new Uri(uri, next);
                // A token that doesn't work is sent to a sign-in page.
                if (!to.AbsolutePath.Contains("_signin") && !to.Host.StartsWith("login.") && to.Scheme == "https")
                {
                    response.Dispose();
                    uri = to;
                    continue;
                }
            }
            if (response.StatusCode == HttpStatusCode.OK)
                return response;
            var code = response.StatusCode;
            response.Dispose();
            throw new AzureException(code switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.NonAuthoritativeInformation or HttpStatusCode.Redirect =>
                    Texts.T("The token doesn't work. It may have run out.", "Der Token funktioniert nicht. Vielleicht ist er abgelaufen."),
                HttpStatusCode.Forbidden => Texts.T("The token may not read builds. It needs \"Build: Read\".", "Der Token darf keine Builds lesen. Er braucht „Build: Read“."),
                HttpStatusCode.NotFound => Texts.T("Azure DevOps doesn't know this organization or project.", "Azure DevOps kennt diese Organisation oder dieses Projekt nicht."),
                _ => Texts.T($"Azure DevOps answered {(int)code}.", $"Azure DevOps hat mit {(int)code} geantwortet."),
            });
        }
        throw new AzureException(Texts.T("Azure DevOps keeps redirecting.", "Azure DevOps leitet immer weiter."));
    }

    private Task<IReadOnlyList<JsonNode>> Ask(string path, CancellationToken stop) => AskAt(new(_root + path), stop);

    private async Task<IReadOnlyList<JsonNode>> AskAt(Uri address, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var response = await Get(address, limit.Token).ConfigureAwait(false);
            var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false));
            return (answer?["value"] as JsonArray)?.OfType<JsonNode>().ToList() ?? [];
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            // The connection dropped while the answer was read.
            throw new AzureException(Texts.T("Azure DevOps can't be reached.", "Azure DevOps ist nicht erreichbar."));
        }
        catch (System.Text.Json.JsonException)
        {
            throw new AzureException(Texts.T("Azure DevOps sent something unreadable.", "Azure DevOps hat etwas Unlesbares geschickt."));
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            throw new AzureException(Texts.T("Azure DevOps doesn't answer.", "Azure DevOps antwortet nicht."));
        }
    }

    /// <summary>Asks for something small, to see that the token works.</summary>
    public Task Check(CancellationToken stop) => Ask($"definitions?$top=1&{Version}", stop);

    /// <summary>The projects of an organization. A token may be too narrow for this list.</summary>
    public static async Task<IReadOnlyList<string>> Projects(HttpClient http, string organization, string token, CancellationToken stop)
    {
        var client = new AzureClient(http, organization, "any", token);
        var projects = await client.AskAt(new($"https://dev.azure.com/{organization}/_apis/projects?$top=500&{Version}"), stop).ConfigureAwait(false);
        return Names(projects.Select(p => p["name"]?.ToString()));
    }

    /// <summary>
    /// Whether a token may read builds, asked with the organization's first project. Null when it can't be told yet,
    /// because the token may not list the projects.
    /// </summary>
    public static async Task<bool?> MayReadBuilds(HttpClient http, string organization, string token, CancellationToken stop)
    {
        IReadOnlyList<string> projects;
        try
        {
            projects = await Projects(http, organization, token, stop).ConfigureAwait(false);
        }
        catch (AzureException)
        {
            return null;
        }
        if (projects.Count == 0)
            return null;
        try
        {
            await new AzureClient(http, organization, projects[0], token).Check(stop).ConfigureAwait(false);
            return true;
        }
        catch (AzureException)
        {
            return false;
        }
    }

    /// <summary>The organization out of its address, like https://dev.azure.com/contoso, or out of its name.</summary>
    public static string? Organization(string text) => Place(text.Trim().TrimEnd('/') + "/any") is { } at ? at.Organization : null;

    private static IReadOnlyList<string> Names(IEnumerable<string?> names) =>
        [.. names.OfType<string>().Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    public async Task<IReadOnlyList<string>> Pipelines(CancellationToken stop) =>
        Names((await Ask($"definitions?$top=1000&{Version}", stop).ConfigureAwait(false)).Select(d => d["name"]?.ToString()));

    private async Task<IReadOnlyList<JsonNode>> Newest(string pipeline, string filter, CancellationToken stop)
    {
        var pipelines = await Ask($"definitions?name={Uri.EscapeDataString(pipeline.Trim())}&{Version}", stop).ConfigureAwait(false);
        return pipelines.Count == 0 ? []
            : await Ask($"builds?definitions={(int)pipelines[0]["id"]!}&queryOrder=finishTimeDescending&{filter}&{Version}", stop).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> Branches(string pipeline, CancellationToken stop) =>
        Names((await Newest(pipeline, "$top=200", stop).ConfigureAwait(false))
            .Select(r => r["sourceBranch"]?.ToString())
            .Select(b => b?.StartsWith("refs/heads/") == true ? b["refs/heads/".Length..] : b));

    public async Task<IReadOnlyList<string>> Tags(string pipeline, CancellationToken stop) =>
        Names((await Newest(pipeline, "$top=200", stop).ConfigureAwait(false))
            .SelectMany(r => r["tags"] as JsonArray ?? []).Select(t => t?.ToString()));

    public async Task<IReadOnlyList<string>> Artifacts(string pipeline, CancellationToken stop)
    {
        var runs = await Newest(pipeline, "statusFilter=completed&resultFilter=succeeded&$top=1", stop).ConfigureAwait(false);
        return runs.Count == 0 ? []
            : Names((await Ask($"builds/{(int)runs[0]["id"]!}/artifacts?{Version}", stop).ConfigureAwait(false)).Select(a => a["name"]?.ToString()));
    }

    public async Task<IReadOnlyList<(int Run, string Name)>> Find(Rule rule, CancellationToken stop)
    {
        var pipelines = await Ask($"definitions?name={Uri.EscapeDataString(rule.Pipeline.Trim())}&{Version}", stop).ConfigureAwait(false);
        if (pipelines.Count == 0)
            throw new AzureException(Texts.T($"There is no pipeline called {rule.Pipeline}.", $"Es gibt keine Pipeline namens {rule.Pipeline}."));
        var query = $"builds?definitions={(int)pipelines[0]["id"]!}&statusFilter=completed&resultFilter=succeeded&queryOrder=finishTimeDescending&$top={Math.Max(1, rule.Keep)}";
        if (rule.Branch.Trim() is { Length: > 0 } branch)
            query += "&branchName=" + Uri.EscapeDataString(branch.StartsWith("refs/") ? branch : "refs/heads/" + branch);
        if (rule.Tag.Trim() is { Length: > 0 } tag)
            query += "&tagFilters=" + Uri.EscapeDataString(tag);
        var runs = await Ask($"{query}&{Version}", stop).ConfigureAwait(false);
        return [.. runs.Select(r => ((int)r["id"]!, r["buildNumber"]?.ToString() ?? r["id"]!.ToString()))];
    }

    public async Task Fetch(int run, Rule rule, string folder, IProgress<int> percent, CancellationToken stop)
    {
        var artifacts = await Ask($"builds/{run}/artifacts?{Version}", stop).ConfigureAwait(false);
        var wanted = rule.Artifact.Trim();
        // Without a name, the only artifact of the run is meant.
        var artifact = wanted.Length == 0 && artifacts.Count == 1 ? artifacts[0]
            : artifacts.FirstOrDefault(a => string.Equals(a["name"]?.ToString(), wanted, StringComparison.OrdinalIgnoreCase));
        if (artifact?["resource"]?["downloadUrl"]?.ToString() is not { } address || !Uri.TryCreate(address, UriKind.Absolute, out var uri) || !Trusted(uri))
            throw new AzureException(Texts.T($"The run has no artifact called {wanted}.", $"Der Lauf hat kein Artefakt namens {wanted}."));
        var name = artifact["name"]!.ToString();
        var zip = folder + ".zip";
        try
        {
            using (var response = await Get(uri, stop).ConfigureAwait(false))
            {
                var total = response.Content.Headers.ContentLength
                    ?? (long.TryParse(artifact["resource"]?["properties"]?["artifactsize"]?.ToString(), out var size) ? size : 0);
                await using var from = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
                await using var to = File.Create(zip);
                var buffer = new byte[1 << 20];
                long done = 0;
                var shown = -1;
                for (int read; (read = await from.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0;)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read), stop).ConfigureAwait(false);
                    done += read;
                    var now = total > 0 ? (int)Math.Min(99, done * 100 / total) : 0;
                    if (now != shown)
                        percent.Report(shown = now);
                }
            }
            await Task.Run(() => Unpack(zip, folder, name), stop).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(zip);
        }
    }

    /// <summary>Azure puts everything into a folder named like the artifact. That level is left out.</summary>
    public static void Unpack(string zip, string folder, string artifact)
    {
        using var archive = ZipFile.OpenRead(zip);
        var prefix = artifact + "/";
        var inside = archive.Entries.All(e => e.FullName.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        foreach (var entry in archive.Entries)
        {
            var path = entry.FullName.Replace('\\', '/');
            if (inside)
                path = path[prefix.Length..];
            if (path.Length == 0 || path.EndsWith('/'))
                continue;
            var target = Path.GetFullPath(Path.Combine(root, path));
            if (!target.StartsWith(root, StringComparison.Ordinal))
                throw new IOException("The archive reaches outside its folder.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }
}
