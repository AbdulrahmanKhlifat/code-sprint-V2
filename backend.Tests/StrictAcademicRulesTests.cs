using backend.Business;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace backend.Tests;

public class StrictAcademicRulesTests
{
    private readonly RulesEngineService _rules = new();
    private readonly EligibilityService _eligibility;
    private readonly ScheduleGeneratorService _generator;

    public StrictAcademicRulesTests()
    {
        _eligibility = new EligibilityService(_rules);
        _generator = new ScheduleGeneratorService(_eligibility, _rules);
    }

    // -------------------------------------------------------------------------
    // 1. Strict Grade Symbol & Course Code Verification (W, WF, F, Z, U, NC, I, IP, D-, P)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("W", "withdrawn")]
    [InlineData("WF", "withdrawn")]
    [InlineData("F", "failed")]
    [InlineData("Z", "failed")]
    [InlineData("U", "failed")]
    [InlineData("NC", "failed")]
    [InlineData("I", "incomplete")]
    [InlineData("IP", "in_progress")]
    public void StrictGrades_NonPassingSymbols_AreNotCompleted_AndDoNotSatisfyR1(string gradeSymbol, string expectedStatus)
    {
        // A. Parser normalizer classifies every symbol accurately
        var (canonical, status) = ArabicTextNormalizer.ParseGradeAndStatus(gradeSymbol);
        Assert.NotNull(canonical);
        Assert.Equal(expectedStatus, status);

        // B. Plan parser does NOT count them as completed credit hours
        var parser = new PlanParserService(new PiiRedactorService());
        var parsed = parser.ParseExtractedText($"2024-1 {gradeSymbol} 3 Intro Programming CS101\n");
        var row = Assert.Single(parsed.Courses);
        Assert.Equal(expectedStatus, row.Status);
        Assert.Equal(0, parsed.CalculatedCompletedHours);

        // C. RulesEngine R1 rejects them as prerequisites (strictly disallowing in-progress too when checking strict pass)
        var catalog = new List<Course>
        {
            new() { Code = "CS101", Name = "Intro", Credits = 3, Difficulty = 2 },
            new() { Code = "CS201", Name = "Data Structures", Credits = 3, Prerequisites = "CS101", Difficulty = 3 },
            new() { Code = "CS202", Name = "Web", Credits = 3, Difficulty = 2 },
            new() { Code = "CS203", Name = "HCI", Credits = 3, Difficulty = 2 },
            new() { Code = "CS204", Name = "Ethics", Credits = 3, Difficulty = 1 }
        };
        var timetable = catalog.Select((c, i) => new Section
        {
            Id = Guid.NewGuid(),
            TermCode = "2026-2",
            CourseCode = c.Code,
            MatchedCatalogCode = c.Code,
            SectionNumber = "1",
            Days = "Sun|Tue",
            StartTime = $"{9 + i}:00",
            EndTime = $"{10 + i}:00",
            Seats = 15
        }).ToList();

        var plan = new StudentPlan
        {
            CalculatedGpa = 2.50m,
            IsConfirmed = true,
            Status = "confirmed",
            Courses = new List<StudentPlanCourse>
            {
                new() { RawCode = "CS101", MatchedCatalogCode = "CS101", Credits = 3, Grade = canonical, Status = expectedStatus }
            }
        };

        var check = _rules.ValidateSchedule(
            plan,
            timetable.Where(s => s.CourseCode != "CS101").ToList(),
            catalog,
            timetable,
            allowConditionalInProgressPrereq: false);

        Assert.False(check.IsValid);
        Assert.Contains(check.Violations, v => v.RuleCode == "R1" && v.ArticleNumber == 6);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("A-")]
    [InlineData("B+")]
    [InlineData("B")]
    [InlineData("B-")]
    [InlineData("C+")]
    [InlineData("C")]
    [InlineData("C-")]
    [InlineData("D+")]
    [InlineData("D")]
    [InlineData("D-")]
    [InlineData("P")]
    public void StrictGrades_PassingSymbols_CountAsCompleted_AndSatisfyR1(string gradeSymbol)
    {
        var (canonical, status) = ArabicTextNormalizer.ParseGradeAndStatus(gradeSymbol);
        Assert.Equal("passed", status);
        Assert.True(RulesEngineService.IsPassingGrade(canonical, status));

        var parser = new PlanParserService(new PiiRedactorService());
        var parsed = parser.ParseExtractedText($"2024-1 {gradeSymbol} 3 Intro Programming CS101\n");
        Assert.Equal(3, parsed.CalculatedCompletedHours);
        Assert.Equal("passed", Assert.Single(parsed.Courses).Status);
    }

    [Fact]
    public async Task StrictVerification_UnrecognizedGradeAndUnknownCatalogCode_AreFlaggedAndBlockedFromConfirm()
    {
        var catalogCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CS101", "CS201" };
        var parser = new PlanParserService(new PiiRedactorService());

        // 1. Unknown course code NOT in catalog.csv -> NeedsReview = true, MatchedCatalogCode = null, UNKNOWN_COURSE question
        var unknownCodePlan = parser.ParseExtractedText(
            "2024-1 B+ 3 Mystery Course CS999\n",
            catalogCodes: catalogCodes);
        var unknownRow = Assert.Single(unknownCodePlan.Courses);
        Assert.True(unknownRow.NeedsReview);
        Assert.Null(unknownRow.MatchedCatalogCode);
        Assert.Contains(unknownCodePlan.Questions, q => q.Type == "UNKNOWN_COURSE");

        // 2. Unrecognized grade symbol ("QQ") -> status = unreadable, NeedsReview = true, UNREADABLE_GRADE question
        var badGradePlan = parser.ParseExtractedText(
            "2024-1 QQ 3 Intro Programming CS101\n",
            catalogCodes: catalogCodes);
        var badGradeRow = Assert.Single(badGradePlan.Courses);
        Assert.Equal("unreadable", badGradeRow.Status);
        Assert.True(badGradeRow.NeedsReview);
        Assert.Contains(badGradePlan.Questions, q => q.Type == "UNREADABLE_GRADE");

        // 3. PlanWorkflowService.ConfirmPlanAsync rejects confirming unknown catalog code or unrecognized grade
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AppDbContext(options);

        var studentId = Guid.NewGuid();
        db.DatasetMetadata.Add(new DatasetMetadata { DatasetType = "catalog", TermCode = "2026-2", FileName = "catalog.csv", IsActive = true });
        db.Courses.Add(new Course { TermCode = "2026-2", Code = "CS101", Name = "Intro", Credits = 3, Difficulty = 2 });

        var rowId = Guid.NewGuid();
        var plan = new StudentPlan
        {
            StudentId = studentId,
            Status = "draft",
            IsConfirmed = false,
            Courses = new List<StudentPlanCourse>
            {
                new() { Id = rowId, RawCode = "CS999", MatchedCatalogCode = null, Credits = 3, Grade = "B+", Status = "passed", NeedsReview = true }
            }
        };
        db.StudentPlans.Add(plan);
        await db.SaveChangesAsync();

        var workflow = new PlanWorkflowService(db, parser);
        var (statusCode, _, error) = await workflow.ConfirmPlanAsync(
            plan.Id,
            studentId,
            new ConfirmPlanRequest(3.3m, 3, new[] { new ConfirmPlanCourseUpdate(rowId, "CS999", "B+", "passed") }, null));

        Assert.Equal(400, statusCode);
        Assert.Equal("UNRESOLVED_AMBIGUITIES", error!.Error.Code);

        // Also reject an unrecognized grade symbol even when course code IS valid
        var (badGradeStatus, _, badGradeErr) = await workflow.ConfirmPlanAsync(
            plan.Id,
            studentId,
            new ConfirmPlanRequest(3.3m, 3, new[] { new ConfirmPlanCourseUpdate(rowId, "CS101", "ZZZ", "passed") }, null));

        Assert.Equal(400, badGradeStatus);
        Assert.Equal("UNRESOLVED_AMBIGUITIES", badGradeErr!.Error.Code);
    }

    [Fact]
    public async Task ConfirmPlan_AppliesInlineCourseCodeGradeCreditsAndAcknowledged_AndRecalculatesGpa()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AppDbContext(options);

        var studentId = Guid.NewGuid();
        db.DatasetMetadata.Add(new DatasetMetadata { DatasetType = "catalog", TermCode = "2026-2", FileName = "catalog.csv", IsActive = true });
        db.Courses.Add(new Course { TermCode = "2026-2", Code = "CS101", Name = "Intro", Credits = 3, Difficulty = 2 });

        var row1Id = Guid.NewGuid();
        var row2Id = Guid.NewGuid();
        var plan = new StudentPlan
        {
            StudentId = studentId,
            Status = "draft",
            IsConfirmed = false,
            CalculatedGpa = 0m,
            CalculatedCompletedHours = 0,
            Courses = new List<StudentPlanCourse>
            {
                // Unreadable grade + O/0 typo code
                new() { Id = row1Id, RawCode = "CS1O1", MatchedCatalogCode = null, Credits = 3, Grade = null, Status = "unreadable", NeedsReview = true },
                // Unknown transfer course with valid grade
                new() { Id = row2Id, RawCode = "TR900", MatchedCatalogCode = null, Credits = 2, Grade = "B", Status = "passed", NeedsReview = true }
            }
        };
        db.StudentPlans.Add(plan);
        await db.SaveChangesAsync();

        var workflow = new PlanWorkflowService(db, new PlanParserService(new PiiRedactorService()));
        var (status, data, err) = await workflow.ConfirmPlanAsync(
            plan.Id,
            studentId,
            new ConfirmPlanRequest(
                ConfirmedGpa: null,
                ConfirmedCompletedHours: null,
                Courses: new[]
                {
                    new ConfirmPlanCourseUpdate(row1Id, null, "A", null, CourseCode: "CS101", Credits: 4, Acknowledged: true),
                    new ConfirmPlanCourseUpdate(row2Id, null, "B", null, CourseCode: "TR900", Credits: 2, Acknowledged: true)
                },
                ResolvedQuestionIds: null));

        Assert.Null(err);
        Assert.Equal(200, status);
        Assert.NotNull(data);
        Assert.True(data!.IsConfirmed);
        Assert.Equal("confirmed", data.Status);
        // 4 cr * 4.0 (A) + 2 cr * 3.0 (B) = 22 / 6 = 3.67 GPA, 6 completed hours
        Assert.Equal(6, data.CalculatedCompletedHours);
        Assert.Equal(3.67m, data.CalculatedGpa);

        var persisted = await db.StudentPlans.Include(p => p.Courses).FirstAsync(p => p.Id == plan.Id);
        var persistedRow1 = persisted.Courses.First(c => c.Id == row1Id);
        Assert.Equal("CS101", persistedRow1.MatchedCatalogCode);
        Assert.Equal("A", persistedRow1.Grade);
        Assert.Equal(4, persistedRow1.Credits);
        Assert.Equal("passed", persistedRow1.Status);
        Assert.False(persistedRow1.NeedsReview);
    }

    // -------------------------------------------------------------------------
    // 2. Field Training Exclusivity Rule (7704041122 / التدريب الميداني / Field Training)
    // -------------------------------------------------------------------------

    private static (List<Course> Catalog, List<Section> Timetable) BuildFieldTrainingDataset()
    {
        var catalog = new List<Course>
        {
            new() { Code = "7704041122", Name = "التدريب الميداني", Credits = 3, Difficulty = 2, Category = "required" },
            new() { Code = "7704041123", Name = "HCI", Credits = 3, Difficulty = 2, Category = "required" },
            new() { Code = "7704041124", Name = "Parallel Computing", Credits = 3, Difficulty = 4, Category = "required" },
            new() { Code = "7705051204", Name = "Computer Graphics", Credits = 3, Difficulty = 2, Category = "elective" },
            new() { Code = "7705051205", Name = "Mobile Apps", Credits = 3, Difficulty = 2, Category = "elective" },
            new() { Code = "7702021205", Name = "Psychology", Credits = 3, Difficulty = 1, Category = "university" }
        };

        var timetable = new List<Section>
        {
            new() { Id = Guid.NewGuid(), TermCode = "2026-2", CourseCode = "7704041122", MatchedCatalogCode = "7704041122", CourseName = "التدريب الميداني", SectionNumber = "1", IsTimeless = true, Seats = null },
            new() { Id = Guid.NewGuid(), TermCode = "2026-2", CourseCode = "7704041123", MatchedCatalogCode = "7704041123", CourseName = "HCI", SectionNumber = "1", Days = "Sun|Tue", StartTime = "09:30", EndTime = "11:00", Seats = 12 },
            new() { Id = Guid.NewGuid(), TermCode = "2026-2", CourseCode = "7704041124", MatchedCatalogCode = "7704041124", CourseName = "Parallel Computing", SectionNumber = "1", Days = "Mon|Wed", StartTime = "11:00", EndTime = "12:30", Seats = 5 },
            new() { Id = Guid.NewGuid(), TermCode = "2026-2", CourseCode = "7705051204", MatchedCatalogCode = "7705051204", CourseName = "Computer Graphics", SectionNumber = "1", Days = "Mon|Wed", StartTime = "09:30", EndTime = "11:00", Seats = 14 },
            new() { Id = Guid.NewGuid(), TermCode = "2026-2", CourseCode = "7705051205", MatchedCatalogCode = "7705051205", CourseName = "Mobile Apps", SectionNumber = "1", Days = "Sun|Tue", StartTime = "11:00", EndTime = "12:30", Seats = null },
            new() { Id = Guid.NewGuid(), TermCode = "2026-2", CourseCode = "7702021205", MatchedCatalogCode = "7702021205", CourseName = "Psychology", SectionNumber = "1", Days = "Sun|Tue", StartTime = "13:00", EndTime = "14:30", Seats = 40 }
        };

        return (catalog, timetable);
    }

    [Fact]
    public void FieldTraining_CombinedWithAnyOtherCourse_TriggersExclusiveRuleViolation()
    {
        var (cat, tt) = BuildFieldTrainingDataset();
        var plan = new StudentPlan { CalculatedGpa = 2.83m, CalculatedCompletedHours = 110, TotalPlanHours = 132, IsConfirmed = true, Status = "confirmed" };

        // Combined with 4 other courses (15 credits total) -> MUST trigger FIELD_TRAINING_EXCLUSIVE
        var combined = tt.Where(s => s.CourseCode != "7702021205").ToList();
        var invalidRes = _rules.ValidateSchedule(plan, combined, cat, tt);

        Assert.False(invalidRes.IsValid);
        var violation = Assert.Single(invalidRes.Violations, v => v.RuleCode == "FIELD_TRAINING_EXCLUSIVE");
        Assert.Contains("7704041122", violation.Message);
        Assert.Contains("التدريب الميداني", violation.MessageAr);

        // Solo Field Training (only 7704041122, 0 other courses) -> VALID!
        var solo = tt.Where(s => s.CourseCode == "7704041122").ToList();
        var validSolo = _rules.ValidateSchedule(plan, solo, cat, tt);
        Assert.True(validSolo.IsValid);
        Assert.Equal(3, validSolo.TotalCredits);
    }

    [Fact]
    public void FieldTraining_ScheduleGenerator_NeverCombinesIt_RefusesCombo_AllowsSolo()
    {
        var (cat, tt) = BuildFieldTrainingDataset();
        var plan = new StudentPlan { CalculatedGpa = 2.83m, CalculatedCompletedHours = 110, TotalPlanHours = 132, IsConfirmed = true, Status = "confirmed" };

        // 1. Regular 15-credit schedule NEVER includes Field Training (7704041122)
        var regular = _generator.Generate(plan, "2026-2", cat, tt, new GenerateScheduleRequest(TargetCredits: 15));
        Assert.False(regular.Refused);
        Assert.NotEmpty(regular.Schedules);
        Assert.All(regular.Schedules, opt =>
            Assert.DoesNotContain(opt.Sections, s => s.CourseCode == "7704041122"));

        // 2. Explicit request combining Field Training + another course -> REFUSED with Arabic & English message
        var comboReq = new GenerateScheduleRequest(
            Prompt: "بدي أسجل التدريب الميداني مع مواد ثانية 15 ساعة",
            Language: "ar",
            TargetCredits: 15,
            Conditions: new[] { new ScheduleConstraintDto("include_course", "7704041122", "Field Training", "التدريب الميداني") });
        var comboRes = _generator.Generate(plan, "2026-2", cat, tt, comboReq);
        Assert.True(comboRes.Refused);
        Assert.Equal("FIELD_TRAINING_EXCLUSIVE", comboRes.RefusalCode);
        Assert.Contains("7704041122", comboRes.RefusalReason!);
        Assert.Contains("التدريب الميداني", comboRes.RefusalReasonAr!);
        Assert.Empty(comboRes.Schedules);

        // 3. Explicit solo request for Field Training -> returns ONLY 1-course solo schedule
        var soloReq = new GenerateScheduleRequest(
            Prompt: "بدي أسجل التدريب الميداني لحاله",
            Language: "ar");
        var soloRes = _generator.Generate(plan, "2026-2", cat, tt, soloReq);
        Assert.False(soloRes.Refused);
        var soloSched = Assert.Single(soloRes.Schedules);
        var onlySec = Assert.Single(soloSched.Sections);
        Assert.Equal("7704041122", onlySec.CourseCode);
    }
}
