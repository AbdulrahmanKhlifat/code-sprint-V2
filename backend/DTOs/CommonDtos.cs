namespace backend.DTOs;

public record ErrorResponse(ErrorPayload Error);

public record ErrorPayload(
    string Code,
    string Message,
    string MessageAr,
    IReadOnlyList<string>? Details = null);

public record GuideCitationDto(
    int ArticleNumber,
    int PageNumber,
    string VerbatimQuote,
    string? RuleCode = null);
