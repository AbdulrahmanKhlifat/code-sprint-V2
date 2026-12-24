using System.Text.Json;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;

namespace backend.Business;

public enum ResourceAccessStatus
{
    Ok,
    NotFound,
    Forbidden
}

public record ResourceAccessResult<T>(
    ResourceAccessStatus Status,
    T? Data = default,
    ErrorResponse? Error = null);

/// <summary>
/// Data access & server-side S3 student isolation service for student plans and schedules.
/// </summary>
public class StudentResourceService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly AppDbContext _db;

    public StudentResourceService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<StudyPlanResponse>> GetMyPlansAsync(Guid studentId)
    {
        var plans = await _db.StudentPlans
            .AsNoTracking()
            .Include(p => p.Courses)
            .Where(p => p.StudentId == studentId)
            .OrderByDescending(p => p.CreatedAt)
            .Take(20)
            .ToListAsync();

        return plans.Select(MapPlan).ToList();
    }

    public async Task<ResourceAccessResult<StudyPlanResponse>> GetPlanForStudentAsync(Guid planId, Guid currentUserId)
    {
        var plan = await _db.StudentPlans
            .AsNoTracking()
            .Include(p => p.Courses)
            .FirstOrDefaultAsync(p => p.Id == planId);

        if (plan is null)
        {
            return new ResourceAccessResult<StudyPlanResponse>(
                ResourceAccessStatus.NotFound,
                Error: new ErrorResponse(new ErrorPayload(
                    "PLAN_NOT_FOUND",
                    "Study plan not found.",
                    "الخطة الدراسية غير موجودة.")));
        }

        // S3: Strict server-side ownership check
        if (plan.StudentId != currentUserId)
        {
            return new ResourceAccessResult<StudyPlanResponse>(
                ResourceAccessStatus.Forbidden,
                Error: new ErrorResponse(new ErrorPayload(
                    "FORBIDDEN_STUDENT_RESOURCE",
                    "You do not have permission to access another student's study plan.",
                    "لا تملك صلاحية الوصول إلى خطة طالب آخر.")));
        }

        return new ResourceAccessResult<StudyPlanResponse>(ResourceAccessStatus.Ok, MapPlan(plan));
    }

    public async Task<ResourceAccessResult<bool>> DeletePlanForStudentAsync(Guid planId, Guid currentUserId)
    {
        var plan = await _db.StudentPlans.FirstOrDefaultAsync(p => p.Id == planId);

        if (plan is null)
        {
            return new ResourceAccessResult<bool>(
                ResourceAccessStatus.NotFound,
                Error: new ErrorResponse(new ErrorPayload(
                    "PLAN_NOT_FOUND",
                    "Study plan not found.",
                    "الخطة الدراسية غير موجودة.")));
        }

        // S3: Strict server-side ownership check
        if (plan.StudentId != currentUserId)
        {
            return new ResourceAccessResult<bool>(
                ResourceAccessStatus.Forbidden,
                Error: new ErrorResponse(new ErrorPayload(
                    "FORBIDDEN_STUDENT_RESOURCE",
                    "You do not have permission to delete another student's study plan.",
                    "لا تملك صلاحية حذف خطة طالب آخر.")));
        }

        _db.StudentPlans.Remove(plan);
        await _db.SaveChangesAsync();
        return new ResourceAccessResult<bool>(ResourceAccessStatus.Ok, true);
    }

    public async Task<ResourceAccessResult<SavedScheduleResponse>> GetScheduleForUserAsync(
        Guid scheduleId,
        Guid currentUserId,
        string currentUserRole)
    {
        var schedule = await _db.Schedules
            .AsNoTracking()
            .Include(s => s.Sections)
            .Include(s => s.AdvisorReviews)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);

        if (schedule is null)
        {
            return new ResourceAccessResult<SavedScheduleResponse>(
                ResourceAccessStatus.NotFound,
                Error: new ErrorResponse(new ErrorPayload(
                    "SCHEDULE_NOT_FOUND",
                    "Schedule not found.",
                    "الجدول الدراسي غير موجود.")));
        }

        // S3 & Article 18: Only the owning student can view their schedule,
        // or an advisor ONLY if the student explicitly requested a review.
        var isOwner = schedule.StudentId == currentUserId;
        var isAuthorizedAdvisor =
            string.Equals(currentUserRole, "advisor", StringComparison.OrdinalIgnoreCase) &&
            schedule.AdvisorReviews.Any();

        if (!isOwner && !isAuthorizedAdvisor)
        {
            return new ResourceAccessResult<SavedScheduleResponse>(
                ResourceAccessStatus.Forbidden,
                Error: new ErrorResponse(new ErrorPayload(
                    "FORBIDDEN_STUDENT_RESOURCE",
                    "You do not have permission to access another student's schedule.",
                    "لا تملك صلاحية الوصول إلى جدول طالب آخر.")));
        }

        return new ResourceAccessResult<SavedScheduleResponse>(ResourceAccessStatus.Ok, MapSchedule(schedule));
    }

    public async Task<(bool Connected, string? ActiveTerm)> GetHealthInfoAsync()
    {
        var canConnect = await _db.Database.CanConnectAsync();
        if (!canConnect)
        {
            return (false, null);
        }

        var activeTerm = await _db.DatasetMetadata
            .AsNoTracking()
            .Where(d => d.IsActive)
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => d.TermCode)
            .FirstOrDefaultAsync();

        return (true, activeTerm);
    }

    public static StudyPlanResponse MapPlan(StudentPlan plan)
    {
        var courses = plan.Courses.Select(c => new StudyPlanCourseDto(
            c.Id,
            c.RawCode,
            c.MatchedCatalogCode,
            c.CourseName,
            c.Credits,
            c.Grade,
            c.Status,
            c.IsRepeated,
            DeserializeList<string>(c.PreviousAttemptsJson),
            c.Confidence,
            c.NeedsReview,
            c.ReviewQuestion,
            c.ReviewQuestionAr,
            DeserializeList<string>(c.SuggestedCatalogCodesJson)
        )).ToList();

        return new StudyPlanResponse(
            plan.Id,
            plan.Status,
            plan.IsConfirmed,
            plan.PiiRedactionApplied,
            plan.CalculatedGpa,
            plan.PrintedGpa,
            plan.CalculatedCompletedHours,
            plan.PrintedCompletedHours,
            plan.TotalPlanHours,
            plan.IsOnProbation,
            plan.HasDiscrepancy,
            courses,
            DeserializeList<RequirementBucketDto>(plan.RequirementBucketsJson),
            DeserializeList<PlanQuestionDto>(plan.QuestionsJson),
            DeserializeList<string>(plan.WarningsJson));
    }

    public static SavedScheduleResponse MapSchedule(Schedule schedule)
    {
        var sections = schedule.Sections.Select(s => new ScheduleSectionDto(
            s.SectionId,
            s.CourseCode,
            s.CourseName,
            s.Credits,
            s.Difficulty,
            s.SectionNumber,
            string.IsNullOrWhiteSpace(s.Days)
                ? Array.Empty<string>()
                : s.Days.Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries),
            s.StartTime,
            s.EndTime,
            s.Room,
            s.IsTimeless,
            s.SeatsAvailable,
            s.IsConditional,
            s.ConditionalNote,
            s.CodeAliasNote
        )).ToList();

        return new SavedScheduleResponse(
            schedule.Id,
            schedule.StudentPlanId,
            schedule.TermCode,
            schedule.Rank,
            schedule.TotalCredits,
            schedule.HardCourseCount,
            schedule.AllPreferencesMet,
            DeserializeList<string>(schedule.UnmetPreferencesJson),
            sections,
            DeserializeList<string>(schedule.RuleChecksPassedJson),
            schedule.Explanation,
            schedule.ExplanationAr,
            DeserializeList<GuideCitationDto>(schedule.CitationsJson),
            schedule.AdvisorApproval,
            schedule.CreatedAt);
    }

    private static IReadOnlyList<T> DeserializeList<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<T>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? new List<T>();
        }
        catch
        {
            return Array.Empty<T>();
        }
    }
}
