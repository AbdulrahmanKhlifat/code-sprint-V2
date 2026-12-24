using System.Security.Claims;
using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController]
[Route("api/plans")]
[Authorize]
public class PlansController : ControllerBase
{
    private readonly StudentResourceService _resourceService;
    private readonly IPlanWorkflowService _planWorkflow;

    public PlansController(StudentResourceService resourceService, IPlanWorkflowService planWorkflow)
    {
        _resourceService = resourceService;
        _planWorkflow = planWorkflow;
    }

    /// <summary>
    /// J2 Study Plan Upload (PDF or PNG/JPG): strips PII (S4), parses courses/grades/repeats,
    /// stores an unconfirmed draft plan owned by the authenticated student.
    /// </summary>
    [HttpPost("upload")]
    [EnableRateLimiting("upload")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadPlan(IFormFile? file, CancellationToken ct)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var role = User.GetUserRole();
        if (!string.Equals(role, "student", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ErrorResponse(new ErrorPayload(
                "FORBIDDEN_STUDENT_PRIVACY",
                "Only students may upload or manage personal study plans.",
                "يُسمح للطلاب فقط برفع وإدارة خططهم الدراسية حفاظاً على الخصوصية.")));
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(new ErrorResponse(new ErrorPayload(
                "FILE_REQUIRED",
                "Please attach a PDF or image study plan file.",
                "يرجى إرفاق ملف الخطة الدراسية (PDF أو صورة).")));
        }

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var studentName = User.FindFirstValue(ClaimTypes.Name);

        var (status, data, error) = await _planWorkflow.UploadAndParsePlanAsync(
            userId,
            studentName,
            file.FileName,
            file.ContentType,
            ms.ToArray(),
            ct);

        return status switch
        {
            201 => StatusCode(StatusCodes.Status201Created, data),
            400 => BadRequest(error),
            _ => StatusCode(status, error)
        };
    }

    /// <summary>
    /// J2 & S3: Saves student edits/ambiguity resolutions and locks the plan as confirmed.
    /// Returns 403 Forbidden if another student or admin attempts to confirm this planId.
    /// </summary>
    [HttpPut("{planId:guid}/confirm")]
    public async Task<IActionResult> ConfirmPlan(
        Guid planId,
        [FromBody] ConfirmPlanRequest request,
        CancellationToken ct)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (status, data, error) = await _planWorkflow.ConfirmPlanAsync(planId, userId, request, ct);
        return status switch
        {
            200 => Ok(data),
            400 => BadRequest(error),
            403 => StatusCode(StatusCodes.Status403Forbidden, error),
            404 => NotFound(error),
            _ => StatusCode(status, error)
        };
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
