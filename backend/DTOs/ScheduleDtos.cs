namespace backend.DTOs;

public record ScheduleSectionDto(
    Guid SectionId,
    string CourseCode,
    string CourseName,
    int Credits,
    int Difficulty,
    string SectionNumber,
    IReadOnlyList<string> Days,
    string? StartTime,
    string? EndTime,
    string? Room,
    bool IsTimeless,
    int? SeatsAvailable,
    bool IsConditional,
    string? ConditionalNote,
    string? CodeAliasNote);

public record SavedScheduleResponse(
    Guid ScheduleId,
    Guid PlanId,
    string TermCode,
    int Rank,
    int TotalCredits,
    int HardCourseCount,
    bool AllPreferencesMet,
    IReadOnlyList<string> UnmetPreferences,
    IReadOnlyList<ScheduleSectionDto> Sections,
    IReadOnlyList<string> RuleChecksPassed,
    string Explanation,
    string ExplanationAr,
    IReadOnlyList<GuideCitationDto> Citations,
    bool AdvisorApproval,
    DateTime CreatedAt);

public record ValidateScheduleRequest(
    Guid PlanId,
    IReadOnlyList<Guid> SectionIds,
    bool AdvisorApproval = false);

public record RuleViolationDto(
    string RuleCode,
    int ArticleNumber,
    int PageNumber,
    string Message,
    string MessageAr,
    string? VerbatimQuote = null);

public record ValidateScheduleResponse(
    bool IsValid,
    int TotalCredits,
    IReadOnlyList<RuleViolationDto> Violations,
    IReadOnlyList<string>? ConditionalNotes = null);

public record ScheduleConstraintDto(
    string Key,
    string Value,
    string Label,
    string LabelAr);

public record UnderstoodRequestDto(
    string DetectedLanguage,
    int? TargetCredits,
    IReadOnlyList<ScheduleConstraintDto> Conditions,
    IReadOnlyList<ScheduleConstraintDto> Preferences,
    bool IgnoredInjectionAttempt);

public record GenerateScheduleRequest(
    string? Prompt = null,
    string? Language = null,
    int? TargetCredits = null,
    IReadOnlyList<ScheduleConstraintDto>? Conditions = null,
    IReadOnlyList<ScheduleConstraintDto>? Preferences = null,
    bool AdvisorApproval = false,
    bool AcceptPartialHours = false);

public record PartialHoursProposalDto(
    int RequestedCredits,
    int AvailableCredits,
    bool RequiresConsent,
    string Reason,
    string ReasonAr);

public record GeneratedScheduleOptionDto(
    Guid ScheduleId,
    int Rank,
    int TotalCredits,
    int HardCourseCount,
    bool AllPreferencesMet,
    IReadOnlyList<string> UnmetPreferences,
    IReadOnlyList<ScheduleSectionDto> Sections,
    IReadOnlyList<string> RuleChecksPassed,
    string Explanation,
    string ExplanationAr,
    IReadOnlyList<GuideCitationDto> Citations);

public record GenerateScheduleResponse(
    Guid RequestId,
    bool Refused,
    string? RefusalCode,
    string? RefusalReason,
    string? RefusalReasonAr,
    UnderstoodRequestDto Understood,
    PartialHoursProposalDto? PartialHoursProposal,
    string? ConflictExplanation,
    string? ConflictExplanationAr,
    IReadOnlyList<GeneratedScheduleOptionDto> Schedules,
    IReadOnlyList<GuideCitationDto> Citations,
    string CatalogSource = "admin_catalog");
