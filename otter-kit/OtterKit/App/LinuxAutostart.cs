namespace OtterKit;

/// <summary>Starts an app at sign-in with an XDG autostart entry, which KDE, GNOME and others read.</summary>
/// <param name="id">The name of the entry's file, such as "dockhand".</param>
public sealed class LinuxAutostart(string id, string name, string icon, Func<string> command, string? comment = null)
{
    public bool IsOn => File.Exists(EntryPath());

    public void Enable()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(EntryPath())!);
        File.WriteAllText(EntryPath(), Entry());
    }

    public void Disable()
    {
        if (IsOn) // File.Delete throws when even the folder is missing
            File.Delete(EntryPath());
    }

    public string Entry() => string.Join('\n', new[]
    {
        "[Desktop Entry]", "Type=Application", $"Name={name}", comment is null ? null : $"Comment={comment}", $"Exec={command()}", $"Icon={icon}",
        "Terminal=false", "X-GNOME-Autostart-enabled=true", "",
    }.Where(l => l is not null));

    // HOME, not XDG_CONFIG_HOME: a Flatpak points that one into its own folder, where the desktop does not look.
    public string EntryPath(string? home = null) =>
        Path.Combine(home ?? Environment.GetEnvironmentVariable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "autostart", id + ".desktop");
}
