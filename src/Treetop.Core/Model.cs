namespace Treetop.Core;

public enum State { NotHere, Downloading, Ready }

/// <summary>One build of the product. <see cref="Line"/> is the release line it belongs to, and its folder.</summary>
public sealed class Build
{
    public required string Line { get; init; }
    public required string Name { get; init; }
    /// <summary>The pipeline run in Azure DevOps.</summary>
    public int Run { get; init; }
    public State State { get; set; } = State.Ready;
    /// <summary>You deleted it, so it is not downloaded again on its own.</summary>
    public bool Deleted { get; set; }
    /// <summary>You downloaded it yourself, so it stays until you delete it, however many are newer.</summary>
    public bool ByHand { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public int Percent { get; set; }
}

/// <summary>Which pipeline runs are downloaded on their own, and into which folder.</summary>
public sealed class Rule
{
    public string Folder { get; set; } = "";
    public string Pipeline { get; set; } = "";
    public string Branch { get; set; } = "";
    public string Tag { get; set; } = "";
    public string Artifact { get; set; } = "";
    public int Keep { get; set; } = 3;
    public bool Download { get; set; } = true;
}

public enum Shows { CommandLine, Window }

public enum Wait { None, Seconds, Port }

/// <summary>One program of the product. The steps start from top to bottom and stop from bottom to top.</summary>
public sealed class Step : IItem
{
    public string Id { get; set; } = Items.NewId();
    public string Before { get; set; } = "";
    public string Name { get; set; } = "";
    public string Program { get; set; } = "";
    public string Arguments { get; set; } = "";
    public Shows Shows { get; set; }
    public Wait Wait { get; set; }
    /// <summary>The seconds or the port, depending on <see cref="Wait"/>.</summary>
    public int WaitFor { get; set; }
    public bool AsAdmin { get; set; }
}

/// <summary>One product: where its builds come from and how it starts.</summary>
public sealed class Product
{
    public string Id { get; set; } = Items.NewId();
    public string Name { get; set; } = "";
    /// <summary>Only for a product in another organization than <see cref="Setup.Organization"/>.</summary>
    public string Organization { get; set; } = "";
    public string Project { get; set; } = "";
    public string Folder { get; set; } = "";
    /// <summary>A folder that always leads to the version that was started, or empty.</summary>
    public string FixedFolder { get; set; } = "";
    public List<Rule> Rules { get; set; } = [];
    public List<Step> Steps { get; set; } = [];
    public List<Change> Changes { get; set; } = [];
    /// <summary>By release line: where it differs from <see cref="Steps"/> and <see cref="Changes"/>.</summary>
    public Dictionary<string, LineSettings> Lines { get; set; } = [];
    public List<Build> Builds { get; set; } = [];
    /// <summary>The build that was started, and its programs.</summary>
    public string RunningLine { get; set; } = "";
    public string RunningName { get; set; } = "";
    public List<Started> Programs { get; set; } = [];
}

/// <summary>Everything Treetop remembers. The token is not part of it, it is in the Credential Manager.</summary>
public sealed class Setup
{
    public string Organization { get; set; } = "";
    /// <summary>The app whose saved token is used: Treetop's own or another Otterwerk app's.</summary>
    public string TokenFrom { get; set; } = "";
    public Language Language { get; set; }
    /// <summary>An icon by the clock. With it, closing the window leaves Treetop running there.</summary>
    public bool Tray { get; set; } = true;
    public List<Product> Products { get; set; } = [];
    /// <summary>The first start is done or was skipped.</summary>
    public bool Welcomed { get; set; }
    /// <summary>The id of the product that was chosen last.</summary>
    public string Chosen { get; set; } = "";
    /// <summary>The pairs of products that may run at the same time, as their ids: "a|b".</summary>
    public List<string> Together { get; set; } = [];

    public string OrganizationOf(Product product) => product.Organization.Length > 0 ? product.Organization : Organization;
}
