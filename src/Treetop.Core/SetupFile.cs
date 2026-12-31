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

    public static string Write(Setup setup) => JsonSerializer.Serialize(new SetupFile
    {
        Rules = setup.Rules,
        Steps = setup.Steps,
        // Scripts are files on your computer, and values only go along where you said so.
        Changes = [.. setup.Changes.Where(c => c.Kind != ChangeKind.Script).Select(c => new Change
        {
            Kind = c.Kind, On = c.On, Line = c.Line, Target = c.Target, Key = c.Key, Value = c.ShareValue ? c.Value : "", ShareValue = c.ShareValue,
        })],
    }, Json);

    /// <summary>Null when the text is not a setup file.</summary>
    public static SetupFile? Read(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("Treetop", out _)
                ? document.Deserialize<SetupFile>(Json) is { Rules: not null, Steps: not null, Changes: not null } file
                    && file.Rules.All(r => r is { Folder: not null, Pipeline: not null, Branch: not null, Tag: not null, Artifact: not null })
                    && file.Changes.All(c => c is { Line: not null, Target: not null, Key: not null, Value: not null } && c.Kind != ChangeKind.Script)
                    && file.Steps.All(s => s is { Name: not null, Program: not null, Arguments: not null }) ? file : null
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
