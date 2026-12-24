using backend.Business;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[ApiController]
[Route("api/schedules")]
[Authorize]
public class SchedulesController : ControllerBase
{
    private readonly StudentResourceService _resourceService;

    public SchedulesController(StudentResourceService resourceService)
    {
        _resourceService = resourceService;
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
}
