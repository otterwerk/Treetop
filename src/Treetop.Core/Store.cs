using System.Text.Json;
using System.Text.Json.Serialization;

namespace Treetop.Core;

/// <summary>The setup in a file of the app's own data folder.</summary>
public sealed class Store(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly string _file = Path.Combine(folder, "treetop.json");

    public Setup Load()
    {
        Setup? setup = null;
        if (File.Exists(_file))
        {
            try
            {
                setup = JsonSerializer.Deserialize<Setup>(File.ReadAllText(_file), Json);
            }
            catch (JsonException)
            {
                // Kept aside, so nothing is lost by saving a new one over it.
                File.Copy(_file, _file + ".broken", overwrite: true);
            }
        }
        setup ??= new();
        if (setup.Folder.Length == 0)
            setup.Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Treetop");
        return setup;
    }

    public void Save(Setup setup)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(_file + ".new", JsonSerializer.Serialize(setup, Json));
        File.Move(_file + ".new", _file, overwrite: true);
    }
}
