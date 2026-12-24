namespace backend.DTOs;

public record CreditLimitsDto(
    int Min,
    int Max,
    int OverloadMax,
    bool OverloadEligible);

public record StudentStandingSummaryDto(
    decimal Gpa,
    int CompletedHours,
    bool IsOnProbation,
    CreditLimitsDto CreditLimits,
    int MaxHardCourses);

public record CourseEligibilityItemDto(
    string CourseCode,
    string CourseName,
    int Credits,
    int Difficulty,
    string? Category,
    string Status,
    bool CanRepeat,
    int OfferedSectionsCount,
    bool HasTimelessSection,
    string? CodeAliasNote,
    IReadOnlyList<string> InProgressPrerequisites,
    IReadOnlyList<string> ViolatedRules,
    IReadOnlyList<string> MissingPrerequisites,
    string Reason,
    string ReasonAr,
    IReadOnlyList<GuideCitationDto> Citations);

public record EligibilityResponse(
    Guid PlanId,
    string TermCode,
    StudentStandingSummaryDto StudentSummary,
    IReadOnlyList<CourseEligibilityItemDto> Allowed,
    IReadOnlyList<CourseEligibilityItemDto> Conditional,
    IReadOnlyList<CourseEligibilityItemDto> Blocked,
    string CatalogSource = "admin_catalog");
