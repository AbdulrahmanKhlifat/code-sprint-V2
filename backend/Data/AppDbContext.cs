using backend.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace backend.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Student> Students => Set<Student>();
    public DbSet<DatasetMetadata> DatasetMetadata => Set<DatasetMetadata>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<StudentPlan> StudentPlans => Set<StudentPlan>();
    public DbSet<StudentPlanCourse> StudentPlanCourses => Set<StudentPlanCourse>();
    public DbSet<Schedule> Schedules => Set<Schedule>();
    public DbSet<ScheduleSection> ScheduleSections => Set<ScheduleSection>();
    public DbSet<AdvisorReview> AdvisorReviews => Set<AdvisorReview>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Student>(entity =>
        {
            entity.HasIndex(s => s.Email).IsUnique();
            entity.HasIndex(s => s.UniversityNumber);
        });

        modelBuilder.Entity<Course>(entity =>
        {
            entity.HasIndex(c => new { c.TermCode, c.Code }).IsUnique();
            entity.HasIndex(c => c.TermCode);
        });

        modelBuilder.Entity<Section>(entity =>
        {
            entity.HasIndex(s => new { s.TermCode, s.CourseCode, s.SectionNumber });
            entity.HasIndex(s => new { s.TermCode, s.MatchedCatalogCode });
        });

        modelBuilder.Entity<StudentPlan>(entity =>
        {
            entity.HasIndex(p => p.StudentId);
            entity.Property(p => p.CalculatedGpa).HasPrecision(4, 2);
            entity.Property(p => p.PrintedGpa).HasPrecision(4, 2);

            entity.HasOne(p => p.Student)
                .WithMany(s => s.Plans)
                .HasForeignKey(p => p.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StudentPlanCourse>(entity =>
        {
            entity.HasIndex(c => c.StudentPlanId);

            entity.HasOne(c => c.StudentPlan)
                .WithMany(p => p.Courses)
                .HasForeignKey(c => c.StudentPlanId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Schedule>(entity =>
        {
            entity.HasIndex(s => s.StudentId);
            entity.HasIndex(s => s.StudentPlanId);

            entity.HasOne(s => s.Student)
                .WithMany(st => st.Schedules)
                .HasForeignKey(s => s.StudentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(s => s.StudentPlan)
                .WithMany(p => p.Schedules)
                .HasForeignKey(s => s.StudentPlanId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ScheduleSection>(entity =>
        {
            entity.HasIndex(ss => ss.ScheduleId);

            entity.HasOne(ss => ss.Schedule)
                .WithMany(s => s.Sections)
                .HasForeignKey(ss => ss.ScheduleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AdvisorReview>(entity =>
        {
            entity.HasIndex(r => r.ScheduleId);
            entity.HasIndex(r => r.Status);

            entity.HasOne(r => r.Schedule)
                .WithMany(s => s.AdvisorReviews)
                .HasForeignKey(r => r.ScheduleId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
