using System.ComponentModel.DataAnnotations;

namespace backend.Data.Entities;

public class Student
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required, MaxLength(255)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// Allowed values: "student", "admin", "advisor".
    /// </summary>
    [Required, MaxLength(32)]
    public string Role { get; set; } = "student";

    /// <summary>
    /// Stored strictly for UI display and S4 PII redaction blocklist. Never sent to external AI models.
    /// </summary>
    [Required, MaxLength(200)]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Stored strictly for UI display and S4 PII redaction blocklist. Never sent to external AI models.
    /// </summary>
    [MaxLength(64)]
    public string? UniversityNumber { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<StudentPlan> Plans { get; set; } = new();
    public List<Schedule> Schedules { get; set; } = new();
}
