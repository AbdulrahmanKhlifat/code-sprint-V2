using System.ComponentModel.DataAnnotations;

namespace backend.Data.Entities;

public class Schedule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Server-side owner ID enforced by S3 isolation checks on every access.
    /// </summary>
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }

    public Guid StudentPlanId { get; set; }
    public StudentPlan? StudentPlan { get; set; }

    [Required, MaxLength(32)]
    public string TermCode { get; set; } = "2026-2";

    public int Rank { get; set; } = 1;

    [MaxLength(2000)]
    public string? PromptText { get; set; }

    public string UnderstoodJson { get; set; } = "{}";

    public int TotalCredits { get; set; }
    public int HardCourseCount { get; set; }
    public bool AllPreferencesMet { get; set; } = true;
    public string UnmetPreferencesJson { get; set; } = "[]";
    public string RuleChecksPassedJson { get; set; } = "[]";

    public string Explanation { get; set; } = string.Empty;
    public string ExplanationAr { get; set; } = string.Empty;
    public string CitationsJson { get; set; } = "[]";

    public bool AdvisorApproval { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<ScheduleSection> Sections { get; set; } = new();
    public List<AdvisorReview> AdvisorReviews { get; set; } = new();
}

public class ScheduleSection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ScheduleId { get; set; }
    public Schedule? Schedule { get; set; }

    public Guid SectionId { get; set; }

    [Required, MaxLength(64)]
    public string CourseCode { get; set; } = string.Empty;

    [Required, MaxLength(300)]
    public string CourseName { get; set; } = string.Empty;

    public int Credits { get; set; }
    public int Difficulty { get; set; }

    [Required, MaxLength(32)]
    public string SectionNumber { get; set; } = "1";

    [MaxLength(64)]
    public string? Days { get; set; }

    [MaxLength(16)]
    public string? StartTime { get; set; }

    [MaxLength(16)]
    public string? EndTime { get; set; }

    [MaxLength(128)]
    public string? Room { get; set; }

    public bool IsTimeless { get; set; }
    public int? SeatsAvailable { get; set; }
    public bool IsConditional { get; set; }

    [MaxLength(300)]
    public string? ConditionalNote { get; set; }

    [MaxLength(300)]
    public string? CodeAliasNote { get; set; }
}

public class AdvisorReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ScheduleId { get; set; }
    public Schedule? Schedule { get; set; }

    public Guid StudentId { get; set; }

    /// <summary>
    /// "pending", "approved", "rejected"
    /// </summary>
    [Required, MaxLength(32)]
    public string Status { get; set; } = "pending";

    public bool RequiredForOverload { get; set; }

    [MaxLength(1000)]
    public string? Comment { get; set; }

    public Guid? ReviewedByAdvisorId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}
