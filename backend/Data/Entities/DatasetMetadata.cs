using System.ComponentModel.DataAnnotations;

namespace backend.Data.Entities;

public class DatasetMetadata
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// "catalog" or "timetable"
    /// </summary>
    [Required, MaxLength(32)]
    public string DatasetType { get; set; } = string.Empty;

    [Required, MaxLength(32)]
    public string TermCode { get; set; } = "2026-2";

    [Required, MaxLength(255)]
    public string FileName { get; set; } = string.Empty;

    public int RecordCount { get; set; }
    public int TimelessCount { get; set; }
    public bool HasSeats { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}
