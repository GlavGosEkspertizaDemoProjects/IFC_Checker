using Microsoft.EntityFrameworkCore;
using IfcChecker.Models;

namespace IfcChecker.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<ValidationJob> ValidationJobs { get; set; } = null!;
    public DbSet<ValidationIssue> ValidationIssues { get; set; } = null!;
    public DbSet<ValidationElementResult> ValidationElementResults { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ValidationJob>(entity =>
        {
            entity.HasKey(j => j.Id);
            entity.Property(j => j.FileName).HasMaxLength(500).IsRequired();
            entity.Property(j => j.FilePath).HasMaxLength(1000).IsRequired();
            entity.Property(j => j.Status).HasConversion<string>();
            
            // Issues как отдельная сущность с внешним ключом
            entity.HasMany(j => j.Issues)
                  .WithOne()
                  .HasForeignKey("ValidationJobId")
                  .OnDelete(DeleteBehavior.Cascade);

            // Результаты по элементам как отдельная сущность с внешним ключом
            entity.HasMany(j => j.ElementResults)
                  .WithOne()
                  .HasForeignKey("ValidationJobId")
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ValidationIssue>(entity =>
        {
            entity.ToTable("ValidationIssues");
            entity.HasKey(i => i.Id);
            entity.Property(i => i.RuleName).HasMaxLength(200);
            entity.Property(i => i.Severity).HasMaxLength(50);
            entity.Property(i => i.ElementName).HasMaxLength(500);
            entity.Property(i => i.Message).HasMaxLength(2000);
            entity.Property(i => i.Unit).HasMaxLength(20);
        });

        modelBuilder.Entity<ValidationElementResult>(entity =>
        {
            entity.ToTable("ValidationElementResults");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.ElementName).HasMaxLength(500);
            entity.Property(r => r.ElementType).HasMaxLength(100);
            entity.Property(r => r.MaterialName).HasMaxLength(500);
            entity.Property(r => r.Result).HasMaxLength(50);
            entity.Property(r => r.Messages).HasMaxLength(4000);
        });
    }
}