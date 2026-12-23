namespace OrderQuality.Models;

public partial class RuleResult
{
    public int Id { get; set; }
    public int OrderMessageId { get; set; }
    public string Rule { get; set; } = string.Empty;
    public string Field { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
    public Outcome Outcome { get; set; }

    public virtual OrderMessage OrderMessage { get; set; } = null!;
}
