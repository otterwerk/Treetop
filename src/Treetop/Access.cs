using OtterKit.App;

namespace Treetop;

/// <summary>The saved tokens and the way to Azure DevOps. The tests have their own.</summary>
internal interface IAccess
{
    IReadOnlyList<SavedToken> Saved();
    string? Read(SavedToken token);
    bool Save(SavedToken token, string secret);
    void Forget(SavedToken token);
    Task<IBuildSource> Connect(string organization, string project, string secret);
    Task<IReadOnlyList<string>> Projects(string organization, string secret);
    Task<bool?> MayReadBuilds(string organization, string secret);
}

internal sealed class Access : IAccess
{
    private readonly HttpClient _http = AzureClient.Web();

    public IReadOnlyList<SavedToken> Saved() => AzureTokens.Works() ? AzureTokens.All() : [];
    public string? Read(SavedToken token) => AzureTokens.Works() ? AzureTokens.Read(token.App, token.Organization) : null;
    public bool Save(SavedToken token, string secret) => AzureTokens.Works() && AzureTokens.Write(token.App, token.Organization, secret);
    public void Forget(SavedToken token)
    {
        if (AzureTokens.Works())
            AzureTokens.Delete(token.App, token.Organization);
    }

    public Task<IReadOnlyList<string>> Projects(string organization, string secret) =>
        AzureClient.Projects(_http, organization, secret, CancellationToken.None);

    public Task<bool?> MayReadBuilds(string organization, string secret) =>
        AzureClient.MayReadBuilds(_http, organization, secret, CancellationToken.None);

    public async Task<IBuildSource> Connect(string organization, string project, string secret)
    {
        var client = new AzureClient(_http, organization, project, secret);
        await client.Check(CancellationToken.None);
        return client;
    }
}
