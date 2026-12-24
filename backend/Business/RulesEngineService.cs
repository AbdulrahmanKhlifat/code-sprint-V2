using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;

namespace backend.Business;

/// <summary>
/// 100% deterministic C# registration rules engine enforcing R1–R9 from data/guide/registration-guide.md.
/// Never delegates rule checking to an LLM.
/// </summary>
public class RulesEngineService
{
    private static readonly Dictionary<string, decimal> GradePoints = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = 4.0m, ["A+"] = 4.0m, ["A-"] = 3.7m,
        ["B+"] = 3.3m, ["B"] = 3.0m, ["B-"] = 2.7m,
        ["C+"] = 2.3m, ["C"] = 2.0m, ["C-"] = 1.7m,
        ["D+"] = 1.3m, ["D"] = 1.0m, ["D-"] = 0.7m,
        ["F"] = 0.0m, ["E"] = 0.0m, ["Z"] = 0.0m,
        // Arabic letter grade mappings (report-sample/)
        ["أ"] = 4.0m, ["أ+"] = 4.0m, ["أ-"] = 3.7m,
        ["ا"] = 4.0m, ["ا+"] = 4.0m, ["ا-"] = 3.7m,
        ["ب+"] = 3.3m, ["ب"] = 3.0m, ["ب-"] = 2.7m,
        ["ج+"] = 2.3m, ["ج"] = 2.0m, ["ج-"] = 1.7m,
        ["د+"] = 1.3m, ["د"] = 1.0m, ["د-"] = 0.7m,
        ["هـ"] = 0.0m, ["ه"] = 0.0m, ["و"] = 0.0m, ["ر"] = 0.0m
    };

    private static readonly HashSet<string> NonPassingGrades = new(StringComparer.OrdinalIgnoreCase)
    {
        "F", "E", "Z", "U", "NC", "NP", "W", "WF", "I", "INC", "IP", "IN_PROGRESS",
        "هـ", "ه", "و", "ر", "راسب", "منسحب", "غير مكتمل", "تدرس"
    };

    public const string FieldTrainingCode = "7704041122";

    private readonly AppDbContext? _db;
    private readonly Dictionary<int, (int Page, string VerbatimQuote)> _articleQuotes;

    public RulesEngineService(AppDbContext db, IWebHostEnvironment env)
        : this(Path.Combine(env.ContentRootPath, "..", "data", "guide", "registration-guide.md"))
    {
        _db = db;
    }

    /// <summary>
    /// Pure deterministic constructor usable directly in xUnit tests without ASP.NET host or DB.
    /// </summary>
    public RulesEngineService(string? guideFilePath = null)
    {
        _articleQuotes = LoadArticleQuotes(guideFilePath);
    }

    public async Task<ResourceAccessResult<ValidateScheduleResponse>> ValidateScheduleFromDbAsync(
        ValidateScheduleRequest request,
        Guid currentUserId)
    {
        if (_db is null)
        {
            throw new InvalidOperationException("Database context is required for DB-backed validation.");
        }

        var plan = await _db.StudentPlans
            .AsNoTracking()
            .Include(p => p.Courses)
            .FirstOrDefaultAsync(p => p.Id == request.PlanId);

        if (plan is null)
        {
            return new ResourceAccessResult<ValidateScheduleResponse>(
                ResourceAccessStatus.NotFound,
                Error: new ErrorResponse(new ErrorPayload(
                    "PLAN_NOT_FOUND",
                    "Study plan not found.",
                    "الخطة الدراسية غير موجودة.")));
        }

        // S3: Strict server-side ownership verification
        if (plan.StudentId != currentUserId)
        {
            return new ResourceAccessResult<ValidateScheduleResponse>(
                ResourceAccessStatus.Forbidden,
                Error: new ErrorResponse(new ErrorPayload(
                    "FORBIDDEN_STUDENT_RESOURCE",
                    "You do not have permission to validate a schedule for another student's plan.",
                    "لا تملك صلاحية التحقق من جدول لخطة طالب آخر.")));
        }

        var activeTerm = await _db.DatasetMetadata
            .AsNoTracking()
            .Where(m => m.IsActive)
            .OrderByDescending(m => m.UploadedAt)
            .Select(m => m.TermCode)
            .FirstOrDefaultAsync() ?? "2026-2";

        var catalogCourses = await _db.Courses
            .AsNoTracking()
            .Where(c => c.TermCode == activeTerm)
            .ToListAsync();

        var offeredSections = await _db.Sections
            .AsNoTracking()
            .Where(s => s.TermCode == activeTerm)
            .ToListAsync();

        var offeredById = offeredSections.ToDictionary(s => s.Id);
        var candidateSections = new List<Section>();
        var missingSectionIds = new List<Guid>();

        foreach (var secId in request.SectionIds)
        {
            if (offeredById.TryGetValue(secId, out var sec))
            {
                candidateSections.Add(sec);
            }
            else
            {
                missingSectionIds.Add(secId);
            }
        }

        var response = ValidateSchedule(
            plan,
            candidateSections,
            catalogCourses,
            offeredSections,
            request.AdvisorApproval,
            missingSectionIds: missingSectionIds);

        return new ResourceAccessResult<ValidateScheduleResponse>(ResourceAccessStatus.Ok, response);
    }

    /// <summary>
    /// Pure deterministic validation of a candidate schedule against ALL nine rules (R1–R9).
    /// Collects and returns EVERY violated rule (never stops at the first violation).
    /// </summary>
    public ValidateScheduleResponse ValidateSchedule(
        StudentPlan plan,
        IReadOnlyList<Section> candidateSections,
        IReadOnlyList<Course> catalogCourses,
        IReadOnlyList<Section> offeredTimetableSections,
        bool advisorApproval = false,
        bool isGraduatingTerm = false,
        bool allowConditionalInProgressPrereq = true,
        IReadOnlyList<Guid>? missingSectionIds = null)
    {
        var violations = new List<RuleViolationDto>();
        var conditionalNotes = new List<string>();

        var catalogByCode = catalogCourses
            .GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var offeredIdSet = offeredTimetableSections.Select(s => s.Id).ToHashSet();
        var offeredKeySet = offeredTimetableSections
            .Select(s => $"{s.CourseCode.Trim()}|{s.SectionNumber.Trim()}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Build student's effective course history per Article 12 (latest attempt counts if repeated)
        var (passedCodes, inProgressCodes, effectiveGradeByCode) = BuildStudentCourseMap(plan.Courses);

        var isOnProbation = plan.IsOnProbation || plan.CalculatedGpa < 2.0m;

        // Pre-compute canonical course codes present in the candidate schedule (for R2 corequisite check)
        var scheduledCanonicalCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var resolvedItems = new List<(Section Section, string CanonicalCode, Course? CatalogCourse, bool IsOffered)>();

        if (missingSectionIds is not null)
        {
            foreach (var missingId in missingSectionIds)
            {
                violations.Add(CreateViolation(
                    "R6", 8,
                    $"Section '{missingId}' is not offered in the active term timetable.",
                    $"الشعبة '{missingId}' غير مطروحة في الجدول الدراسي للفصل الحالي."));
            }
        }

        foreach (var section in candidateSections)
        {
            var canonicalCode = ResolveCanonicalCode(section, catalogByCode);
            catalogByCode.TryGetValue(canonicalCode, out var catalogCourse);

            var isOffered = offeredIdSet.Contains(section.Id) ||
                            offeredKeySet.Contains($"{section.CourseCode.Trim()}|{section.SectionNumber.Trim()}");

            scheduledCanonicalCodes.Add(canonicalCode);
            resolvedItems.Add((section, canonicalCode, catalogCourse, isOffered));
        }

        // --- R6: Course offered this term (Article 8) ---
        foreach (var item in resolvedItems)
        {
            if (!item.IsOffered)
            {
                violations.Add(CreateViolation(
                    "R6", 8,
                    $"Course {item.Section.CourseCode} (section {item.Section.SectionNumber}) is not offered in the current term timetable.",
                    $"المادة {item.Section.CourseCode} (شعبة {item.Section.SectionNumber}) غير مطروحة في الجدول الدراسي للفصل الحالي."));
            }
            else if (item.CatalogCourse is null)
            {
                violations.Add(CreateViolation(
                    "R6", 8,
                    $"Course {item.Section.CourseCode} does not exist in the loaded course catalog.",
                    $"المادة {item.Section.CourseCode} غير موجودة في دليل المواد المحمّل."));
            }
        }

        // --- R8: One section per course (Article 10) ---
        var duplicateCourses = resolvedItems
            .GroupBy(i => i.CanonicalCode, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1);

        foreach (var dup in duplicateCourses)
        {
            violations.Add(CreateViolation(
                "R8", 10,
                $"Course {dup.Key} has {dup.Count()} sections in the schedule; only one section per course is allowed.",
                $"تم اختيار {dup.Count()} شعب للمادة {dup.Key}؛ لا يجوز تسجيل أكثر من شعبة واحدة لنفس المادة."));
        }

        // --- R5: Free seat required if timetable lists seats (Article 10) ---
        foreach (var item in resolvedItems)
        {
            if (item.Section.Seats.HasValue && item.Section.Seats.Value <= 0)
            {
                violations.Add(CreateViolation(
                    "R5", 10,
                    $"Course {item.CanonicalCode} (section {item.Section.SectionNumber}) has 0 available seats (full).",
                    $"الشعبة {item.Section.SectionNumber} للمادة {item.CanonicalCode} مكتملة السعة (0 مقاعد شاغرة)."));
            }
        }

        // --- R1 (Article 6), R2 (Article 7), R7 (Article 12) per unique scheduled course ---
        var checkedCourses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in resolvedItems)
        {
            if (!checkedCourses.Add(item.CanonicalCode))
                continue;

            // R7: Passed course cannot be repeated unless grade < C (Article 12)
            if (effectiveGradeByCode.TryGetValue(item.CanonicalCode, out var history))
            {
                if (IsPassedAndNotRepeatable(history.Grade, history.Status))
                {
                    violations.Add(CreateViolation(
                        "R7", 12,
                        $"Course {item.CanonicalCode} was already passed with grade '{history.Grade}' (>= C) and cannot be repeated.",
                        $"المادة {item.CanonicalCode} ناجح فيها سابقاً بتقدير '{history.Grade}' (C فأعلى) ولا يجوز إعادتها."));
                }
            }

            if (item.CatalogCourse is null)
                continue;

            // R1: Prerequisites passed >= D (F, W, I do not count) (Article 6)
            foreach (var prereq in ParseCodeList(item.CatalogCourse.Prerequisites))
            {
                if (passedCodes.Contains(prereq))
                    continue;

                if (inProgressCodes.Contains(prereq))
                {
                    if (allowConditionalInProgressPrereq)
                    {
                        conditionalNotes.Add(
                            $"Course {item.CanonicalCode} depends on in-progress prerequisite {prereq} (تدرس) and is conditional on passing it.");
                        continue;
                    }
                }

                var failReason = effectiveGradeByCode.TryGetValue(prereq, out var prevPrereq)
                    ? $"grade '{prevPrereq.Grade ?? prevPrereq.Status}' does not count as passing (>= D)"
                    : "not yet passed";

                violations.Add(CreateViolation(
                    "R1", 6,
                    $"Course {item.CanonicalCode} requires prerequisite {prereq} ({failReason}).",
                    $"المادة {item.CanonicalCode} تتطلب النجاح في المتطلب السابق {prereq} بتقدير D أو أعلى."));
            }

            // R2: Corequisite already passed OR in the same schedule (Article 7)
            foreach (var coreq in ParseCodeList(item.CatalogCourse.Corequisites))
            {
                if (passedCodes.Contains(coreq) || inProgressCodes.Contains(coreq) || scheduledCanonicalCodes.Contains(coreq))
                    continue;

                violations.Add(CreateViolation(
                    "R2", 7,
                    $"Course {item.CanonicalCode} requires corequisite {coreq} to be already passed or included in the same schedule.",
                    $"المادة {item.CanonicalCode} تتطلب تسجيل المتطلب المتزامن {coreq} في الفصل نفسه أو النجاح فيه سابقاً."));
            }
        }

        // --- R3: Zero time overlap, not even 1 minute (Article 9); timeless sections clash with nothing ---
        for (var i = 0; i < resolvedItems.Count; i++)
        {
            var a = resolvedItems[i];
            if (IsSectionTimeless(a.Section)) continue;

            for (var j = i + 1; j < resolvedItems.Count; j++)
            {
                var b = resolvedItems[j];
                if (IsSectionTimeless(b.Section)) continue;

                if (SectionsOverlap(a.Section, b.Section, out var overlapDays))
                {
                    violations.Add(CreateViolation(
                        "R3", 9,
                        $"Time conflict on {string.Join("/", overlapDays)} between {a.CanonicalCode} sec {a.Section.SectionNumber} ({a.Section.StartTime}-{a.Section.EndTime}) and {b.CanonicalCode} sec {b.Section.SectionNumber} ({b.Section.StartTime}-{b.Section.EndTime}).",
                        $"تعارض موعد يوم {string.Join("/", overlapDays)} بين {a.CanonicalCode} شعبة {a.Section.SectionNumber} ({a.Section.StartTime}-{a.Section.EndTime}) و{b.CanonicalCode} شعبة {b.Section.SectionNumber} ({b.Section.StartTime}-{b.Section.EndTime})."));
                }
            }
        }

        // --- Field Training Exclusivity Rule: MUST be taken alone (0 other courses) ---
        var uniqueCourseItems = resolvedItems
            .GroupBy(i => i.CanonicalCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var fieldTrainingItem = uniqueCourseItems
            .FirstOrDefault(i => IsFieldTraining(i.CanonicalCode, i.CatalogCourse?.Name ?? i.Section.CourseName));
        var isSoloFieldTraining = fieldTrainingItem.Section is not null && uniqueCourseItems.Count == 1;

        if (fieldTrainingItem.Section is not null && uniqueCourseItems.Count > 1)
        {
            violations.Add(CreateViolation(
                "FIELD_TRAINING_EXCLUSIVE", 17,
                $"Field Training ({fieldTrainingItem.CanonicalCode}) cannot be scheduled alongside any other course in the same semester.",
                $"التدريب الميداني ({fieldTrainingItem.CanonicalCode}) لا يمكن تسجيله مع أي مادة أخرى في نفس الفصل."));
        }

        // --- R4: Credit load limits (Articles 3, 4, 5) ---
        var totalCredits = resolvedItems.Sum(i => i.CatalogCourse?.Credits ?? i.Section.Credits ?? 0);

        if (totalCredits < 12 && !isGraduatingTerm && !isSoloFieldTraining)
        {
            violations.Add(CreateViolation(
                "R4", 3,
                $"Total credit hours ({totalCredits}) is below the minimum allowed load of 12 credit hours.",
                $"العبء الدراسي ({totalCredits} ساعة) أقل من الحد الأدنى المسموح به وهو 12 ساعة معتمدة."));
        }

        if (isOnProbation)
        {
            if (totalCredits > 12)
            {
                violations.Add(CreateViolation(
                    "R4", 5,
                    $"Student is on academic probation (GPA {plan.CalculatedGpa:F2} < 2.0); maximum allowed load is 12 credit hours (requested {totalCredits}).",
                    $"الطالب موضوع تحت الإنذار الأكاديمي (المعدل {plan.CalculatedGpa:F2} أقل من 2.0)؛ الحد الأقصى المسموح به هو 12 ساعة معتمدة (المطلوب {totalCredits})."));
            }
        }
        else
        {
            if (totalCredits > 21)
            {
                violations.Add(CreateViolation(
                    "R4", 4,
                    $"Total credit hours ({totalCredits}) exceeds the absolute maximum of 21 credit hours.",
                    $"العبء الدراسي ({totalCredits} ساعة) يتجاوز الحد الأقصى المطلق البالغ 21 ساعة معتمدة."));
            }
            else if (totalCredits > 18)
            {
                var missingReasons = new List<string>();
                if (plan.CalculatedGpa < 3.0m)
                    missingReasons.Add($"GPA is {plan.CalculatedGpa:F2} (requires >= 3.00)");
                if (!advisorApproval)
                    missingReasons.Add("academic advisor approval is required");

                if (missingReasons.Count > 0)
                {
                    violations.Add(CreateViolation(
                        "R4", 4,
                        $"Credit load above 18 ({totalCredits} hours, up to 21) is not permitted: {string.Join(" and ", missingReasons)}.",
                        $"لا يجوز تجاوز 18 ساعة ({totalCredits} ساعة) إلا بمعدل تراكمي 3.0 فأعلى وموافقة المرشد الأكاديمي."));
                }
            }
        }

        // --- R9: Hard courses cap (difficulty 4 or 5): max 2 normally, max 1 on probation (Article 11) ---
        var hardCourses = resolvedItems
            .GroupBy(i => i.CanonicalCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Where(i => i.CatalogCourse is not null && i.CatalogCourse.Difficulty >= 4)
            .ToList();

        var maxHard = isOnProbation ? 1 : 2;
        if (hardCourses.Count > maxHard)
        {
            var hardList = string.Join(", ", hardCourses.Select(h => $"{h.CanonicalCode}(diff {h.CatalogCourse!.Difficulty})"));
            violations.Add(CreateViolation(
                "R9", 11,
                $"Schedule contains {hardCourses.Count} hard courses ({hardList}); maximum allowed is {maxHard}{(isOnProbation ? " on academic probation" : "")}.",
                $"الجدول يحتوي على {hardCourses.Count} مواد صعبة (درجة صعوبة 4 أو 5)؛ الحد الأقصى المسموح به هو {maxHard}{(isOnProbation ? " تحت الإنذار الأكاديمي" : "")}."));
        }

        return new ValidateScheduleResponse(
            IsValid: violations.Count == 0,
            TotalCredits: totalCredits,
            Violations: violations,
            ConditionalNotes: conditionalNotes);
    }

    public static bool IsFieldTraining(string? courseCode, string? courseName)
    {
        if (!string.IsNullOrWhiteSpace(courseCode) &&
            string.Equals(courseCode.Trim(), FieldTrainingCode, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(courseName))
            return false;

        var norm = CsvLoaderService.NormalizeCourseName(courseName);
        return norm.Contains("field training", StringComparison.OrdinalIgnoreCase) ||
               norm.Contains("التدريب الميداني", StringComparison.Ordinal) ||
               norm.Contains("تدريب ميداني", StringComparison.Ordinal);
    }

    public static bool IsSectionTimeless(Section section) =>
        section.IsTimeless ||
        (string.IsNullOrWhiteSpace(section.Days) &&
         string.IsNullOrWhiteSpace(section.StartTime) &&
         string.IsNullOrWhiteSpace(section.EndTime));

    /// <summary>
    /// Checks whether two timed sections overlap by even 1 minute on any shared day.
    /// Strict interval intersection: startA < endB && startB < endA.
    /// </summary>
    public static bool SectionsOverlap(Section a, Section b, out List<string> sharedDays)
    {
        sharedDays = new List<string>();
        if (IsSectionTimeless(a) || IsSectionTimeless(b))
            return false;

        var daysA = ParseDaySet(a.Days);
        var daysB = ParseDaySet(b.Days);
        sharedDays = daysA.Intersect(daysB, StringComparer.OrdinalIgnoreCase).ToList();

        if (sharedDays.Count == 0)
            return false;

        if (!TryParseTime(a.StartTime, out var startA) ||
            !TryParseTime(a.EndTime, out var endA) ||
            !TryParseTime(b.StartTime, out var startB) ||
            !TryParseTime(b.EndTime, out var endB))
        {
            return false;
        }

        return startA < endB && startB < endA;
    }

    public static bool IsPassingGrade(string? grade, string? status)
    {
        if (string.Equals(status, "in_progress", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "withdrawn", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "incomplete", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "unreadable", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(grade))
            return string.Equals(status, "passed", StringComparison.OrdinalIgnoreCase);

        var g = grade.Trim();
        if (string.Equals(g, "تدرس", StringComparison.OrdinalIgnoreCase))
            return false;

        if (NonPassingGrades.Contains(g))
            return false;

        if (string.Equals(g, "P", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(g, "ناجح", StringComparison.OrdinalIgnoreCase))
            return true;

        return GradePoints.TryGetValue(g, out var pts) && pts >= 0.7m; // D- (0.7) / D (1.0) or higher
    }

    public static bool IsPassedAndNotRepeatable(string? grade, string? status)
    {
        if (!IsPassingGrade(grade, status))
            return false;

        if (string.IsNullOrWhiteSpace(grade))
            return true;

        var g = grade.Trim();
        if (string.Equals(g, "P", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(g, "ناجح", StringComparison.OrdinalIgnoreCase))
            return true;

        // Article 12: Cannot repeat if grade is C (2.0) or higher; allowed if strictly below C (< 2.0)
        return GradePoints.TryGetValue(g, out var pts) && pts >= 2.0m;
    }

    public static List<string> ParseCodeList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new List<string>();

        return raw
            .Split(new[] { ';', '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s) && !string.Equals(s, "none", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static (HashSet<string> Passed, HashSet<string> InProgress, Dictionary<string, (string? Grade, string Status)> Effective)
        BuildStudentCourseMap(IEnumerable<StudentPlanCourse> courses)
    {
        var effective = new Dictionary<string, (string? Grade, string Status)>(StringComparer.OrdinalIgnoreCase);

        // Preserve order so the latest entry wins if a course appears multiple times (Article 12)
        foreach (var course in courses)
        {
            var code = !string.IsNullOrWhiteSpace(course.MatchedCatalogCode)
                ? course.MatchedCatalogCode.Trim()
                : course.RawCode.Trim();

            if (string.IsNullOrWhiteSpace(code))
                continue;

            effective[code] = (course.Grade?.Trim(), course.Status.Trim());
        }

        var passed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var inProgress = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (code, entry) in effective)
        {
            if (string.Equals(entry.Status, "in_progress", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.Grade, "تدرس", StringComparison.OrdinalIgnoreCase))
            {
                inProgress.Add(code);
            }
            else if (IsPassingGrade(entry.Grade, entry.Status))
            {
                passed.Add(code);
            }
        }

        return (passed, inProgress, effective);
    }

    private static string ResolveCanonicalCode(Section section, Dictionary<string, Course> catalogByCode)
    {
        if (!string.IsNullOrWhiteSpace(section.MatchedCatalogCode) &&
            catalogByCode.ContainsKey(section.MatchedCatalogCode.Trim()))
        {
            return section.MatchedCatalogCode.Trim();
        }

        if (catalogByCode.ContainsKey(section.CourseCode.Trim()))
        {
            return section.CourseCode.Trim();
        }

        if (!string.IsNullOrWhiteSpace(section.CourseName))
        {
            var normName = CsvLoaderService.NormalizeCourseName(section.CourseName);
            var matched = catalogByCode.Values.FirstOrDefault(c =>
                CsvLoaderService.NormalizeCourseName(c.Name) == normName);
            if (matched is not null)
                return matched.Code;
        }

        return section.CourseCode.Trim();
    }

    private static HashSet<string> ParseDaySet(string? rawDays)
    {
        if (string.IsNullOrWhiteSpace(rawDays))
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return rawDays
            .Split(new[] { '|', ',', '/', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(d => d.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static bool TryParseTime(string? rawTime, out TimeOnly time)
    {
        if (string.IsNullOrWhiteSpace(rawTime))
        {
            time = default;
            return false;
        }

        var formats = new[] { "H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss" };
        return TimeOnly.TryParseExact(rawTime.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    public GuideCitationDto? GetGuideCitation(int articleNumber, string? ruleCode = null)
    {
        if (_articleQuotes.TryGetValue(articleNumber, out var quoteInfo))
        {
            return new GuideCitationDto(articleNumber, quoteInfo.Page, quoteInfo.VerbatimQuote, ruleCode);
        }

        return null;
    }

    private RuleViolationDto CreateViolation(string ruleCode, int articleNumber, string message, string messageAr)
    {
        if (_articleQuotes.TryGetValue(articleNumber, out var quoteInfo))
        {
            return new RuleViolationDto(ruleCode, articleNumber, quoteInfo.Page, message, messageAr, quoteInfo.VerbatimQuote);
        }

        return new RuleViolationDto(ruleCode, articleNumber, DefaultPageForArticle(articleNumber), message, messageAr, null);
    }

    private static int DefaultPageForArticle(int article) => article switch
    {
        1 or 2 => 1,
        3 or 4 or 5 => 2,
        6 or 7 or 8 => 3,
        9 or 10 or 11 => 4,
        12 or 13 or 14 => 5,
        15 => 6,
        16 or 17 => 7,
        _ => 8
    };

    private static Dictionary<int, (int Page, string VerbatimQuote)> LoadArticleQuotes(string? guideFilePath)
    {
        var result = new Dictionary<int, (int Page, string VerbatimQuote)>();
        var path = ResolveGuidePath(guideFilePath);
        if (path is null || !File.Exists(path))
            return result;

        var lines = File.ReadAllLines(path, Encoding.UTF8);
        var currentPage = 1;
        int? currentArticle = null;
        var articleLines = new List<string>();

        void Flush()
        {
            if (currentArticle.HasValue && articleLines.Count > 0 && !result.ContainsKey(currentArticle.Value))
            {
                result[currentArticle.Value] = (currentPage, string.Join("\n", articleLines));
            }
            articleLines.Clear();
        }

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            var pageMatch = Regex.Match(line, @"^<!--\s*page:\s*(\d+)\s*-->$", RegexOptions.IgnoreCase);
            if (pageMatch.Success)
            {
                Flush();
                currentArticle = null;
                currentPage = int.Parse(pageMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                continue;
            }

            var articleMatch = Regex.Match(line, @"^###\s+المادة\s+(\d+)");
            if (articleMatch.Success)
            {
                Flush();
                currentArticle = int.Parse(articleMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                continue;
            }

            if (line.StartsWith("##"))
            {
                Flush();
                currentArticle = null;
                continue;
            }

            if (currentArticle.HasValue && !string.IsNullOrWhiteSpace(line))
            {
                articleLines.Add(line);
            }
        }

        Flush();
        return result;
    }

    private static string? ResolveGuidePath(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
            return explicitPath;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 7 && dir is not null; depth++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "data", "guide", "registration-guide.md");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }
}
