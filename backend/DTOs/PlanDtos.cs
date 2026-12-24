namespace backend.DTOs;

public record ApiErrorDetail(string Field, string Message);

public record ApiErrorBody(
    string Code,
    string Message,
    string MessageAr,
    IReadOnlyList<ApiErrorDetail> Details);

public record ApiErrorResponse(ApiErrorBody Error);

public record ParsedCourseDto(
    Guid Id,
    string RawCode,
    string? MatchedCatalogCode,
    string CourseName,
    int Credits,
    string? Grade,
    string Status,
    bool IsRepeated,
    IReadOnlyList<string> PreviousAttempts,
    double Confidence,
    bool NeedsReview,
    string? ReviewQuestion,
    string? ReviewQuestionAr,
    IReadOnlyList<string> SuggestedCatalogCodes);

public record RequirementBucketDto(
    string Category,
    int RequiredHours,
    int CompletedHours,
    bool IsCompleted);

public record PlanReviewQuestionDto(
    string QuestionId,
    string Type,
    Guid? CourseRowId,
    string Message,
    string MessageAr);

public record ParsedPlanResponseDto(
    Guid PlanId,
    string Status,
    bool IsConfirmed,
    bool PiiRedactionApplied,
    decimal CalculatedGpa,
    decimal? PrintedGpa,
    int CalculatedCompletedHours,
    int? PrintedCompletedHours,
    int TotalPlanHours,
    bool IsOnProbation,
    bool HasDiscrepancy,
    IReadOnlyList<ParsedCourseDto> Courses,
    IReadOnlyList<RequirementBucketDto> RequirementBuckets,
    IReadOnlyList<PlanReviewQuestionDto> Questions,
    IReadOnlyList<string> Warnings);

public record AiOutboundAuditResponseDto(
    IReadOnlyList<backend.Business.AiOutboundAuditEntry> Entries);
