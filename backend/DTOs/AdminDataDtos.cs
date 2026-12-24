namespace backend.DTOs;

public record CatalogUploadResponse(
    Guid DatasetId,
    string TermCode,
    int CoursesLoaded,
    IReadOnlyList<string> Warnings);

public record AliasMappingDto(
    string TimetableCode,
    string CatalogCode,
    string MatchedByName);

public record TimetableUploadResponse(
    Guid DatasetId,
    string TermCode,
    int SectionsLoaded,
    int TimelessSectionsCount,
    bool HasSeatCounts,
    IReadOnlyList<AliasMappingDto> AliasMappings,
    IReadOnlyList<string> Warnings);

public record DatasetFileInfoDto(
    string FileName,
    int Count,
    DateTime UploadedAt,
    int? TimelessCount = null,
    bool? HasSeats = null);

public record GuideInfoDto(
    int ArticleCount,
    int PageCount,
    bool Loaded);

public record ActiveDatasetsResponse(
    string TermCode,
    DatasetFileInfoDto? Catalog,
    DatasetFileInfoDto? Timetable,
    GuideInfoDto Guide);
