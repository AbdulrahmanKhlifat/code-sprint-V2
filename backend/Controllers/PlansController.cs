using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[ApiController]
[Route("api/plans")]
[Authorize]
public class PlansController : ControllerBase
{
    private readonly StudentResourceService _resourceService;

    public PlansController(StudentResourceService resourceService)
    {
        _resourceService = resourceService;
    }

    [HttpGet("mine")]
    public async Task<IActionResult> GetMyPlans()
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var plans = await _resourceService.GetMyPlansAsync(userId);
        return Ok(plans);
    }

    /// <summary>
    /// S3 Server-Side Student Isolation: returns 403 Forbidden if another student requests this planId.
    /// </summary>
    [HttpGet("{planId:guid}")]
    public async Task<IActionResult> GetPlanById(Guid planId)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _resourceService.GetPlanForStudentAsync(planId, userId);
        return result.Status switch
        {
            ResourceAccessStatus.Ok => Ok(result.Data),
            ResourceAccessStatus.NotFound => NotFound(result.Error),
            ResourceAccessStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, result.Error),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Article 20 & S3: allows a student to delete their own uploaded plan; returns 403 Forbidden for another student's plan.
    /// </summary>
    [HttpDelete("{planId:guid}")]
    public async Task<IActionResult> DeletePlan(Guid planId)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _resourceService.DeletePlanForStudentAsync(planId, userId);
        return result.Status switch
        {
            ResourceAccessStatus.Ok => NoContent(),
            ResourceAccessStatus.NotFound => NotFound(result.Error),
            ResourceAccessStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, result.Error),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
