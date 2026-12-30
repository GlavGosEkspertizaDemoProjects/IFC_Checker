using Microsoft.EntityFrameworkCore;
using IfcChecker.Models;

namespace IfcChecker.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<ValidationJob> ValidationJobs { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ValidationJob>(entity =>
        {
            entity.HasKey(j => j.Id);
            entity.Property(j => j.FileName).HasMaxLength(500).IsRequired();
            entity.Property(j => j.FilePath).HasMaxLength(1000).IsRequired();
            entity.Property(j => j.Status).HasConversion<string>();
            // Store issues as owned collection
            entity.OwnsMany(j => j.Issues, issue =>
            {
                issue.ToTable("ValidationIssues");
                issue.HasKey(i => i.Id);
                issue.Property(i => i.RuleName).HasMaxLength(200);
                issue.Property(i => i.Severity).HasMaxLength(50);
                issue.Property(i => i.ElementName).HasMaxLength(500);
                issue.Property(i => i.Message).HasMaxLength(2000);
                issue.Property(i => i.Unit).HasMaxLength(20);
            });
        });
    }
}