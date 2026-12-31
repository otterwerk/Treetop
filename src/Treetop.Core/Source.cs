namespace Treetop.Core;

/// <summary>Where builds come from and how they get onto the disk.</summary>
public interface IBuildSource
{
    /// <summary>The newest successful runs a rule matches, newest first.</summary>
    Task<IReadOnlyList<(int Run, string Name)>> Find(Rule rule, CancellationToken stop);

    /// <summary>Downloads the rule's artifact of one run into <paramref name="folder"/>.</summary>
    Task Fetch(int run, Rule rule, string folder, IProgress<int> percent, CancellationToken stop);
}

/// <summary>The folders of the builds. Treetop only ever deletes folders it made itself.</summary>
public static class Folders
{
    private const string Mark = ".treetop";

    /// <summary>A name that can be a folder, or null. Nothing that points elsewhere.</summary>
    public static string? Safe(string name)
    {
        var safe = string.Concat(name.Trim().Select(c => c < ' ' || "<>:\"/\\|?*".Contains(c) ? '-' : c)).TrimEnd('.', ' ');
        return safe.Length == 0 ? null : safe;
    }

    public static string Of(string root, string line, string name) =>
        Path.Combine(root, Safe(line) ?? "builds", Safe(name) ?? "build");

    public static bool IsOurs(string folder) => File.Exists(Path.Combine(folder, Mark));

    /// <summary>Downloads next to the folder first, so a half download is never taken for a build.</summary>
    public static async Task Make(string folder, Func<string, Task> fill)
    {
        if (Directory.Exists(folder) && !IsOurs(folder))
            throw new IOException(Texts.T($"The folder {folder} is already there and is not Treetop's.", $"Den Ordner {folder} gibt es schon, und er ist nicht von Treetop."));
        var part = folder + ".part";
        Remove(part, evenUnmarked: true);
        Directory.CreateDirectory(part);
        try
        {
            await fill(part);
            File.WriteAllText(Path.Combine(part, Mark), "");
            Remove(folder);
            Directory.Move(part, folder);
        }
        finally
        {
            Remove(part, evenUnmarked: true);
        }
    }

    public static void Remove(string folder, bool evenUnmarked = false)
    {
        if (Directory.Exists(folder) && (evenUnmarked || IsOurs(folder)))
            Directory.Delete(folder, recursive: true);
    }
}
