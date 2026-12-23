using OrderQuality.Services;

namespace OrderQuality.ViewModels;

public class FieldComparison
{
    public string Path { get; set; } = "";
    public string? Expected { get; set; }
    public FieldStat First { get; set; } = new();
    public FieldStat Second { get; set; } = new();
    public int FirstMissingMessage { get; set; }
    public int SecondMissingMessage { get; set; }
    public double? Change { get; set; }
    public double? PresenceChange { get; set; }
    public double? FormatChange { get; set; }
    public double? NestedChange { get; set; }
    public bool TypesChanged { get; set; }
    public bool SeenBefore { get; set; }
    public bool SeenAfter { get; set; }
    public double Score { get; set; }
}
