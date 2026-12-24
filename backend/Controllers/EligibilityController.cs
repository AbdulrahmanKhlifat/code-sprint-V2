using backend.Business;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[ApiController]
[Route("api/plans/{planId:guid}/eligibility")]
[Authorize]
public class EligibilityController : ControllerBase
{
    private readonly EligibilityService _eligibilityService;

    public EligibilityController(EligibilityService eligibilityService)
    {
        _eligibilityService = eligibilityService;
    }

    /// <summary>
    /// J3 "What Can I Take?" endpoint with S3 student isolation and J2 confirmed-plan enforcement.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetEligibility(
        Guid planId,
        [FromHeader(Name = "X-Hu-Session")] string? huSessionToken,
        CancellationToken ct)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _eligibilityService.GetEligibilityForStudentAsync(planId, userId, huSessionToken, ct);

        return result.Status switch
        {
            EligibilityAccessStatus.Ok => Ok(result.Data),
            EligibilityAccessStatus.NotFound => NotFound(result.Error),
            EligibilityAccessStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, result.Error),
            EligibilityAccessStatus.PlanNotConfirmed => Conflict(result.Error),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
