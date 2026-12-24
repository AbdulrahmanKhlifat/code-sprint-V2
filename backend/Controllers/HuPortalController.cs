using System.Security.Claims;
using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// Student-only Hashemite University (HU) Portal authentication & academic plan sync.
/// - New students register ONCE with StudentNumber + Mobile + Password -> receive OTP ONCE.
/// - Returning students log in with StudentNumber + Password ONLY (zero OTP / zero HU calls).
/// - Admins and Advisors are strictly blocked (403 Forbidden) from all student data here.
/// </summary>
[ApiController]
[Route("api/hu")]
public class HuPortalController : ControllerBase
{
    private readonly IHuStudentAuthService _huAuth;
    private readonly IHuPortalService _huPortal;
    private readonly IPlanParserService _planParser;
    private readonly IPlanWorkflowService _planWorkflow;

    public HuPortalController(
        IHuStudentAuthService huAuth,
        IHuPortalService huPortal,
        IPlanParserService planParser,
        IPlanWorkflowService planWorkflow)
    {
        _huAuth = huAuth;
        _huPortal = huPortal;
        _planParser = planParser;
        _planWorkflow = planWorkflow;
    }

    // =========================================================================
    // ONE-TIME OTP REGISTRATION & PASSWORD-ONLY LOGIN (Recommended Flow)
    // =========================================================================

    /// <summary>
    /// New student registration Step 1: submit StudentNumber + Mobile + Password.
    /// Sends OTP ONCE via HU checkUserphone. Rejects already-registered students (409).
    /// </summary>
    [HttpPost("register/start")]
    public async Task<IActionResult> StartRegistration([FromBody] HuRegisterStartRequestDto req, CancellationToken ct)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        var (status, response) = await _huAuth.StartRegistrationAsync(req, ct);
        return StatusCode(status, response);
    }

    /// <summary>
    /// New student registration Step 2: submit StudentNumber + OTP ONCE.
    /// Verifies via HU getnewkey, encrypts GeneratedKey (Footer) at rest, fetches & caches plan PDF once,
    /// and returns a session token + parsed draft plan.
    /// </summary>
    [HttpPost("register/verify")]
    public async Task<IActionResult> VerifyRegistration([FromBody] HuRegisterVerifyRequestDto req, CancellationToken ct)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        var (status, response) = await _huAuth.VerifyRegistrationAsync(req, ct);
        return StatusCode(status, response);
    }

    /// <summary>
    /// Returning student login: StudentNumber + Password ONLY.
    /// Zero OTPs and zero calls to HU servers.
    /// </summary>
    [HttpPost("login")]
    public IActionResult Login([FromBody] HuLoginRequestDto req)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        var (status, response) = _huAuth.LoginWithPassword(req);
        return StatusCode(status, response);
    }

    /// <summary>
    /// Returns the logged-in student's cached academic plan (0 HU server calls).
    /// Pass student session token in header: X-Hu-Session.
    /// </summary>
    [HttpGet("my-plan")]
    public async Task<IActionResult> GetMyPlan(
        [FromHeader(Name = "X-Hu-Session")] string? sessionToken,
        CancellationToken ct)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        Guid? studentId = User.TryGetUserId(out var uid) ? uid : null;
        var (status, response) = await _huAuth.GetOrRefreshPlanAsync(sessionToken, forceRefresh: false, ct, studentId);
        return StatusCode(status, response);
    }

    /// <summary>
    /// Explicitly refreshes the logged-in student's academic plan from HU using their auto-captured StudentNumber & encrypted FooterKey.
    /// </summary>
    [HttpPost("my-plan/refresh")]
    public async Task<IActionResult> RefreshMyPlan(
        [FromHeader(Name = "X-Hu-Session")] string? sessionToken,
        CancellationToken ct)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        Guid? studentId = User.TryGetUserId(out var uid) ? uid : null;
        var (status, response) = await _huAuth.GetOrRefreshPlanAsync(sessionToken, forceRefresh: true, ct, studentId);
        return StatusCode(status, response);
    }

    /// <summary>
    /// Streams the official HU Academic Plan PDF (fetched from HU's AcademicPlanLink) for the
    /// authenticated student to view directly in the page alongside their parsed courses.
    /// Admins/advisors are blocked (403) and no raw HU URL or student number is exposed.
    /// </summary>
    [HttpGet("my-plan/pdf")]
    public async Task<IActionResult> GetMyPlanPdf(
        [FromHeader(Name = "X-Hu-Session")] string? sessionToken,
        CancellationToken ct)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        Guid? studentId = User.TryGetUserId(out var uid) ? uid : null;
        var (status, pdfBytes, err) = await _huAuth.GetCachedOrFreshPlanPdfAsync(sessionToken, ct, studentId);
        if (status != 200 || pdfBytes is null)
        {
            return StatusCode(status, new ApiErrorResponse(new ApiErrorBody(
                "HU_PLAN_PDF_UNAVAILABLE",
                err ?? "Official HU study plan PDF is unavailable.",
                "ملف الخطة الدراسية الرسمي من بوابة الجامعة غير متاح حالياً.",
                [])));
        }

        Response.Headers["Content-Disposition"] = "inline; filename=\"hu-academic-plan.pdf\"";
        return File(pdfBytes, "application/pdf");
    }

    /// <summary>
    /// Fetches available courses in plan for the logged-in student using their stored encrypted FooterKey.
    /// </summary>
    [HttpGet("available-courses")]
    public async Task<IActionResult> GetMyAvailableCourses(
        [FromHeader(Name = "X-Hu-Session")] string? sessionToken,
        CancellationToken ct)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        Guid? studentId = User.TryGetUserId(out var uid) ? uid : null;
        var (status, response) = await _huAuth.GetAvailableCoursesAsync(sessionToken, ct, studentId);
        return StatusCode(status, response);
    }

    // =========================================================================
    // DIRECT / AUTO-SESSION SYNC
    // =========================================================================

    [HttpPost("sync-plan")]
    public async Task<IActionResult> SyncAcademicPlanDirect(
        [FromBody] HuSessionRequestDto? req,
        [FromHeader(Name = "X-Hu-Session")] string? sessionToken,
        CancellationToken ct)
    {
        if (IsForbiddenRoleForStudentData())
            return ForbiddenAdminPrivacy();

        // If StudentNumber / FooterKey are not provided, auto-resolve from the student's HU OTP session / JWT!
        if (req is null || string.IsNullOrWhiteSpace(req.StudentNumber) || string.IsNullOrWhiteSpace(req.FooterKey))
        {
            Guid? studentId = User.TryGetUserId(out var uid) ? uid : null;
            var (status, autoResponse) = await _huAuth.GetOrRefreshPlanAsync(sessionToken, forceRefresh: true, ct, studentId);
            return StatusCode(status, autoResponse);
        }

        // Uses the raw plaintext FooterKey (before encryption) to fetch & parse the online academic progress report
        var (success, pdfBytes, error) = await _huPortal.DownloadAcademicPlanPdfAsync(req.StudentNumber, req.FooterKey, ct);
        if (!success || pdfBytes is null)
        {
            return StatusCode(502, new HuSyncPlanResponseDto(
                Success: false,
                Source: "hu_portal",
                FromCache: false,
                Plan: null,
                Message: (error ?? "Failed to fetch academic plan PDF from HU portal.") + " Please upload your study plan PDF or image manually.",
                MessageAr: "تعذر جلب ملف الخطة الدراسية من بوابة الجامعة الهاشمية. يرجى رفع ملف الخطة الدراسية (PDF أو صورة) يدوياً.",
                OfferManualUpload: true));
        }

        var piiContext = new PiiRedactionContext(
            StudentName: User.FindFirstValue(ClaimTypes.Name),
            UniversityNumber: req.StudentNumber);

        var catalogCodes = await _planWorkflow.GetActiveCatalogCodesAsync(ct);
        var activeCatalog = catalogCodes.Count > 0 ? catalogCodes : null;
        var parsedPlan = _planParser.ParsePdf(pdfBytes, piiContext, activeCatalog);

        if (parsedPlan.Courses.Count == 0)
        {
            return Ok(new HuSyncPlanResponseDto(
                Success: false,
                Source: "hu_portal",
                FromCache: false,
                Plan: parsedPlan,
                Message: "No readable courses appeared in your online academic progress report. Please upload your study plan PDF or image manually.",
                MessageAr: "لم تظهر مواد مقروءة في تقرير التقدم الأكاديمي الإلكتروني. يرجى رفع ملف الخطة الدراسية (PDF أو صورة) يدوياً.",
                OfferManualUpload: true));
        }

        if (User.TryGetUserId(out var userId))
        {
            var saved = await _planWorkflow.SaveParsedPlanAsync(
                userId,
                parsedPlan,
                $"hu-{req.StudentNumber.Trim()}-plan.pdf",
                ct);
            parsedPlan = parsedPlan with { PlanId = saved.PlanId };
        }

        return Ok(new HuSyncPlanResponseDto(
            Success: true,
            Source: "hu_portal",
            FromCache: false,
            Plan: parsedPlan,
            Message: "Academic plan fetched online from HU portal and parsed. Please review and confirm.",
            MessageAr: "تم جلب الخطة الدراسية إلكترونياً من بوابة الجامعة وتحليلها بنجاح. يرجى المراجعة والتأكيد.",
            OfferManualUpload: false));
    }

    /// <summary>
    /// Enforces strict student-only confidentiality: admins and advisors can NEVER access
    /// student academic plans, student numbers, or HU portal endpoints.
    /// </summary>
    private bool IsForbiddenRoleForStudentData()
    {
        var role = User.FindFirstValue(ClaimTypes.Role)
            ?? User.FindFirstValue("role")
            ?? Request.Headers["X-User-Role"].FirstOrDefault();

        return !string.IsNullOrWhiteSpace(role) &&
               !role.Equals("student", StringComparison.OrdinalIgnoreCase);
    }

    private ObjectResult ForbiddenAdminPrivacy() => StatusCode(403, new ApiErrorResponse(new ApiErrorBody(
        "FORBIDDEN_STUDENT_PRIVACY",
        "Admins and advisors are not permitted to access student numbers, HU portal sessions, or personal academic plans.",
        "لا يُسمح للمشرفين أو الإداريين بالوصول إلى الأرقام الجامعية أو الخطط الدراسية الخاصة بالطلاب حفاظاً على الخصوصية.",
        [])));
}
