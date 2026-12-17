using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data.Entities;

namespace NConnect.Api.Data;

public class NConnectDbContext(DbContextOptions<NConnectDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<JobOpening> JobOpenings => Set<JobOpening>();
    public DbSet<JobSeekerPost> JobSeekerPosts => Set<JobSeekerPost>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<UserJobState> UserJobStates => Set<UserJobState>();
    public DbSet<StoredMedia> StoredMedia => Set<StoredMedia>();
    public DbSet<StorageBudget> StorageBudgets => Set<StorageBudget>();
    public DbSet<AdminAudit> AdminAudits => Set<AdminAudit>();
    public DbSet<AuthAttemptWindow> AuthAttemptWindows => Set<AuthAttemptWindow>();
    public DbSet<ExternalLoginAttempt> ExternalLoginAttempts => Set<ExternalLoginAttempt>();
    public DbSet<EnvironmentStamp> EnvironmentStamps => Set<EnvironmentStamp>();
    public DbSet<RegistrationPolicy> RegistrationPolicies => Set<RegistrationPolicy>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ExternalLoginAttempt>(e => {
            e.HasKey(x => x.StateHash); e.Property(x => x.StateHash).HasMaxLength(64);
            e.Property(x => x.NonceHash).HasMaxLength(64); e.Property(x => x.RedirectUri).HasMaxLength(500);
            e.HasIndex(x => x.ExpiresAt);
        });
        modelBuilder.Entity<EnvironmentStamp>().HasData(new EnvironmentStamp { Id = 1, Name = "NonProduction", InstanceId = Guid.Empty });
        modelBuilder.Entity<RegistrationPolicy>().HasData(new RegistrationPolicy { Id = 1, RequireAdminApproval = false });
        modelBuilder.Entity<RegistrationPolicy>().Property(x => x.Revision).IsConcurrencyToken();
        modelBuilder.Entity<AuthAttemptWindow>().HasKey(x => x.Key);
        modelBuilder.Entity<AuthAttemptWindow>().Property(x => x.Key).HasMaxLength(90);
        modelBuilder.Entity<AdminAudit>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.Action).HasMaxLength(60);
            e.Property(x => x.Reason).HasMaxLength(500);
        });
        modelBuilder.Entity<JobApplication>(e =>
        {
            e.HasKey(x => new { x.JobId, x.UserId });
            e.Property(x => x.RecruiterNote).HasMaxLength(2000);
            e.HasOne<JobOpening>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<UserJobState>(e =>
        {
            e.HasKey(x => new { x.UserId, x.JobId });
            e.Property(x => x.Note).HasMaxLength(2000);
            e.Property(x => x.Color).HasMaxLength(20);
            e.HasOne<JobOpening>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<StoredMedia>().HasIndex(x => x.UserId);
        modelBuilder.Entity<StorageBudget>().HasData(new StorageBudget { Id = 1 });
        modelBuilder.Entity<User>(e =>
        {
            e.HasKey(u => u.UserId);
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.NormalizedEmail).HasMaxLength(450)
                .HasComputedColumnSql("LOWER(LTRIM(RTRIM([Email])))", stored: true);
            e.HasIndex(u => u.NormalizedEmail).IsUnique();
            e.Property(u => u.RegistrationSource).HasMaxLength(20);
            e.Property(u => u.ExternalIssuer).HasMaxLength(200);
            e.Property(u => u.ExternalSubject).HasMaxLength(200);
            e.HasIndex(u => new { u.ExternalIssuer, u.ExternalSubject }).IsUnique()
                .HasFilter("[ExternalIssuer] IS NOT NULL AND [ExternalSubject] IS NOT NULL");
            e.Property(u => u.Revision).IsConcurrencyToken();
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
