using System.ComponentModel.DataAnnotations;

namespace backend.Data.Entities;

public class StudentPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Server-side owner ID enforced by S3 isolation checks on every read/write/delete.
    /// </summary>
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }

    [MaxLength(255)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// "draft" until explicitly confirmed by the student, then "confirmed".
    /// </summary>
    [Required, MaxLength(32)]
    public string Status { get; set; } = "draft";

    public bool IsConfirmed { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public bool PiiRedactionApplied { get; set; } = true;

    public decimal CalculatedGpa { get; set; }
    public decimal? PrintedGpa { get; set; }

    public int CalculatedCompletedHours { get; set; }
    public int? PrintedCompletedHours { get; set; }
    public int TotalPlanHours { get; set; } = 132;

    public bool IsOnProbation { get; set; }
    public bool HasDiscrepancy { get; set; }

    public string QuestionsJson { get; set; } = "[]";
    public string RequirementBucketsJson { get; set; } = "[]";
    public string WarningsJson { get; set; } = "[]";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<StudentPlanCourse> Courses { get; set; } = new();
    public List<Schedule> Schedules { get; set; } = new();
}

public class StudentPlanCourse
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StudentPlanId { get; set; }
    public StudentPlan? StudentPlan { get; set; }

    [MaxLength(64)]
    public string RawCode { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? MatchedCatalogCode { get; set; }

    [MaxLength(300)]
    public string CourseName { get; set; } = string.Empty;

    public int Credits { get; set; }

    [MaxLength(16)]
    public string? Grade { get; set; }

    /// <summary>
    /// "passed", "failed", "withdrawn", "incomplete", "in_progress" (تدرس), "unreadable".
    /// </summary>
    [Required, MaxLength(32)]
    public string Status { get; set; } = "passed";

    public bool IsRepeated { get; set; }
    public string PreviousAttemptsJson { get; set; } = "[]";

    public double Confidence { get; set; } = 1.0;
    public bool NeedsReview { get; set; }

    [MaxLength(500)]
    public string? ReviewQuestion { get; set; }

    [MaxLength(500)]
    public string? ReviewQuestionAr { get; set; }

    public string SuggestedCatalogCodesJson { get; set; } = "[]";
}
