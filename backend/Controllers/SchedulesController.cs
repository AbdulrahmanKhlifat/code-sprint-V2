using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController]
[Route("api/schedules")]
[Authorize]
public class SchedulesController : ControllerBase
{
    private readonly StudentResourceService _resourceService;
    private readonly RulesEngineService _rulesEngine;
    private readonly ScheduleGeneratorService _scheduleGenerator;

    public SchedulesController(
        StudentResourceService resourceService,
        RulesEngineService rulesEngine,
        ScheduleGeneratorService scheduleGenerator)
    {
        _resourceService = resourceService;
        _rulesEngine = rulesEngine;
        _scheduleGenerator = scheduleGenerator;
    }

    /// <summary>
    /// J4 "Build My Schedule" endpoint: deterministic up-to-3 schedule generator with S3 isolation & J2 confirmed-plan gate.
    /// </summary>
    [HttpPost("/api/plans/{planId:guid}/schedules/generate")]
    [EnableRateLimiting("generate")]
    public async Task<IActionResult> GenerateSchedules(
        Guid planId,
        [FromBody] GenerateScheduleRequest request,
        [FromHeader(Name = "X-Hu-Session")] string? huSessionToken,
        CancellationToken ct)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _scheduleGenerator.GenerateForStudentAsync(planId, userId, request, huSessionToken, ct);

        return result.Status switch
        {
            EligibilityAccessStatus.Ok => Ok(result.Data),
            EligibilityAccessStatus.NotFound => NotFound(result.Error),
            EligibilityAccessStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, result.Error),
            EligibilityAccessStatus.PlanNotConfirmed => Conflict(result.Error),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// S3 Server-Side Student Isolation: returns 403 Forbidden when accessing another student's schedule via direct link.
    /// </summary>
    [HttpGet("{scheduleId:guid}")]
    public async Task<IActionResult> GetScheduleById(Guid scheduleId)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var role = User.GetUserRole();
        var result = await _resourceService.GetScheduleForUserAsync(scheduleId, userId, role);

        return result.Status switch
        {
            ResourceAccessStatus.Ok => Ok(result.Data),
            ResourceAccessStatus.NotFound => NotFound(result.Error),
            ResourceAccessStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, result.Error),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Deterministic R1–R9 validation endpoint: returns ALL violated rules with rule codes and Guide article numbers.
    /// </summary>
    [HttpPost("validate")]
    public async Task<IActionResult> ValidateSchedule([FromBody] ValidateScheduleRequest request)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _rulesEngine.ValidateScheduleFromDbAsync(request, userId);

        return result.Status switch
        {
            ResourceAccessStatus.Ok => Ok(result.Data),
            ResourceAccessStatus.NotFound => NotFound(result.Error),
            ResourceAccessStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, result.Error),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
