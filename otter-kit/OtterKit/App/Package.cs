using System.Runtime.InteropServices;

namespace OtterKit;

/// <summary>How this copy of the app was installed. None: built by hand, or from a place this doesn't know.</summary>
public enum PackageKind { None, Msi, AppImage, Deb, Rpm, Flatpak }

/// <summary>Finds out how the app was installed, and which file of a release fits.</summary>
public static class Package
{
    public static PackageKind Installed { get; } = Detect(Environment.GetEnvironmentVariable, Environment.ProcessPath, OperatingSystem.IsWindows(), File.Exists);

    internal static PackageKind Detect(Func<string, string?> environment, string? processPath, bool windows, Func<string, bool> exists)
    {
        bool In(string? folder) => folder is { Length: > 0 } && processPath?.StartsWith(folder, windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) == true;
        if (windows)
            return In(environment("ProgramFiles")) ? PackageKind.Msi : PackageKind.None;
        if (environment("FLATPAK_ID") is { Length: > 0 })
            return PackageKind.Flatpak;
        if (environment("APPIMAGE") is { Length: > 0 })
            return PackageKind.AppImage;
        return !In("/usr/") && !In("/opt/") ? PackageKind.None : exists("/etc/debian_version") ? PackageKind.Deb : PackageKind.Rpm;
    }

    /// <summary>True for the file to install over this copy. The releases are built for 64-bit Intel and AMD only.</summary>
    public static bool Fits(string file, PackageKind kind) =>
        RuntimeInformation.OSArchitecture == Architecture.X64 && kind != PackageKind.None && file.EndsWith("." + kind, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The line that installs a Flatpak and starts the new version, which takes the place of the running one.
    /// An app can't do that from inside its sandbox, and software apps don't update an installed app from a file.
    /// </summary>
    public static string FlatpakCommand(string file, string? info = null)
    {
        if (info is null)
        {
            try { info = File.ReadAllText("/.flatpak-info"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { info = ""; }
        }
        // For everybody or for one user: the update has to go where the app is.
        var everybody = info.Contains("app-path=/var/lib/flatpak/", StringComparison.Ordinal);
        var id = info.Split('\n').FirstOrDefault(l => l.StartsWith("name=", StringComparison.Ordinal))?[5..].Trim();
        // On its own, so that the app stays when the terminal is closed.
        var start = id is { Length: > 0 } ? $" && setsid -f flatpak run {id} >/dev/null 2>&1" : "";
        return $"flatpak install {(everybody ? "--system" : "--user")} -y {(file.Contains(' ') ? $"\"{file}\"" : file)}{start}";
    }
}
