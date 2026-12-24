using System.ComponentModel.DataAnnotations;

namespace backend.Data.Entities;

public class Section
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required, MaxLength(32)]
    public string TermCode { get; set; } = "2026-2";

    /// <summary>
    /// Raw course code as listed in timetable.csv (e.g., "7708880499").
    /// </summary>
    [Required, MaxLength(64)]
    public string CourseCode { get; set; } = string.Empty;

    /// <summary>
    /// Resolved catalog course code when matched by exact code or same-name alias (e.g., "7704041121").
    /// </summary>
    [MaxLength(64)]
    public string? MatchedCatalogCode { get; set; }

    [Required, MaxLength(32)]
    public string SectionNumber { get; set; } = "1";

    /// <summary>
    /// Optional course name from timetable.csv (used for same-name / different-code alias resolution).
    /// </summary>
    [MaxLength(300)]
    public string? CourseName { get; set; }

    public int? Credits { get; set; }

    /// <summary>
    /// Pipe- or comma-delimited days (e.g., "Sun|Tue", "Mon|Wed", "Thu"). Null/empty for timeless sections.
    /// </summary>
    [MaxLength(64)]
    public string? Days { get; set; }

    /// <summary>
    /// 24-hour HH:mm start time (e.g., "09:30"). Null/empty for timeless sections.
    /// </summary>
    [MaxLength(16)]
    public string? StartTime { get; set; }

    /// <summary>
    /// 24-hour HH:mm end time (e.g., "11:00"). Null/empty for timeless sections.
    /// </summary>
    [MaxLength(16)]
    public string? EndTime { get; set; }

    [MaxLength(128)]
    public string? Room { get; set; }

    /// <summary>
    /// Seat count if listed in timetable. 0 = full (blocked by R5); null = unknown/not listed (allowed).
    /// </summary>
    public int? Seats { get; set; }

    [MaxLength(200)]
    public string? Instructor { get; set; }

    /// <summary>
    /// True when days/start/end are empty (e.g., graduation project, field training). Clashes with nothing and must not be dropped.
    /// </summary>
    public bool IsTimeless { get; set; }
}
