namespace OrderQuality.Models;

public partial class Upload
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; }

    public virtual ICollection<OrderMessage> Messages { get; set; } = new List<OrderMessage>();
}
