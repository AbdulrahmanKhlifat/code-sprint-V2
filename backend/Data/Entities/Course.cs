using System.ComponentModel.DataAnnotations;

namespace backend.Data.Entities;

public class Course
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required, MaxLength(32)]
    public string TermCode { get; set; } = "2026-2";

    [Required, MaxLength(64)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(300)]
    public string Name { get; set; } = string.Empty;

    public int Credits { get; set; }

    /// <summary>
    /// Raw prerequisite codes (supports single code or delimited codes like "CS101;MATH101" or "CS101|MATH101").
    /// </summary>
    [MaxLength(500)]
    public string? Prerequisites { get; set; }

    /// <summary>
    /// Optional corequisite codes (supported when present in catalog.csv).
    /// </summary>
    [MaxLength(500)]
    public string? Corequisites { get; set; }

    /// <summary>
    /// Difficulty scale from 1 to 5 (4 and 5 are hard courses per Article 11 / R9).
    /// </summary>
    public int Difficulty { get; set; } = 2;

    /// <summary>
    /// Requirement category (e.g., "university", "faculty", "required", "elective").
    /// </summary>
    [MaxLength(64)]
    public string? Category { get; set; }
}
