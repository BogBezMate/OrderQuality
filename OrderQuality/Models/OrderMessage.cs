namespace OrderQuality.Models;

public partial class OrderMessage
{
    public int Id { get; set; }
    public int UploadId { get; set; }
    public int Position { get; set; }
    public string? OrderId { get; set; }
    public string? Number { get; set; }
    public DateTime? SentUtc { get; set; }
    public string OriginalJson { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string StatusCode
    {
        get
        {
            return Results.FirstOrDefault(r => r.Rule == OrderQuality.Services.OrderChecks.Status)?.Value ?? "not-checked";
        }
    }

    public virtual Upload Upload { get; set; } = null!;
    public virtual ICollection<RuleResult> Results { get; set; } = new List<RuleResult>();
}
