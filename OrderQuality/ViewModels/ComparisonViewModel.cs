using OrderQuality.Models;

namespace OrderQuality.ViewModels;

public class ComparisonViewModel
{
    public List<Upload> Files { get; set; } = new();
    public List<string> StatusCodes { get; set; } = new();
    public string OrderStatus { get; set; } = "";
    public string FieldSearch { get; set; } = "";
    public bool ChangesOnly { get; set; } = true;
    public bool ShowFields { get; set; }
    public int FieldCount { get; set; }
    public List<FieldComparison> Fields { get; set; } = new();
    public Report? First { get; set; }
    public Report? Second { get; set; }
}
