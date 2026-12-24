using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[ApiController]
[Route("api/schedules")]
[Authorize]
public class SchedulesController : ControllerBase
{
    private readonly StudentResourceService _resourceService;
    private readonly RulesEngineService _rulesEngine;

    public SchedulesController(StudentResourceService resourceService, RulesEngineService rulesEngine)
    {
        _resourceService = resourceService;
        _rulesEngine = rulesEngine;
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
