using System.Text.Json;
using System.Text.Json.Nodes;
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
                setup = Upgrade(JsonNode.Parse(File.ReadAllText(_file)))?.Deserialize<Setup>(Json);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                // Kept aside, so nothing is lost by saving a new one over it.
                File.Copy(_file, _file + ".broken", overwrite: true);
            }
        }
        setup ??= new();
        if (setup.Products.Count == 0)
            setup.Products.Add(new() { Name = Texts.T("My product", "Mein Produkt") });
        if (setup.Products[0].Folder.Length == 0)
            setup.Products[0].Folder = Home;
        return setup;
    }

    /// <summary>Where the versions of the first product go, unless you say otherwise.</summary>
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Treetop");

    /// <summary>Version 0.1 knew only one product, and kept it beside the app's own settings.</summary>
    private static JsonNode? Upgrade(JsonNode? node)
    {
        if (node is not JsonObject setup || setup.ContainsKey("Products"))
            return node;
        var product = new JsonObject();
        foreach (var name in new[] { "Project", "Folder", "FixedFolder", "Rules", "Steps", "Changes", "Lines", "Builds", "RunningLine", "RunningName", "Programs" })
            if (setup[name] is { } value)
            {
                setup.Remove(name);
                product[name] = value;
            }
        if (product.Count == 0)
            return setup;
        product["Name"] = product["Project"]?.ToString() is { Length: > 0 } project ? project : Texts.T("My product", "Mein Produkt");
        setup["Products"] = new JsonArray(product);
        return setup;
    }

    public void Save(Setup setup)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(_file + ".new", JsonSerializer.Serialize(setup, Json));
        File.Move(_file + ".new", _file, overwrite: true);
    }
}
