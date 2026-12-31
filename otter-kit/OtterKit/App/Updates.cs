using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OtterKit;

/// <summary>A release on GitHub. The news are short sentences, in both languages.</summary>
/// <param name="File">The one that fits this copy of the app, or null when there is none.</param>
public sealed record Release(string Tag, IReadOnlyList<string> News, IReadOnlyList<string> NewsInGerman, string? File = null, long Size = 0)
{
    [JsonIgnore] public Version Version => Updates.Parse(Tag) ?? new(0, 0, 0);
    /// <summary>1.3.0</summary>
    [JsonIgnore] public string Name => Version.ToString(3);
}

public enum UpdateStep { Quiet, Getting, Ready, Installing, Failed }

/// <summary>Where releases are. The tests have a place of their own.</summary>
public sealed record ReleasePlace(string Api, string Files, string Page)
{
    /// <summary>GitHub, or a folder on this computer for trying things out. Other computers are not allowed there.</summary>
    public static ReleasePlace GitHub(string repository) => Uri.TryCreate(Environment.GetEnvironmentVariable("OTTERKIT_RELEASES"), UriKind.Absolute, out var here) && here is { IsLoopback: true, Scheme: "http" }
        ? new(here.AbsoluteUri, here.AbsoluteUri, here.AbsoluteUri)
        : new($"https://api.github.com/repos/{repository}/releases/", $"https://github.com/{repository}/releases/download/", $"https://github.com/{repository}/releases/tag/");
}

/// <summary>
/// Everything about new versions of an app, without a window: looks for one once a day, gets it when asked to, checks it
/// and installs it, and knows what is new after an update. It never downloads or installs anything by itself, and it sends
/// nothing about the person or the computer. OtterKit.Ui shows it.
/// </summary>
/// <remarks>Several processes of one app may use the same folder, such as Dockhand's deck and its editor.</remarks>
public sealed partial class Updates
{
    private const string Sums = "SHA256SUMS.txt";
    private static readonly TimeSpan Between = TimeSpan.FromDays(1), Stalled = TimeSpan.FromSeconds(30);

    private sealed record State(bool Off = false, DateTimeOffset Looked = default, Release? Newest = null, string? Later = null, string? Ran = null, string? Tell = null, bool OpenWindow = false);

    private readonly ReleasePlace _place;
    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly string _folder;
    private readonly Lock _writes = new();
    private CancellationTokenSource? _getting;
    private string? _file;
    private State _state;

    /// <param name="folder">A folder of the app's own data, for what it remembers and downloads.</param>
    /// <param name="known">The app was used here before, so a missing memory means an update from a version without this.</param>
    public Updates(string repository, Version current, string folder, HttpClient? http = null, TimeProvider? time = null, ReleasePlace? place = null, PackageKind? package = null, bool known = false)
    {
        (Current, _folder, _time, _place, Kind) = (Whole(current), folder, time ?? TimeProvider.System, place ?? ReleasePlace.GitHub(repository), package ?? Package.Installed);
        _http = http ?? new HttpClient();
        _state = Read();
        var mine = Current.ToString(3);
        if (Newest is null)
            CleanUp();
        if (_state.Ran == mine)
            return;
        var updated = Kind != PackageKind.None && (_state.Ran is null ? known : Parse(_state.Ran) < Current);
        Change(s => s with { Ran = mine, Tell = updated ? mine : null });
    }

    public Version Current { get; }
    public PackageKind Kind { get; }
    public UpdateStep Step { get; private set; }
    /// <summary>How much of the download is here, from 0 to 1.</summary>
    public double Share { get; private set; }

    /// <summary>Something to show has changed. Comes on any thread.</summary>
    public event Action? Changed;

    /// <summary>The new version takes over from here: the app closes itself.</summary>
    public event Action? Leave;

    public bool On
    {
        get => !_state.Off;
        set
        {
            Change(s => s with { Off = !value });
            if (value)
                _ = LookAsync();
        }
    }

    /// <summary>The newer version, or null when this one is up to date.</summary>
    public Release? Newest => _state.Newest is { } r && r.Version > Current ? r : null;

    /// <summary>The person has seen it and doesn't want it now.</summary>
    public bool IsLater => Newest is { } r && _state.Later == r.Tag;

    /// <summary>What to show once after an update. Null when there is nothing to tell.</summary>
    public Release? WhatsNew => _state.Tell == Current.ToString(3) && _state.Newest is { } r && r.Version == Current && r.News.Count > 0 ? r : null;

    public string PageOf(Release release) => _place.Page + release.Tag;

    public void Later() => Change(s => s with { Later = s.Newest?.Tag });

    public void SeenNews() => Change(s => s with { Tell = null });

    /// <summary>True once after an update that was started in the window: it should open again.</summary>
    public bool OpensWindow()
    {
        _state = Read();
        if (!_state.OpenWindow)
            return false;
        Change(s => s with { OpenWindow = false });
        return true;
    }

    /// <summary>The line in the window or in a tray menu, or null when there is nothing to say.</summary>
    public string? Line(Func<string, string, string> t) => Newest is not { } r || WhatsNew is not null ? null
        : Step == UpdateStep.Getting ? $"{(int)(Share * 100)} %" : Step is UpdateStep.Ready or UpdateStep.Installing ? t($"{r.Name} is ready", $"{r.Name} ist bereit") : t($"{r.Name} is here", $"{r.Name} ist da");

    /// <summary>Another process of the app may have looked, or closed the news.</summary>
    public void Refresh()
    {
        var before = _state;
        _state = Read();
        if (!Same(before, _state))
            Changed?.Invoke();
    }

    /// <summary>Looks now and then for as long as the app runs.</summary>
    public async Task KeepLookingAsync(CancellationToken stop = default)
    {
        try
        {
            while (true)
            {
                if (Kind != PackageKind.None) // a build of one's own is always "older"
                    await LookAsync(cancel: stop).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromHours(1), _time, stop).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Asks GitHub for the newest release, at most once a day. True if it answered or didn't have to be asked.</summary>
    /// <param name="now">Ask now, even if the last answer is from today or looking is switched off.</param>
    public async Task<bool> LookAsync(bool now = false, CancellationToken cancel = default)
    {
        Refresh();
        if (!now && _state.Off)
            return true;
        var asked = true;
        // First what is new in this version, or a newer one would take its place.
        if (_state.Tell == Current.ToString(3) && _state.Newest?.Version != Current)
        {
            var mine = await AskAsync("tags/v" + Current.ToString(3), cancel).ConfigureAwait(false);
            if (mine?.News.Count > 0)
            {
                Change(s => s with { Newest = mine });
                return true; // the newest one can wait until this has been read
            }
            if (mine is not null)
                Change(s => s with { Tell = null });
        }
        if (WhatsNew is not null && !now)
            return true;
        var age = _time.GetUtcNow() - _state.Looked;
        if (now || age >= Between || age < TimeSpan.Zero)
        {
            var found = await AskAsync("latest", cancel).ConfigureAwait(false);
            asked = found is not null;
            // A failed try counts as well, or an app without a connection would try again at every look.
            Change(s => s with { Looked = _time.GetUtcNow(), Newest = found ?? s.Newest });
        }
        return asked;
    }

    /// <summary>Downloads the new version and compares it with the checksums of its release.</summary>
    public async Task GetAsync()
    {
        if (Newest is not { File: { } name } release || Step is UpdateStep.Getting or UpdateStep.Installing)
            return;
        using var stop = _getting = new CancellationTokenSource();
        Go(UpdateStep.Getting, 0);
        try
        {
            var folder = Directory.CreateDirectory(Downloads).FullName;
            var (path, part) = (Path.Combine(folder, name), Path.Combine(folder, name + ".part"));
            var sums = await _http.GetStringAsync($"{_place.Files}{release.Tag}/{Sums}", stop.Token).ConfigureAwait(false);
            var expected = sums.Split('\n').Select(l => l.Split((char[])[' ', '*'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).FirstOrDefault(l => l.Length == 2 && l[1] == name)?[0];
            if (expected is null)
                throw new InvalidDataException("The release has no checksum for " + name);
            if (!File.Exists(path) || !await IsAsync(path, expected, stop.Token).ConfigureAwait(false))
            {
                await DownloadAsync($"{_place.Files}{release.Tag}/{name}", part, release.Size, stop.Token).ConfigureAwait(false);
                if (!await IsAsync(part, expected, stop.Token).ConfigureAwait(false))
                    throw new InvalidDataException(name + " is not what the release says");
                File.Move(part, path, overwrite: true);
            }
            _file = path;
            Go(UpdateStep.Ready, 1);
            if (Kind == PackageKind.Flatpak)
                _ = LeaveWhenInstalledAsync();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or InvalidDataException)
        {
            Go(stop.IsCancellationRequested && _getting is null ? UpdateStep.Quiet : UpdateStep.Failed, 0);
        }
        finally
        {
            _getting = null;
        }
    }

    public void Cancel()
    {
        var getting = _getting;
        _getting = null; // tells a cancelled download from one that got stuck
        getting?.Cancel();
        if (getting is null && Step == UpdateStep.Failed)
            Go(UpdateStep.Quiet, 0);
    }

    /// <summary>The line to copy, for a Flatpak that is ready.</summary>
    public string? Command => Kind == PackageKind.Flatpak && _file is { } file ? Package.FlatpakCommand(file) : null;

    /// <summary>Flatpak puts this file into the old version once a newer one is installed over it.</summary>
    internal string Replaced { get; init; } = "/app/.updated";

    /// <summary>
    /// The new version runs in a sandbox of its own and can't always end this one: Dockhand's editor is not the deck.
    /// So this one goes by itself, before the last part of <see cref="Command"/> has started the new one.
    /// </summary>
    private async Task LeaveWhenInstalledAsync()
    {
        while (!File.Exists(Replaced))
        {
            await Task.Delay(200).ConfigureAwait(false);
            if (Step != UpdateStep.Ready)
                return;
        }
        Change(s => s with { OpenWindow = true });
        Leave?.Invoke();
    }

    /// <summary>Installs what was downloaded. For a Flatpak that is the person's part, see <see cref="Command"/>.</summary>
    public async Task InstallAsync()
    {
        if (Step != UpdateStep.Ready || _file is not { } file || Kind is PackageKind.Flatpak or PackageKind.None)
            return;
        Go(UpdateStep.Installing, 1);
        try
        {
            switch (Kind)
            {
                case PackageKind.Msi:
                    Change(s => s with { OpenWindow = true });
                    // It ends the app and starts the new version. When this goes on, somebody said no or it went wrong.
                    using (var installer = Process.Start(new ProcessStartInfo("msiexec", $"/i \"{file}\" /passive /norestart") { UseShellExecute = true })!)
                    {
                        await installer.WaitForExitAsync().ConfigureAwait(false);
                        Change(s => s with { OpenWindow = false });
                        Go(installer.ExitCode == 1602 ? UpdateStep.Ready : UpdateStep.Failed, 0);
                    }
                    return;
                case PackageKind.AppImage:
                    Change(s => s with { OpenWindow = true });
                    Replace(file, Environment.GetEnvironmentVariable("APPIMAGE")!);
                    Leave?.Invoke();
                    return;
                default:
                    // The system's own software app takes it from here and asks for the password.
                    using (Process.Start(new ProcessStartInfo("xdg-open", $"\"{file}\"") { UseShellExecute = false }))
                        Go(UpdateStep.Ready, 1);
                    return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Change(s => s with { OpenWindow = false });
            // 1223: said no to the question of Windows
            Go(e is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 } ? UpdateStep.Ready : UpdateStep.Failed, 0);
        }
    }

    /// <summary>Puts the new AppImage where the old one is, under the same name, and starts it.</summary>
    internal static void Replace(string file, string image, bool start = true)
    {
        // First next to it, so that the last step is a rename: there is never half a file.
        var next = image + ".new";
        File.Copy(file, next, overwrite: true);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(next, File.GetUnixFileMode(image) | UnixFileMode.UserExecute);
        File.Move(next, image, overwrite: true);
        if (!start)
            return;
        var info = new ProcessStartInfo(image) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(image)! };
        foreach (var name in new[] { "APPIMAGE", "APPDIR", "ARGV0", "OWD" }) // belong to the old one
            info.Environment.Remove(name);
        Process.Start(info)?.Dispose();
    }

    private string Downloads => Path.Combine(_folder, "updates");
    private string Memory => Path.Combine(_folder, "updates.json");

    private async Task DownloadAsync(string from, string to, long size, CancellationToken cancel)
    {
        using var stuck = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stuck.CancelAfter(Stalled);
        using var answer = await _http.GetAsync(from, HttpCompletionOption.ResponseHeadersRead, stuck.Token).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        size = answer.Content.Headers.ContentLength ?? size;
        var source = await answer.Content.ReadAsStreamAsync(stuck.Token).ConfigureAwait(false);
        await using var _ = source.ConfigureAwait(false);
        var target = File.Create(to);
        await using var __ = target.ConfigureAwait(false);
        var buffer = new byte[1 << 17];
        long done = 0;
        for (int read; (read = await source.ReadAsync(buffer, stuck.Token).ConfigureAwait(false)) > 0;)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), stuck.Token).ConfigureAwait(false);
            stuck.CancelAfter(Stalled);
            done += read;
            if (size > 0 && done * 100 / size > (done - read) * 100 / size)
                Go(UpdateStep.Getting, Math.Min(1, done / (double)size));
        }
    }

    private static async Task<bool> IsAsync(string file, string sum, CancellationToken cancel)
    {
        var stream = File.OpenRead(file);
        await using var _ = stream.ConfigureAwait(false);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancel).ConfigureAwait(false)).Equals(sum, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<Release?> AskAsync(string what, CancellationToken cancel)
    {
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, _place.Api + what);
            ask.Headers.UserAgent.Add(new ProductInfoHeaderValue("OtterKit", "1.0")); // GitHub wants a name
            ask.Headers.Accept.Add(new("application/vnd.github+json"));
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(15));
            using var answer = await _http.SendAsync(ask, limit.Token).ConfigureAwait(false);
            if (!answer.IsSuccessStatusCode)
                return null;
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false));
            var root = json.RootElement;
            if (root.GetProperty("tag_name").GetString() is not { } tag || Parse(tag) is null)
                return null;
            var (english, german) = NewsIn(root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "");
            foreach (var file in root.GetProperty("assets").EnumerateArray())
            {
                if (file.GetProperty("name").GetString() is { } name && Package.Fits(name, Kind) && name == Path.GetFileName(name))
                    return new(tag, english, german, name, file.GetProperty("size").GetInt64());
            }
            return new(tag, english, german);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException || e is OperationCanceledException && !cancel.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>release_notes.py puts the sentences for people into the notes, where GitHub doesn't show them.</summary>
    internal static (IReadOnlyList<string> English, IReadOnlyList<string> German) NewsIn(string notes)
    {
        if (NewsBlock().Match(notes) is not { Success: true } block)
            return ([], []);
        using var json = JsonDocument.Parse(block.Groups[1].Value);
        List<string> english = [], german = [];
        foreach (var one in json.RootElement.EnumerateArray())
        {
            var text = one.GetProperty("en").GetString()!;
            english.Add(text);
            german.Add(one.TryGetProperty("de", out var de) && de.GetString() is { Length: > 0 } translated ? translated : text);
        }
        return (english, german);
    }

    [GeneratedRegex(@"<!--\s*news\s*(\[.*?\])\s*-->", RegexOptions.Singleline)] private static partial Regex NewsBlock();

    internal static Version? Parse(string? tag) => tag is not null && Version.TryParse(tag.StartsWith('v') ? tag[1..] : tag, out var version) ? Whole(version) : null;

    /// <summary>1.2 and 1.2.0.0 are the same version.</summary>
    private static Version Whole(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    private void Go(UpdateStep step, double share)
    {
        (Step, Share) = (step, share);
        Changed?.Invoke();
    }

    private static bool Same(State a, State b) => JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

    private State Read()
    {
        try
        {
            return (File.Exists(Memory) ? JsonSerializer.Deserialize<State>(File.ReadAllText(Memory)) : null) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return _state ?? new();
        }
    }

    private void Change(Func<State, State> how)
    {
        lock (_writes)
        {
            _state = how(Read());
            try
            {
                Directory.CreateDirectory(_folder);
                var next = $"{Memory}.{Environment.ProcessId}";
                File.WriteAllText(next, JsonSerializer.Serialize(_state));
                File.Move(next, Memory, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // then it is forgotten at the next start
        }
        Changed?.Invoke();
    }

    /// <summary>The installer of the version that runs now is of no more use.</summary>
    private void CleanUp()
    {
        try
        {
            if (Directory.Exists(Downloads))
                Directory.Delete(Downloads, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
