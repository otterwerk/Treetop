using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Treetop.Core;

public enum ChangeKind { JsonValue, Text, Registry, Script }

/// <summary>One thing that is set before a version starts.</summary>
public sealed class Change : IItem
{
    public string Id { get; set; } = Items.NewId();
    public string Before { get; set; } = "";
    public ChangeKind Kind { get; set; }
    public bool On { get; set; } = true;
    /// <summary>
    /// A file (inside the version's folder, or a full path such as %ProgramData%\…), a registry key such as
    /// HKLM\SOFTWARE\…, or a script.
    /// </summary>
    public string Target { get; set; } = "";
    /// <summary>The setting in a JSON file ("ConnectionStrings:Default"), the text to find, or the registry value's name.</summary>
    public string Key { get; set; } = "";
    /// <summary>For a script, the parameters it is called with.</summary>
    public string Value { get; set; } = "";
    /// <summary>The value goes into the setup file for colleagues. Off, because it may be a password.</summary>
    public bool ShareValue { get; set; }
}

/// <summary>
/// Makes the changes. {folder} (or {build}), {line}, {version} and {product} stand for the version's folder, its
/// release line, its name and the product.
/// </summary>
public static class Changes
{
    public static string Fill(string text, string folder, string line, string version, string product = "") =>
        text.Replace("{folder}", folder).Replace("{build}", folder).Replace("{line}", line).Replace("{version}", version).Replace("{product}", product);

    /// <summary>
    /// The parameters of a script, one by one: split at spaces outside quotes, then filled in, so a folder with a
    /// space in it stays one parameter.
    /// </summary>
    public static List<string> Parameters(string text, string folder, string line, string version, string product)
    {
        var parts = new List<string>();
        var part = new StringBuilder();
        bool quoted = false, any = false;
        foreach (var c in text + " ")
        {
            if (c == '"')
                (quoted, any) = (!quoted, true);
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                    parts.Add(Fill(part.ToString(), folder, line, version, product));
                part.Clear();
                any = false;
            }
            else
            {
                part.Append(c);
                any = true;
            }
        }
        return parts;
    }

    /// <summary>
    /// The settings of a JSON file from top to bottom, as "Section:Name" with how deep they are. A section has no
    /// value. Lists are left out, they can't be set one by one. Null when the text is not a JSON object.
    /// </summary>
    public static List<(string Key, int Depth, string? Value)>? Settings(string text)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (root is not JsonObject top)
                return null;
            var all = new List<(string, int, string?)>();
            void Walk(JsonObject section, string path, int depth)
            {
                foreach (var (name, node) in section)
                {
                    var key = path + name;
                    if (node is JsonObject inner)
                    {
                        all.Add((key, depth, null));
                        Walk(inner, key + ":", depth + 1);
                    }
                    else if (node is not JsonArray)
                        all.Add((key, depth, node?.GetValueKind() == JsonValueKind.String ? node.GetValue<string>() : node?.ToJsonString() ?? "null"));
                }
            }
            Walk(top, "", 0);
            return all;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The changes for one version, with everything filled in and paths made full.</summary>
    public static List<Change> For(IEnumerable<Change> all, string folder, string line, string version, string product = "") =>
    [
        .. all.Where(c => c.On && c.Target.Trim().Length > 0).Select(c =>
        {
            var target = Fill(c.Target.Trim(), folder, line, version, product);
            if (c.Kind != ChangeKind.Registry)
            {
                target = Environment.ExpandEnvironmentVariables(target).Replace('\\', Path.DirectorySeparatorChar);
                target = Path.GetFullPath(target, folder);
            }
            // A script's parameters are filled in one by one, when it runs.
            var value = c.Kind == ChangeKind.Script ? c.Value : Fill(c.Value, folder, line, version, product);
            return new Change { Kind = c.Kind, Target = target, Key = c.Key, Value = value };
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

    /// <summary>Runs a script in a window of its own and waits for it.</summary>
    public static async Task Run(string script, string parameters, string folder, string line, string version, string product, CancellationToken stop)
    {
        if (!File.Exists(script))
            throw new IOException(Texts.T($"There is no script {script}.", $"Das Skript {script} gibt es nicht."));
        var powershell = script.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase);
        var info = new ProcessStartInfo(powershell ? "powershell.exe" : script) { UseShellExecute = false, WorkingDirectory = folder };
        if (powershell)
            foreach (var part in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script })
                info.ArgumentList.Add(part);
        foreach (var parameter in Parameters(parameters, folder, line, version, product))
            info.ArgumentList.Add(parameter);
        info.Environment["TREETOP_BUILD"] = folder;
        info.Environment["TREETOP_LINE"] = line;
        info.Environment["TREETOP_VERSION"] = version;
        using var process = Process.Start(info)!;
        await process.WaitForExitAsync(stop);
        if (process.ExitCode != 0)
            throw new IOException(Texts.T($"{Path.GetFileName(script)} failed with {process.ExitCode}.", $"{Path.GetFileName(script)} ist mit {process.ExitCode} fehlgeschlagen."));
    }
}
