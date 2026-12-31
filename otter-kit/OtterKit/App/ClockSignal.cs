using System.Text.Json;

namespace OtterKit.App;

/// <summary>Whether Feierabend has you clocked in: when it said so, and for which day.</summary>
public sealed record Clock(DateTimeOffset Seen, DateOnly Day, bool In, bool OnBreak = false);

/// <summary>
/// How Feierabend tells the other Otterwerk apps that you are at work: a small file that it renews while it runs and
/// removes when it ends. Only your own account can read it. No network, no key.
/// </summary>
/// <remarks>A Flatpak needs --filesystem=xdg-run/otterwerk:create, both the one that writes and the one that reads.</remarks>
public sealed class ClockSignal(string? folder = null)
{
    /// <summary>Older than this and Feierabend is taken to have stopped without saying so.</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromMinutes(3);

    private readonly string _path = Path.Combine(folder ?? Folder(), "clock.json");

    private static string Folder()
    {
        if (!OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime)
            return Path.Combine(runtime, "otterwerk");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Otterwerk");
    }

    /// <summary>A signal that can't be written is nothing to bother anyone with.</summary>
    public void Write(Clock clock)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // In one step, so a reader never sees half of it.
            File.WriteAllText(_path + ".new", JsonSerializer.Serialize(clock));
            File.Move(_path + ".new", _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Null when Feierabend isn't running or isn't installed.</summary>
    public Clock? Read(DateTimeOffset now)
    {
        try
        {
            if (!File.Exists(_path))
                return null;
            var clock = JsonSerializer.Deserialize<Clock>(File.ReadAllText(_path));
            return clock is null || now - clock.Seen > Stale ? null : clock;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public void Remove()
    {
        try
        {
            if (File.Exists(_path))
                File.Delete(_path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
