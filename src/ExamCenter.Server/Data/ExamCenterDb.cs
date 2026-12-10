using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ExamCenter.Server.Data;

public sealed class ExamCenterDb(DbContextOptions<ExamCenterDb> options) : DbContext(options)
{
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Workstation> Workstations => Set<Workstation>();
    public DbSet<StaffAccount> Staff => Set<StaffAccount>();
    public DbSet<PermissionGrant> Grants => Set<PermissionGrant>();
    public DbSet<StaffSession> Sessions => Set<StaffSession>();
    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<EvidenceFile> Evidence => Set<EvidenceFile>();
    public DbSet<AppointmentEvent> Events => Set<AppointmentEvent>();
    public DbSet<IdempotencyRecord> Idempotency => Set<IdempotencyRecord>();
    public DbSet<ExamForm> ExamForms => Set<ExamForm>();
    public DbSet<ExamAttempt> Attempts => Set<ExamAttempt>();
    public DbSet<AttemptAnswer> Answers => Set<AttemptAnswer>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Site>().HasKey(x => x.Code);
        b.Entity<Room>().HasIndex(x => new { x.SiteCode, x.Code }).IsUnique();
        b.Entity<Workstation>().HasKey(x => x.Id);
        b.Entity<StaffAccount>().HasIndex(x => x.Username).IsUnique();
        b.Entity<StaffAccount>().HasMany(x => x.Grants).WithOne().HasForeignKey(x => x.StaffAccountId);
        b.Entity<StaffSession>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<Candidate>().HasIndex(x => x.TestingId).IsUnique();

        b.Entity<Appointment>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.SiteCode, x.StartsAt });
            e.HasIndex(x => x.Ccid);
            e.HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId);
            e.HasOne(x => x.Candidate).WithMany().HasForeignKey(x => x.CandidateId);
        });

        b.Entity<AppointmentEvent>(e =>
        {
            e.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => x.AppointmentId);
        });

        b.Entity<IdempotencyRecord>().HasKey(x => new { x.Key, x.StaffAccountId });
        b.Entity<ExamForm>().HasKey(x => new { x.Code, x.Version });
        // One attempt per appointment: a retried Start can never create a second one.
        b.Entity<ExamAttempt>().HasIndex(x => x.AppointmentId).IsUnique();
        b.Entity<AttemptAnswer>().HasKey(x => new { x.AttemptId, x.QuestionId });

        if (Database.IsSqlite())
        {
            // SQLite cannot compare or order DateTimeOffset; we only store UTC, so UTC ticks keep the order.
            var converter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            var nullable = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.UtcTicks : null, v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null);
            foreach (var entity in b.Model.GetEntityTypes())
            foreach (var p in entity.GetProperties())
            {
                if (p.ClrType == typeof(DateTimeOffset)) p.SetValueConverter(converter);
                else if (p.ClrType == typeof(DateTimeOffset?)) p.SetValueConverter(nullable);
            }
        }
    }
}
