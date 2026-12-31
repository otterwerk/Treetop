using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace OtterKit.Tests;

/// <summary>
/// The otter-kit folder of an app is a copy. Changes belong in the otter-kit repository, or the next copy would undo them
/// and the other apps would never get them. This test fails when a file here was changed, added or removed by hand.
/// </summary>
public sealed class OtterKitIsUntouched
{
    [Fact]
    public void Nobody_changed_the_copy_by_hand()
    {
        var kit = Folder();
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(kit, "otter-kit.lock")));
        var wanted = json.RootElement.GetProperty("files").EnumerateObject().ToDictionary(f => f.Name, f => f.Value.GetString());
        var found = Directory.EnumerateFiles(kit, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(kit, f).Replace('\\', '/'))
            .Where(f => f != "otter-kit.lock" && !f.Split('/').Any(part => part is "bin" or "obj" or "__pycache__"))
            .ToDictionary(f => f, f => Hash(Path.Combine(kit, f)));
        var wrong = wanted.Keys.Except(found.Keys).Select(f => $"missing: {f}")
            .Concat(found.Keys.Except(wanted.Keys).Select(f => $"added: {f}"))
            .Concat(wanted.Where(f => found.TryGetValue(f.Key, out var hash) && hash != f.Value).Select(f => $"changed: {f.Key}")).ToList();
        Assert.True(wrong.Count == 0, $"otter-kit is a copy. Change it in the otter-kit repository and run tools/sync.py there.\n{string.Join('\n', wrong)}");
    }

    private static string Folder()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            var kit = Path.Combine(at.FullName, "otter-kit");
            if (File.Exists(Path.Combine(kit, "otter-kit.lock")))
                return kit;
        }
        throw new DirectoryNotFoundException("There is no otter-kit folder with an otter-kit.lock above the tests.");
    }

    /// <summary>Git may write other line ends on Windows, so those don't count.</summary>
    private static string Hash(string file)
    {
        var bytes = File.ReadAllBytes(file);
        if (!bytes.Contains((byte)0))
            bytes = [.. bytes.Where((b, i) => b != '\r' || i + 1 == bytes.Length || bytes[i + 1] != '\n')];
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
