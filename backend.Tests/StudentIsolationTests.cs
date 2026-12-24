using backend.Business;
using backend.Data;
using backend.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace backend.Tests;

public class StudentIsolationTests
{
    private static AppDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task S3_StudentCannotAccessOrDeleteAnotherStudentsPlanOrSchedule()
    {
        await using var db = CreateInMemoryDb();

        var studentA = new Student { Email = "a@uni.edu", PasswordHash = "x", DisplayName = "Student A", Role = "student" };
        var studentB = new Student { Email = "b@uni.edu", PasswordHash = "x", DisplayName = "Student B", Role = "student" };
        var advisor = new Student { Email = "adv@uni.edu", PasswordHash = "x", DisplayName = "Union Advisor", Role = "advisor" };

        var planB = new StudentPlan { StudentId = studentB.Id, FileName = "b-plan.pdf", Status = "confirmed", IsConfirmed = true };
        var scheduleB = new Schedule { StudentId = studentB.Id, StudentPlanId = planB.Id, TermCode = "2026-2", TotalCredits = 15 };

        db.Students.AddRange(studentA, studentB, advisor);
        db.StudentPlans.Add(planB);
        db.Schedules.Add(scheduleB);
        await db.SaveChangesAsync();

        var service = new StudentResourceService(db);

        // Student A trying to view Student B's plan -> Forbidden (403)
        var planAttempt = await service.GetPlanForStudentAsync(planB.Id, studentA.Id);
        Assert.Equal(ResourceAccessStatus.Forbidden, planAttempt.Status);
        Assert.Equal("FORBIDDEN_STUDENT_RESOURCE", planAttempt.Error!.Error.Code);

        // Student A trying to delete Student B's plan -> Forbidden (403)
        var deleteAttempt = await service.DeletePlanForStudentAsync(planB.Id, studentA.Id);
        Assert.Equal(ResourceAccessStatus.Forbidden, deleteAttempt.Status);

        // Student A trying to view Student B's schedule -> Forbidden (403)
        var schedAttempt = await service.GetScheduleForUserAsync(scheduleB.Id, studentA.Id, "student");
        Assert.Equal(ResourceAccessStatus.Forbidden, schedAttempt.Status);

        // Advisor WITHOUT an explicit review request -> Forbidden (403, Article 18)
        var advisorWithoutRequest = await service.GetScheduleForUserAsync(scheduleB.Id, advisor.Id, "advisor");
        Assert.Equal(ResourceAccessStatus.Forbidden, advisorWithoutRequest.Status);

        // Owner Student B -> Allowed (200)
        var ownerPlan = await service.GetPlanForStudentAsync(planB.Id, studentB.Id);
        var ownerSched = await service.GetScheduleForUserAsync(scheduleB.Id, studentB.Id, "student");
        Assert.Equal(ResourceAccessStatus.Ok, ownerPlan.Status);
        Assert.Equal(ResourceAccessStatus.Ok, ownerSched.Status);
    }
}
