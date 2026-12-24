namespace backend.DTOs;

public record GuideAskRequestDto(
    string Question,
    string? Language = null);

public record GuideAskResponseDto(
    bool Answered,
    bool Refused,
    string Answer,
    string AnswerAr,
    IReadOnlyList<GuideCitationDto> Citations);

public record GuideStatusDto(
    bool Loaded,
    int ArticleCount,
    int PageCount,
    string? SourcePath);
