using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data.Entities;

namespace NConnect.Api.Data;

public class NConnectDbContext(DbContextOptions<NConnectDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<JobOpening> JobOpenings => Set<JobOpening>();
    public DbSet<JobSeekerPost> JobSeekerPosts => Set<JobSeekerPost>();
    public DbSet<Report> Reports => Set<Report>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.HasKey(u => u.UserId);
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.TotalExperienceYears).HasPrecision(4, 1);
        });

        modelBuilder.Entity<JobOpening>(e =>
        {
            e.HasKey(j => j.JobId);
            e.HasOne(j => j.User)
                .WithMany(u => u.JobOpenings)
                .HasForeignKey(j => j.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<JobSeekerPost>(e =>
        {
            e.HasKey(p => p.PostId);
            e.Property(p => p.ExperienceYears).HasPrecision(4, 1);
            e.HasOne(p => p.User)
                .WithMany(u => u.JobSeekerPosts)
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Report>(e =>
        {
            e.HasKey(r => r.ReportId);
            e.HasOne(r => r.ReporterUser)
                .WithMany()
                .HasForeignKey(r => r.ReporterUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
