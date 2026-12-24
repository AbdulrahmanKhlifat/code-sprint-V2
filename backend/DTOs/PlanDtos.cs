namespace backend.DTOs;

public record StudyPlanCourseDto(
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

public record PlanQuestionDto(
    string QuestionId,
    string Type,
    Guid? CourseRowId,
    string Message,
    string MessageAr);

public record StudyPlanResponse(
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
    IReadOnlyList<StudyPlanCourseDto> Courses,
    IReadOnlyList<RequirementBucketDto> RequirementBuckets,
    IReadOnlyList<PlanQuestionDto> Questions,
    IReadOnlyList<string> Warnings);

public record ConfirmPlanCourseUpdate(
    Guid Id,
    string? MatchedCatalogCode,
    string? Grade,
    string? Status,
    string? CourseCode = null,
    int? Credits = null,
    bool Acknowledged = false);

public record ConfirmPlanRequest(
    decimal? ConfirmedGpa,
    int? ConfirmedCompletedHours,
    IReadOnlyList<ConfirmPlanCourseUpdate> Courses,
    IReadOnlyList<string>? ResolvedQuestionIds);

public record ConfirmPlanResponse(
    Guid PlanId,
    string Status,
    bool IsConfirmed,
    DateTime ConfirmedAt,
    decimal CalculatedGpa,
    int CalculatedCompletedHours,
    bool IsOnProbation,
    int MaxAllowedCredits,
    int MaxHardCourses);

// Person 2 parser & audit DTOs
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
