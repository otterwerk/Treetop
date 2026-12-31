using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Treetop.Core;

public enum ChangeKind { JsonValue, Text, Registry, Script }

/// <summary>One thing that is set before a version starts.</summary>
public sealed class Change
{
    public ChangeKind Kind { get; set; }
    public bool On { get; set; } = true;
    /// <summary>The release line it is for, or empty for every version.</summary>
    public string Line { get; set; } = "";
    /// <summary>
    /// A file (inside the version's folder, or a full path such as %ProgramData%\…), a registry key such as
    /// HKLM\SOFTWARE\…, or a script.
    /// </summary>
    public string Target { get; set; } = "";
    /// <summary>The setting in a JSON file ("ConnectionStrings:Default"), the text to find, or the registry value's name.</summary>
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    /// <summary>The value goes into the setup file for colleagues. Off, because it may be a password.</summary>
    public bool ShareValue { get; set; }
}

/// <summary>Makes the changes. {build}, {line} and {version} stand for the folder, release line and name of the version.</summary>
public static class Changes
{
    public static string Fill(string text, string folder, string line, string version) =>
        text.Replace("{build}", folder).Replace("{line}", line).Replace("{version}", version);

    /// <summary>The changes for one version, with everything filled in and paths made full.</summary>
    public static List<Change> For(IEnumerable<Change> all, string folder, string line, string version) =>
    [
        .. all.Where(c => c.On && c.Target.Trim().Length > 0 && (c.Line.Trim().Length == 0 || c.Line.Trim() == line)).Select(c =>
        {
            var target = Fill(c.Target.Trim(), folder, line, version);
            if (c.Kind != ChangeKind.Registry)
            {
                target = Environment.ExpandEnvironmentVariables(target).Replace('\\', Path.DirectorySeparatorChar);
                target = Path.GetFullPath(target, folder);
            }
            return new Change { Kind = c.Kind, Target = target, Key = c.Key, Value = Fill(c.Value, folder, line, version) };
        }),
    ];

    /// <summary>Writes one change. Throws <see cref="UnauthorizedAccessException"/> when only an administrator may.</summary>
    public static void Apply(Change change)
    {
        switch (change.Kind)
        {
            case ChangeKind.JsonValue:
                Write(change.Target, text => SetJson(text, change.Key, change.Value));
                break;
            case ChangeKind.Text:
                if (change.Key.Length == 0)
                    throw new IOException(Texts.T("Say which text to replace.", "Gib an, welcher Text ersetzt werden soll."));
                Write(change.Target, text => Replace(text, change.Key, change.Value)
                    ?? throw new IOException(Texts.T($"{Path.GetFileName(change.Target)} doesn't contain \"{change.Key}\".", $"{Path.GetFileName(change.Target)} enthält „{change.Key}“ nicht.")));
                break;
            case ChangeKind.Registry:
                SetRegistry(change.Target, change.Key, change.Value);
                break;
        }
    }

    /// <summary>
    /// Replaces a text, or returns null when it isn't there. A * stands for anything up to the end of its line, so
    /// &lt;Path&gt;*&lt;/Path&gt; is found again after it was replaced. Making the same change twice changes nothing more.
    /// </summary>
    public static string? Replace(string text, string find, string value)
    {
        if (find.Contains('*'))
        {
            var parts = find.Split('*').Select(Regex.Escape).ToArray();
            // The last * takes the rest of the line when nothing follows it.
            var pattern = string.Join("[^\r\n]*?", parts);
            if (find.EndsWith('*'))
                pattern = string.Join("[^\r\n]*?", parts[..^1]) + "[^\r\n]*";
            var found = new Regex(pattern);
            return found.IsMatch(text) ? found.Replace(text, _ => value) : null;
        }
        // What is already there is left alone, also when it contains the text to find.
        if (value.Length > 0 && value.Contains(find) && text.Contains(value))
            return string.Join(value, text.Split(value).Select(part => part.Replace(find, value)));
        if (text.Contains(find))
            return text.Replace(find, value);
        return value.Length == 0 || text.Contains(value) ? text : null;
    }

    private static void Write(string file, Func<string, string> edit)
    {
        if (!File.Exists(file))
            throw new IOException(Texts.T($"There is no file {file}.", $"Die Datei {file} gibt es nicht."));
        // Keeps the byte order mark, and UTF-16 files as they are.
        using var reader = new StreamReader(file, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        var before = reader.ReadToEnd();
        var encoding = reader.CurrentEncoding;
        reader.Dispose();
        var after = edit(before);
        if (after == before)
            return;
        // The first version of a file is kept beside it.
        if (!File.Exists(file + ".before-treetop"))
            File.Copy(file, file + ".before-treetop");
        File.WriteAllText(file, after, encoding);
    }

    /// <summary>Sets one value. Comments in the file are not kept.</summary>
    public static string SetJson(string text, string key, string value)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException)
        {
            throw new IOException(Texts.T("The file is not JSON.", "Die Datei ist kein JSON."));
        }
        var parts = key.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (root is not JsonObject top || parts.Length == 0)
            throw new IOException(Texts.T("Say which setting, like Section:Name.", "Gib die Einstellung an, etwa Abschnitt:Name."));
        var at = top;
        foreach (var part in parts[..^1])
        {
            if (at[part] is null)
                at[part] = new JsonObject();
            at = at[part] as JsonObject ?? throw new IOException(Texts.T($"{part} is not a section.", $"{part} ist kein Abschnitt."));
        }
        // A number or true stays what it was, everything else is text.
        var old = at[parts[^1]]?.GetValueKind();
        JsonNode? set = null;
        if (old is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
        {
            try { set = JsonNode.Parse(value); }
            catch (JsonException) { }
        }
        at[parts[^1]] = set ?? JsonValue.Create(value);
        return root.ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static void SetRegistry(string key, string name, string value)
    {
        if (!OperatingSystem.IsWindows())
            throw new IOException("The registry is only on Windows.");
        var parts = key.Split('\\', 2);
        var hive = parts[0].ToUpperInvariant() switch
        {
            "HKLM" or "HKEY_LOCAL_MACHINE" => Microsoft.Win32.Registry.LocalMachine,
            "HKCU" or "HKEY_CURRENT_USER" => Microsoft.Win32.Registry.CurrentUser,
            _ => null,
        };
        if (hive is null || parts.Length < 2 || parts[1].Length == 0)
            throw new IOException(Texts.T("A registry key starts with HKLM\\ or HKCU\\.", "Ein Registry-Schlüssel beginnt mit HKLM\\ oder HKCU\\."));
        try
        {
            using var open = hive.CreateSubKey(parts[1], writable: true);
            // A number stays a number, when the value was one.
            if (open.GetValue(name) is int && int.TryParse(value, out var number))
                open.SetValue(name, number);
            else
                open.SetValue(name, value);
        }
        catch (System.Security.SecurityException e)
        {
            throw new UnauthorizedAccessException(e.Message);
        }
    }

    /// <summary>The changes on a command line, so nothing lies in a file that could be swapped before an administrator reads it.</summary>
    public static string Pack(IReadOnlyList<Change> changes) => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(changes));

    /// <summary>What the second start of Treetop does as administrator. Returns the number that failed.</summary>
    public static int ApplyPacked(string packed)
    {
        var failed = 0;
        foreach (var change in JsonSerializer.Deserialize<List<Change>>(Convert.FromBase64String(packed)) ?? [])
        {
            try { Apply(change); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { failed++; }
        }
        return failed;
    }

    /// <summary>Runs a script in a window of its own and waits for it.</summary>
    public static async Task Run(string script, string folder, string line, string version, CancellationToken stop)
    {
        if (!File.Exists(script))
            throw new IOException(Texts.T($"There is no script {script}.", $"Das Skript {script} gibt es nicht."));
        var powershell = script.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase);
        var info = new ProcessStartInfo(powershell ? "powershell.exe" : script) { UseShellExecute = false, WorkingDirectory = folder };
        if (powershell)
            foreach (var part in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script })
                info.ArgumentList.Add(part);
        info.Environment["TREETOP_BUILD"] = folder;
        info.Environment["TREETOP_LINE"] = line;
        info.Environment["TREETOP_VERSION"] = version;
        using var process = Process.Start(info)!;
        await process.WaitForExitAsync(stop);
        if (process.ExitCode != 0)
            throw new IOException(Texts.T($"{Path.GetFileName(script)} failed with {process.ExitCode}.", $"{Path.GetFileName(script)} ist mit {process.ExitCode} fehlgeschlagen."));
    }
}
