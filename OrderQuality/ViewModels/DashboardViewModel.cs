using OrderQuality.Models;

namespace OrderQuality.ViewModels;

public class DashboardViewModel
{
    public List<TrendPoint> Trend { get; set; } = new();
    public List<Upload> Files { get; set; } = new();
    public Report? Summary { get; set; }
    public List<OrderMessage> Rows { get; set; } = new();
    public List<string> StatusCodes { get; set; } = new();
    public string OrderStatus { get; set; } = "";
    public string Search { get; set; } = "";
    public string Rule { get; set; } = "";
    public string Status { get; set; } = "";
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageCount { get; set; }
}
