using OrderQuality.Models;
using OrderQuality.Services;

namespace OrderQuality.ViewModels;

public class MessageDetailsViewModel
{
    public OrderMessage Message { get; set; } = null!;
    public string Json { get; set; } = "";
    public string Rule { get; set; } = "";
    public string Search { get; set; } = "";
    public string Status { get; set; } = "";
    public string OrderStatus { get; set; } = "";
    public bool ShowAll { get; set; }
    public int PageNumber { get; set; } = 1;
    public string? SkippedReason { get; set; }
    public RuleGuideEntry? SelectedRule { get; set; }
    public List<DisplayedCheck> Checks { get; set; } = new();
}

public class DisplayedCheck
{
    public RuleResult Result { get; set; } = null!;
    public string Evidence { get; set; } = "";
}
