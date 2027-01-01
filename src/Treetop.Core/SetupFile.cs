using System.Text.Json;
using System.Text.Json.Serialization;

namespace Treetop.Core;

/// <summary>
/// The rules and the start order in a file to give to colleagues. No folders, no token, nothing about the computer.
/// </summary>
public sealed class SetupFile
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public int Treetop { get; set; } = 1;
    public List<Rule> Rules { get; set; } = [];
    public List<Step> Steps { get; set; } = [];

    public List<Change> Changes { get; set; } = [];
    public Dictionary<string, LineSettings> Lines { get; set; } = [];

    public static string Write(Product product) => JsonSerializer.Serialize(new SetupFile
    {
        Rules = product.Rules,
        Steps = product.Steps,
        Changes = Share(product.Changes),
        Lines = product.Lines.ToDictionary(l => l.Key, l => new LineSettings
        {
            Steps = l.Value.Steps,
            Changes = new() { Own = Share(l.Value.Changes.Own), Off = l.Value.Changes.Off },
        }),
    }, Json);

    /// <summary>Scripts are files on your computer, and values only go along where you said so.</summary>
    private static List<Change> Share(List<Change> changes) =>
        [.. changes.Where(c => c.Kind != ChangeKind.Script).Select(c => new Change
        {
            Id = c.Id, Before = c.Before, Kind = c.Kind, On = c.On, Target = c.Target, Key = c.Key, Value = c.ShareValue ? c.Value : "", ShareValue = c.ShareValue,
        })];

    private static bool Whole(Change? c) => c is { Id: not null, Before: not null, Target: not null, Key: not null, Value: not null } && c.Kind != ChangeKind.Script;

    private static bool Whole(Step? s) => s is { Id: not null, Before: not null, Name: not null, Program: not null, Arguments: not null };

    /// <summary>Null when the text is not a setup file.</summary>
    public static SetupFile? Read(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("Treetop", out _)
                ? document.Deserialize<SetupFile>(Json) is { Rules: not null, Steps: not null, Changes: not null, Lines: not null } file
                    && file.Rules.All(r => r is { Folder: not null, Pipeline: not null, Branch: not null, Tag: not null, Artifact: not null })
                    && file.Changes.All(Whole) && file.Steps.All(Whole)
                    && file.Lines.Values.All(l => l is { Steps: { Own: not null, Off: not null, Order: not null }, Changes: { Own: not null, Off: not null, Order: not null } }
                        && l.Steps.Own.All(Whole) && l.Changes.Own.All(Whole)) ? file : null
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
