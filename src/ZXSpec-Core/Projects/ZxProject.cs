using System.Text.Json;
namespace ZXSpec.Core.Projects;

/// <summary>JSON project file (.zxproj) shared by the command-line and Windows programs.</summary>
public sealed class ZxProject
{
    public int Version { get; set; } = 1; public string Name { get; set; } = "";
    // Compiler settings
    public string Source { get; set; } = ""; public string Output { get; set; } = ""; public string Model { get; set; } = "48k"; public int? Org { get; set; } public string Format { get; set; } = "tap"; public string Screen { get; set; } = ""; public string PreserveRem { get; set; } = "relocate"; public string Math { get; set; } = "auto"; public bool DebugChecks { get; set; } public bool BreakChecks { get; set; } public int LoaderBorder { get; set; } public int LoaderPaper { get; set; } public int LoaderInk { get; set; }
    // Decompiler settings
    public string Binary { get; set; } = ""; public string ControlFile { get; set; } = ""; public string TraceMap { get; set; } = ""; public List<int> EntryPoints { get; set; } = new(); public List<Bookmark> Bookmarks { get; set; } = new();
    public sealed class Bookmark { public int Bank { get; set; } = -1; public int Address { get; set; } public string Name { get; set; } = ""; }
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
    public static ZxProject Load(string path) => JsonSerializer.Deserialize<ZxProject>(File.ReadAllText(path), Json) ?? new(); public void Save(string path) => File.WriteAllText(path, ToJson()); public string ToJson() => JsonSerializer.Serialize(this, Json); public static ZxProject Parse(string json) => JsonSerializer.Deserialize<ZxProject>(json, Json) ?? new();
}
