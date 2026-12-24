namespace backend.DTOs;

public record GuideCitationDto(
    int ArticleNumber,
    int PageNumber,
    string VerbatimQuote,
    string? RuleCode);

public record GuideAskRequestDto(
    string Question,
    string? Language = null);

public record GuideAskResponseDto(
    bool Answered,
    bool Refused,
    string Answer,
    string AnswerAr,
    IReadOnlyList<GuideCitationDto> Citations);

public record UnderstoodConstraintDto(
    string Key,
    string Value,
    string Label,
    string LabelAr);

public record UnderstoodRequestDto(
    string DetectedLanguage,
    int? TargetCredits,
    IReadOnlyList<UnderstoodConstraintDto> Conditions,
    IReadOnlyList<UnderstoodConstraintDto> Preferences,
    bool IgnoredInjectionAttempt);

public record GuideStatusDto(
    bool Loaded,
    int ArticleCount,
    int PageCount,
    string? SourcePath);
