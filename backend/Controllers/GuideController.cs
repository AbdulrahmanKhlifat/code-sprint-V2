using System.Security.Claims;
using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// S1 / S2 / S5 / S6 Registration Guide Q&A & NLU endpoints.
/// </summary>
[ApiController]
[Route("api/guide")]
public class GuideController : ControllerBase
{
    private readonly IAiAdvisorService _advisor;
    private readonly IGuideIndexService _guideIndex;

    public GuideController(IAiAdvisorService advisor, IGuideIndexService guideIndex)
    {
        _advisor = advisor;
        _guideIndex = guideIndex;
    }

    /// <summary>
    /// Answers an Arabic or English question strictly from guide/registration-guide.md
    /// with verbatim quotes + article/page citations, or explicitly refuses if out of scope.
    /// </summary>
    [HttpPost("ask")]
    public async Task<ActionResult<GuideAskResponseDto>> AskGuide(
        [FromBody] GuideAskRequestDto request,
        CancellationToken ct)
    {
        var piiContext = new PiiRedactionContext(
            StudentName: User.FindFirstValue(ClaimTypes.Name),
            Email: User.FindFirstValue(ClaimTypes.Email));

        var response = await _advisor.AskGuideAsync(request.Question, request.Language, piiContext, ct);
        return Ok(response);
    }

    /// <summary>
    /// Diagnostic / status endpoint showing whether guide/registration-guide.md is loaded.
    /// </summary>
    [HttpGet("status")]
    public ActionResult<GuideStatusDto> GetGuideStatus()
    {
        return Ok(new GuideStatusDto(
            Loaded: _guideIndex.IsLoaded,
            ArticleCount: _guideIndex.ArticleCount,
            PageCount: _guideIndex.PageCount,
            SourcePath: _guideIndex.SourcePath is null ? null : Path.GetFileName(_guideIndex.SourcePath)));
    }

    /// <summary>
    /// Parses a natural-language Arabic/English schedule request into deterministic
    /// hard Conditions vs. soft Preferences (also called directly by Person 1's ScheduleGeneratorService).
    /// </summary>
    [HttpPost("parse-request")]
    public async Task<ActionResult<UnderstoodRequestDto>> ParseScheduleRequest(
        [FromBody] GuideAskRequestDto request,
        CancellationToken ct)
    {
        var piiContext = new PiiRedactionContext(
            StudentName: User.FindFirstValue(ClaimTypes.Name),
            Email: User.FindFirstValue(ClaimTypes.Email));

        var understood = await _advisor.ParseScheduleRequestAsync(request.Question, request.Language, piiContext, ct);
        return Ok(understood);
    }
}
