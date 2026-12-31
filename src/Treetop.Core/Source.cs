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

    /// <summary>
    /// Your own files, which are copied over a build: first those for all, then those of its release line.
    /// </summary>
    public static string MyFiles(string root, string? line = null) => Path.Combine(root, "_my-files", line is null ? "all" : Safe(line) ?? "builds");

    public static void CopyMyFiles(string root, string line, string into)
    {
        foreach (var from in new[] { MyFiles(root), MyFiles(root, line) })
        {
            if (!Directory.Exists(from))
                continue;
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(into, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }
    }

    /// <summary>
    /// Builds often come as zips in zips. They are unpacked in place, and folders that only wrap everything else
    /// are taken away.
    /// </summary>
    public static void Unwrap(string folder)
    {
        // Only zips at the top or in such a wrapping folder: deeper ones belong to the product.
        for (var level = 0; level < 4; level++)
        {
            var files = Directory.GetFiles(folder).Where(f => Path.GetFileName(f) != Mark).ToList();
            var folders = Directory.GetDirectories(folder);
            if (files.Count == 0 && folders.Length == 1)
            {
                var inner = folder + ".inner";
                Directory.Move(folders[0], inner);
                foreach (var entry in Directory.GetFileSystemEntries(inner))
                    Directory.Move(entry, Path.Combine(folder, Path.GetFileName(entry)));
                Directory.Delete(inner);
            }
            else if (files.Count > 0 && files.All(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var zip in files)
                {
                    // Several zips each keep a folder of their own name.
                    var into = files.Count == 1 && folders.Length == 0 ? folder : Path.Combine(folder, Path.GetFileNameWithoutExtension(zip));
                    System.IO.Compression.ZipFile.ExtractToDirectory(zip, into, overwriteFiles: true);
                    File.Delete(zip);
                }
            }
            else
                return;
        }
    }

    public static void Remove(string folder, bool evenUnmarked = false)
    {
        if (Directory.Exists(folder) && (evenUnmarked || IsOurs(folder)))
            Directory.Delete(folder, recursive: true);
    }
}
