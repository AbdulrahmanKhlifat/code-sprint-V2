using backend.Business;
using backend.Data.Entities;
using Xunit;

namespace backend.Tests;

public class RulesEngineTests
{
    private readonly RulesEngineService _engine = new();

    private static (List<Course> Catalog, List<Section> Timetable) BuildStandardFixtures()
    {
        var catalog = new List<Course>
        {
            new() { Code = "CS101", Name = "Intro to Programming", Credits = 3, Difficulty = 2 },
            new() { Code = "CS102", Name = "Programming Lab", Credits = 1, Difficulty = 1, Corequisites = "CS101" },
            new() { Code = "CS201", Name = "Data Structures", Credits = 3, Prerequisites = "CS101", Difficulty = 4 },
            new() { Code = "CS202", Name = "Databases", Credits = 3, Prerequisites = "CS201", Difficulty = 4 },
            new() { Code = "CS203", Name = "Operating Systems", Credits = 3, Prerequisites = "CS201", Difficulty = 5 },
            new() { Code = "CS204", Name = "Web Development", Credits = 3, Prerequisites = "CS101", Difficulty = 2 },
            new() { Code = "CS205", Name = "Networks", Credits = 3, Prerequisites = "CS101", Difficulty = 3 },
            new() { Code = "CS206", Name = "HCI", Credits = 3, Difficulty = 2 },
            new() { Code = "CS207", Name = "Ethics", Credits = 3, Difficulty = 1 },
            new() { Code = "CS208", Name = "Software Eng", Credits = 3, Difficulty = 3 },
            new() { Code = "CS209", Name = "Cloud Computing", Credits = 3, Difficulty = 3 },
            new() { Code = "CS499", Name = "Graduation Project (2)", Credits = 3, Difficulty = 2 },
            new() { Code = "CS490", Name = "Field Training", Credits = 3, Difficulty = 2 },
            new() { Code = "CS399", Name = "Unoffered Course", Credits = 3, Difficulty = 2 }
        };

        var timetable = new List<Section>
        {
            new() { Id = Guid.NewGuid(), CourseCode = "CS101", MatchedCatalogCode = "CS101", SectionNumber = "1", Days = "Sun|Tue", StartTime = "08:00", EndTime = "09:30", Seats = 15 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS102", MatchedCatalogCode = "CS102", SectionNumber = "1", Days = "Thu", StartTime = "10:00", EndTime = "12:00", Seats = 15 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS201", MatchedCatalogCode = "CS201", SectionNumber = "1", Days = "Sun|Tue", StartTime = "09:00", EndTime = "10:00", Seats = 10 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS201", MatchedCatalogCode = "CS201", SectionNumber = "2", Days = "Mon|Wed", StartTime = "11:00", EndTime = "12:30", Seats = 10 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS202", MatchedCatalogCode = "CS202", SectionNumber = "1", Days = "Sun|Tue", StartTime = "10:00", EndTime = "11:30", Seats = 8 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS203", MatchedCatalogCode = "CS203", SectionNumber = "1", Days = "Mon|Wed", StartTime = "13:00", EndTime = "14:30", Seats = 5 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS204", MatchedCatalogCode = "CS204", SectionNumber = "1", Days = "Sun|Tue", StartTime = "09:59", EndTime = "11:00", Seats = 20 }, // 1-min overlap with CS201 sec 1!
            new() { Id = Guid.NewGuid(), CourseCode = "CS204", MatchedCatalogCode = "CS204", SectionNumber = "2", Days = "Mon|Wed", StartTime = "09:00", EndTime = "10:30", Seats = null }, // empty seats = allowed
            new() { Id = Guid.NewGuid(), CourseCode = "CS205", MatchedCatalogCode = "CS205", SectionNumber = "1", Days = "Sun|Tue", StartTime = "13:00", EndTime = "14:30", Seats = 0 }, // full = R5 blocked
            new() { Id = Guid.NewGuid(), CourseCode = "CS205", MatchedCatalogCode = "CS205", SectionNumber = "2", Days = "Sun|Tue", StartTime = "14:30", EndTime = "16:00", Seats = 12 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS206", MatchedCatalogCode = "CS206", SectionNumber = "1", Days = "Mon|Wed", StartTime = "14:30", EndTime = "16:00", Seats = 10 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS207", MatchedCatalogCode = "CS207", SectionNumber = "1", Days = "Thu", StartTime = "08:00", EndTime = "11:00", Seats = 30 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS208", MatchedCatalogCode = "CS208", SectionNumber = "1", Days = "Thu", StartTime = "12:00", EndTime = "15:00", Seats = 10 },
            new() { Id = Guid.NewGuid(), CourseCode = "CS209", MatchedCatalogCode = "CS209", SectionNumber = "1", Days = "Sun|Tue", StartTime = "16:00", EndTime = "17:30", Seats = 10 },
            // Timeless sections + alias code for Graduation Project (2)
            new() { Id = Guid.NewGuid(), CourseCode = "CS999ALIAS", MatchedCatalogCode = "CS499", CourseName = "Graduation Project (2)", SectionNumber = "1", Days = null, StartTime = null, EndTime = null, IsTimeless = true, Seats = null },
            new() { Id = Guid.NewGuid(), CourseCode = "CS490", MatchedCatalogCode = "CS490", CourseName = "Field Training", SectionNumber = "1", Days = null, StartTime = null, EndTime = null, IsTimeless = true, Seats = null }
        };

        return (catalog, timetable);
    }

    private static StudentPlan MakePlan(decimal gpa, params (string Code, string Grade, string Status)[] courses) =>
        new()
        {
            CalculatedGpa = gpa,
            IsOnProbation = gpa < 2.0m,
            IsConfirmed = true,
            Status = "confirmed",
            Courses = courses.Select(c => new StudentPlanCourse
            {
                RawCode = c.Code,
                MatchedCatalogCode = c.Code,
                Grade = c.Grade,
                Status = c.Status
            }).ToList()
        };

    private static Section FindSec(List<Section> tt, string code, string secNum = "1") =>
        tt.First(s => (s.MatchedCatalogCode == code || s.CourseCode == code) && s.SectionNumber == secNum);

    [Fact]
    public void ValidSchedule_PassesAllNineRules()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.87m, ("CS101", "B+", "passed"), ("CS201", "D", "passed"));

        // 15 credits, 2 hard (CS202 diff 4, CS203 diff 5), back-to-back 09:00-10:00 vs 10:00-11:30 not overlapping, 1 timeless
        var candidate = new List<Section>
        {
            FindSec(tt, "CS202", "1"), // Sun|Tue 10:00-11:30 (diff 4)
            FindSec(tt, "CS203", "1"), // Mon|Wed 13:00-14:30 (diff 5)
            FindSec(tt, "CS204", "2"), // Mon|Wed 09:00-10:30 (seats null = allowed)
            FindSec(tt, "CS206", "1"), // Mon|Wed 14:30-16:00
            FindSec(tt, "CS490", "1")  // Timeless
        };

        var result = _engine.ValidateSchedule(plan, candidate, cat, tt);

        Assert.True(result.IsValid);
        Assert.Equal(15, result.TotalCredits);
        Assert.Empty(result.Violations);
    }

    [Theory]
    [InlineData("F", "failed")]
    [InlineData("W", "withdrawn")]
    [InlineData("I", "incomplete")]
    public void R1_PrerequisiteWithF_W_I_IsRejected(string grade, string status)
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.50m, ("CS101", grade, status));

        var candidate = new List<Section>
        {
            FindSec(tt, "CS201", "1"),
            FindSec(tt, "CS206", "1"),
            FindSec(tt, "CS207", "1"),
            FindSec(tt, "CS208", "1")
        };

        var result = _engine.ValidateSchedule(plan, candidate, cat, tt);

        Assert.False(result.IsValid);
        Assert.Contains(result.Violations, v => v.RuleCode == "R1" && v.ArticleNumber == 6);
    }

    [Fact]
    public void R1_PrerequisiteWithGradeD_Passes_AndInProgressAddsConditionalNote()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.83m, ("CS101", "D", "passed"), ("CS201", "تدرس", "in_progress"));

        var candidate = new List<Section>
        {
            FindSec(tt, "CS202", "1"), // prereq CS201 is تدرس -> conditional!
            FindSec(tt, "CS204", "2"), // prereq CS101 passed with D
            FindSec(tt, "CS206", "1"),
            FindSec(tt, "CS207", "1")
        };

        var result = _engine.ValidateSchedule(plan, candidate, cat, tt);

        Assert.True(result.IsValid);
        Assert.NotNull(result.ConditionalNotes);
        Assert.Single(result.ConditionalNotes);
        Assert.Contains("CS201", result.ConditionalNotes[0]);
    }

    [Fact]
    public void R2_MissingCorequisite_Fails_AndCoreqInSameSchedule_Passes()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.80m);

        var missingCoreq = new List<Section>
        {
            FindSec(tt, "CS102", "1"), // coreq CS101 missing
            FindSec(tt, "CS206", "1"),
            FindSec(tt, "CS207", "1"),
            FindSec(tt, "CS208", "1"),
            FindSec(tt, "CS209", "1")
        };

        var failResult = _engine.ValidateSchedule(plan, missingCoreq, cat, tt);
        Assert.Contains(failResult.Violations, v => v.RuleCode == "R2" && v.ArticleNumber == 7);

        var withCoreq = new List<Section>(missingCoreq) { FindSec(tt, "CS101", "1") };
        var passResult = _engine.ValidateSchedule(plan, withCoreq, cat, tt);
        Assert.DoesNotContain(passResult.Violations, v => v.RuleCode == "R2");
    }

    [Fact]
    public void R3_OneMinuteOverlap_Fails_BackToBack_Passes_Timeless_NeverClashes()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(3.10m, ("CS101", "A", "passed"), ("CS201", "B", "passed"));

        // CS201 sec 1 (Sun|Tue 09:00-10:00) vs CS204 sec 1 (Sun|Tue 09:59-11:00) -> 1-minute overlap!
        var oneMinClash = new List<Section>
        {
            FindSec(tt, "CS201", "1"),
            FindSec(tt, "CS204", "1"),
            FindSec(tt, "CS206", "1"),
            FindSec(tt, "CS207", "1")
        };
        var clashResult = _engine.ValidateSchedule(plan, oneMinClash, cat, tt);
        Assert.Contains(clashResult.Violations, v => v.RuleCode == "R3" && v.ArticleNumber == 9);

        // CS201 sec 1 (Sun|Tue 09:00-10:00) vs CS202 sec 1 (Sun|Tue 10:00-11:30) + two timeless sections -> NO overlap!
        var backToBackAndTimeless = new List<Section>
        {
            FindSec(tt, "CS202", "1"),
            FindSec(tt, "CS206", "1"),
            FindSec(tt, "CS499", "1"), // timeless alias
            FindSec(tt, "CS490", "1")  // timeless
        };
        var okResult = _engine.ValidateSchedule(plan, backToBackAndTimeless, cat, tt);
        Assert.DoesNotContain(okResult.Violations, v => v.RuleCode == "R3");
        Assert.True(okResult.IsValid);
    }

    [Fact]
    public void R4_CreditLimits_Probation_Overload_And_HardMax21()
    {
        var (cat, tt) = BuildStandardFixtures();
        var passedAll = new[] { ("CS101", "B", "passed"), ("CS201", "B", "passed") };

        // 9 credits (< 12) fails Article 3
        var lowPlan = MakePlan(2.80m, passedAll);
        var nineCredits = new List<Section> { FindSec(tt, "CS206"), FindSec(tt, "CS207"), FindSec(tt, "CS208") };
        var lowRes = _engine.ValidateSchedule(lowPlan, nineCredits, cat, tt);
        Assert.Contains(lowRes.Violations, v => v.RuleCode == "R4" && v.ArticleNumber == 3);

        // Probation (GPA 1.85) with 15 credits fails Article 5 EVEN WITH advisorApproval=true
        var probationPlan = MakePlan(1.85m, passedAll);
        var fifteenCredits = new List<Section> { FindSec(tt, "CS204", "2"), FindSec(tt, "CS206"), FindSec(tt, "CS207"), FindSec(tt, "CS208"), FindSec(tt, "CS209") };
        var probRes = _engine.ValidateSchedule(probationPlan, fifteenCredits, cat, tt, advisorApproval: true);
        Assert.Contains(probRes.Violations, v => v.RuleCode == "R4" && v.ArticleNumber == 5);

        // 21 credits with GPA 3.20: fails without advisor approval, passes WITH advisor approval
        var highGpaPlan = MakePlan(3.20m, passedAll);
        var twentyOneCredits = new List<Section>
        {
            FindSec(tt, "CS204", "2"), FindSec(tt, "CS205", "2"), FindSec(tt, "CS206"),
            FindSec(tt, "CS207"), FindSec(tt, "CS208"), FindSec(tt, "CS209"), FindSec(tt, "CS490")
        };
        var noApprovalRes = _engine.ValidateSchedule(highGpaPlan, twentyOneCredits, cat, tt, advisorApproval: false);
        Assert.Contains(noApprovalRes.Violations, v => v.RuleCode == "R4" && v.ArticleNumber == 4);

        var withApprovalRes = _engine.ValidateSchedule(highGpaPlan, twentyOneCredits, cat, tt, advisorApproval: true);
        Assert.True(withApprovalRes.IsValid);
        Assert.Equal(21, withApprovalRes.TotalCredits);

        // 21 credits with GPA 2.95 and advisor approval STILL fails
        var under3Plan = MakePlan(2.95m, passedAll);
        var under3Res = _engine.ValidateSchedule(under3Plan, twentyOneCredits, cat, tt, advisorApproval: true);
        Assert.Contains(under3Res.Violations, v => v.RuleCode == "R4" && v.ArticleNumber == 4);

        // 24 credits ALWAYS fails even with GPA 4.0 and advisor approval
        var twentyFourCredits = new List<Section>(twentyOneCredits) { FindSec(tt, "CS499") };
        var over21Res = _engine.ValidateSchedule(MakePlan(4.00m, passedAll), twentyFourCredits, cat, tt, advisorApproval: true);
        Assert.Contains(over21Res.Violations, v => v.RuleCode == "R4" && v.ArticleNumber == 4);
    }

    [Fact]
    public void R5_ZeroSeats_Blocked_NullSeats_Allowed()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.90m, ("CS101", "A", "passed"));

        var fullSecSchedule = new List<Section>
        {
            FindSec(tt, "CS205", "1"), // Seats = 0 -> blocked!
            FindSec(tt, "CS204", "2"), // Seats = null -> allowed!
            FindSec(tt, "CS206"),
            FindSec(tt, "CS207")
        };

        var result = _engine.ValidateSchedule(plan, fullSecSchedule, cat, tt);
        Assert.Contains(result.Violations, v => v.RuleCode == "R5" && v.ArticleNumber == 10);
        Assert.Single(result.Violations, v => v.RuleCode == "R5");
    }

    [Fact]
    public void R6_UnofferedCourse_Blocked_CrossCodeAlias_Allowed()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.90m);

        var fakeUnofferedSection = new Section { Id = Guid.NewGuid(), CourseCode = "CS399", SectionNumber = "1", IsTimeless = true };
        var schedule = new List<Section>
        {
            fakeUnofferedSection,
            FindSec(tt, "CS499"), // Cross-code alias CS999ALIAS -> CS499
            FindSec(tt, "CS206"),
            FindSec(tt, "CS207")
        };

        var result = _engine.ValidateSchedule(plan, schedule, cat, tt);
        Assert.Single(result.Violations, v => v.RuleCode == "R6" && v.ArticleNumber == 8);
    }

    [Fact]
    public void R7_RepeatAllowedOnlyIfBelowC()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.60m,
            ("CS206", "C", "passed"),   // Cannot repeat (>= C)
            ("CS207", "C-", "passed"),  // Can repeat (< C)
            ("CS208", "D", "passed"));  // Can repeat (< C)

        var schedule = new List<Section>
        {
            FindSec(tt, "CS206"), // R7 violation!
            FindSec(tt, "CS207"), // OK
            FindSec(tt, "CS208"), // OK
            FindSec(tt, "CS209")  // OK
        };

        var result = _engine.ValidateSchedule(plan, schedule, cat, tt);
        Assert.Single(result.Violations, v => v.RuleCode == "R7" && v.ArticleNumber == 12);
    }

    [Fact]
    public void R8_DuplicateSectionOfSameCourse_Fails()
    {
        var (cat, tt) = BuildStandardFixtures();
        var plan = MakePlan(2.80m, ("CS101", "B", "passed"));

        var schedule = new List<Section>
        {
            FindSec(tt, "CS201", "1"),
            FindSec(tt, "CS201", "2"), // Duplicate course!
            FindSec(tt, "CS206"),
            FindSec(tt, "CS207")
        };

        var result = _engine.ValidateSchedule(plan, schedule, cat, tt);
        Assert.Contains(result.Violations, v => v.RuleCode == "R8" && v.ArticleNumber == 10);
    }

    [Fact]
    public void R9_HardCoursesCap_Max2Normal_Max1OnProbation()
    {
        var (cat, tt) = BuildStandardFixtures();

        // Normal student with 3 hard courses (CS201 diff 4, CS202 diff 4, CS203 diff 5) -> fails R9
        var normalPlan = MakePlan(2.80m, ("CS101", "B", "passed"), ("CS201", "D", "passed"));
        var threeHard = new List<Section>
        {
            FindSec(tt, "CS201", "1"), // repeating D is allowed, diff 4
            FindSec(tt, "CS202", "1"), // diff 4
            FindSec(tt, "CS203", "1"), // diff 5
            FindSec(tt, "CS206", "1")  // diff 2
        };
        var normalRes = _engine.ValidateSchedule(normalPlan, threeHard, cat, tt);
        Assert.Contains(normalRes.Violations, v => v.RuleCode == "R9" && v.ArticleNumber == 11);

        // Probation student (GPA 1.90) with 2 hard courses (12 credits total) -> fails R9!
        var probationPlan = MakePlan(1.90m, ("CS101", "D", "passed"), ("CS201", "D", "passed"));
        var twoHard = new List<Section>
        {
            FindSec(tt, "CS202", "1"), // diff 4
            FindSec(tt, "CS203", "1"), // diff 5
            FindSec(tt, "CS206", "1"),
            FindSec(tt, "CS207", "1")
        };
        var probRes = _engine.ValidateSchedule(probationPlan, twoHard, cat, tt);
        Assert.Contains(probRes.Violations, v => v.RuleCode == "R9" && v.ArticleNumber == 11);
    }

    [Fact]
    public void MultiViolationSchedule_ReportsEveryBrokenRuleWithVerbatimQuotes()
    {
        var (cat, tt) = BuildStandardFixtures();
        // Probation student who passed CS206 with B, failed CS101 with F
        var plan = MakePlan(1.80m, ("CS101", "F", "failed"), ("CS206", "B", "passed"));

        var brokenSchedule = new List<Section>
        {
            FindSec(tt, "CS201", "1"), // R1 (prereq CS101 F), R3 clash w/ CS204 sec 1, R8 duplicate, R9 hard #1
            FindSec(tt, "CS201", "2"), // R8 duplicate
            FindSec(tt, "CS204", "1"), // R1 (prereq CS101 F), R3 1-min overlap w/ CS201 sec 1
            FindSec(tt, "CS205", "1"), // R1 (prereq CS101 F), R5 seats=0
            FindSec(tt, "CS206", "1"), // R7 repeat B >= C
            FindSec(tt, "CS202", "1")  // R1 (missing CS201), R9 hard #2 on probation; total 18 > 12 -> R4 Art 5!
        };

        var result = _engine.ValidateSchedule(plan, brokenSchedule, cat, tt);
        var codes = result.Violations.Select(v => v.RuleCode).Distinct().ToHashSet();

        Assert.False(result.IsValid);
        Assert.Contains("R1", codes);
        Assert.Contains("R3", codes);
        Assert.Contains("R4", codes);
        Assert.Contains("R5", codes);
        Assert.Contains("R7", codes);
        Assert.Contains("R8", codes);
        Assert.Contains("R9", codes);

        // Verify verbatim guide quotes loaded from data/guide/registration-guide.md
        var guidePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "data", "guide", "registration-guide.md"));
        if (File.Exists(guidePath))
        {
            var rawGuide = File.ReadAllText(guidePath).Replace("\r\n", "\n");
            Assert.All(result.Violations, v =>
            {
                Assert.False(string.IsNullOrWhiteSpace(v.VerbatimQuote));
                Assert.Contains(v.VerbatimQuote!, rawGuide);
            });
        }
    }
}
