using Microsoft.EntityFrameworkCore;

namespace OrderQuality.Models;

public partial class OrderQualityContext : DbContext
{
    public OrderQualityContext(DbContextOptions<OrderQualityContext> options) : base(options)
    {
    }

    public virtual DbSet<Upload> Uploads { get; set; }

    public virtual DbSet<OrderMessage> Messages { get; set; }

    public virtual DbSet<RuleResult> RuleResults { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Upload>().ToTable("Uploads");
        modelBuilder.Entity<OrderMessage>().ToTable("Messages");
        modelBuilder.Entity<RuleResult>().ToTable("RuleResult");

        modelBuilder.Entity<OrderMessage>()
            .HasOne(message => message.Upload)
            .WithMany(upload => upload.Messages)
            .HasForeignKey(message => message.UploadId);

        modelBuilder.Entity<RuleResult>()
            .HasOne(result => result.OrderMessage)
            .WithMany(message => message.Results)
            .HasForeignKey(result => result.OrderMessageId);
    }
}
