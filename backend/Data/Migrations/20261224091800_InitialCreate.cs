using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Courses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TermCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Credits = table.Column<int>(type: "integer", nullable: false),
                    Prerequisites = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Corequisites = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Difficulty = table.Column<int>(type: "integer", nullable: false),
                    Category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Courses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DatasetMetadata",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DatasetType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TermCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordCount = table.Column<int>(type: "integer", nullable: false),
                    TimelessCount = table.Column<int>(type: "integer", nullable: false),
                    HasSeats = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DatasetMetadata", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TermCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CourseCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MatchedCatalogCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SectionNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CourseName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Credits = table.Column<int>(type: "integer", nullable: true),
                    Days = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    StartTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    EndTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Room = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Seats = table.Column<int>(type: "integer", nullable: true),
                    Instructor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IsTimeless = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sections", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Students",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UniversityNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Students", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StudentPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IsConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    ConfirmedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PiiRedactionApplied = table.Column<bool>(type: "boolean", nullable: false),
                    CalculatedGpa = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    PrintedGpa = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: true),
                    CalculatedCompletedHours = table.Column<int>(type: "integer", nullable: false),
                    PrintedCompletedHours = table.Column<int>(type: "integer", nullable: true),
                    TotalPlanHours = table.Column<int>(type: "integer", nullable: false),
                    IsOnProbation = table.Column<bool>(type: "boolean", nullable: false),
                    HasDiscrepancy = table.Column<bool>(type: "boolean", nullable: false),
                    QuestionsJson = table.Column<string>(type: "text", nullable: false),
                    RequirementBucketsJson = table.Column<string>(type: "text", nullable: false),
                    WarningsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentPlans_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Schedules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentPlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    TermCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    PromptText = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    UnderstoodJson = table.Column<string>(type: "text", nullable: false),
                    TotalCredits = table.Column<int>(type: "integer", nullable: false),
                    HardCourseCount = table.Column<int>(type: "integer", nullable: false),
                    AllPreferencesMet = table.Column<bool>(type: "boolean", nullable: false),
                    UnmetPreferencesJson = table.Column<string>(type: "text", nullable: false),
                    RuleChecksPassedJson = table.Column<string>(type: "text", nullable: false),
                    Explanation = table.Column<string>(type: "text", nullable: false),
                    ExplanationAr = table.Column<string>(type: "text", nullable: false),
                    CitationsJson = table.Column<string>(type: "text", nullable: false),
                    AdvisorApproval = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Schedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Schedules_StudentPlans_StudentPlanId",
                        column: x => x.StudentPlanId,
                        principalTable: "StudentPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Schedules_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StudentPlanCourses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentPlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    RawCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MatchedCatalogCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CourseName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Credits = table.Column<int>(type: "integer", nullable: false),
                    Grade = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IsRepeated = table.Column<bool>(type: "boolean", nullable: false),
                    PreviousAttemptsJson = table.Column<string>(type: "text", nullable: false),
                    Confidence = table.Column<double>(type: "double precision", nullable: false),
                    NeedsReview = table.Column<bool>(type: "boolean", nullable: false),
                    ReviewQuestion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReviewQuestionAr = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SuggestedCatalogCodesJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentPlanCourses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentPlanCourses_StudentPlans_StudentPlanId",
                        column: x => x.StudentPlanId,
                        principalTable: "StudentPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdvisorReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequiredForOverload = table.Column<bool>(type: "boolean", nullable: false),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReviewedByAdvisorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdvisorReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdvisorReviews_Schedules_ScheduleId",
                        column: x => x.ScheduleId,
                        principalTable: "Schedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ScheduleSections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    SectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CourseName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Credits = table.Column<int>(type: "integer", nullable: false),
                    Difficulty = table.Column<int>(type: "integer", nullable: false),
                    SectionNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Days = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    StartTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    EndTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Room = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    IsTimeless = table.Column<bool>(type: "boolean", nullable: false),
                    SeatsAvailable = table.Column<int>(type: "integer", nullable: true),
                    IsConditional = table.Column<bool>(type: "boolean", nullable: false),
                    ConditionalNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CodeAliasNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleSections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScheduleSections_Schedules_ScheduleId",
                        column: x => x.ScheduleId,
                        principalTable: "Schedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdvisorReviews_ScheduleId",
                table: "AdvisorReviews",
                column: "ScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_AdvisorReviews_Status",
                table: "AdvisorReviews",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_TermCode",
                table: "Courses",
                column: "TermCode");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_TermCode_Code",
                table: "Courses",
                columns: new[] { "TermCode", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_StudentId",
                table: "Schedules",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_StudentPlanId",
                table: "Schedules",
                column: "StudentPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleSections_ScheduleId",
                table: "ScheduleSections",
                column: "ScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_Sections_TermCode_CourseCode_SectionNumber",
                table: "Sections",
                columns: new[] { "TermCode", "CourseCode", "SectionNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_Sections_TermCode_MatchedCatalogCode",
                table: "Sections",
                columns: new[] { "TermCode", "MatchedCatalogCode" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentPlanCourses_StudentPlanId",
                table: "StudentPlanCourses",
                column: "StudentPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentPlans_StudentId",
                table: "StudentPlans",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_Students_Email",
                table: "Students",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Students_UniversityNumber",
                table: "Students",
                column: "UniversityNumber");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdvisorReviews");

            migrationBuilder.DropTable(
                name: "Courses");

            migrationBuilder.DropTable(
                name: "DatasetMetadata");

            migrationBuilder.DropTable(
                name: "ScheduleSections");

            migrationBuilder.DropTable(
                name: "Sections");

            migrationBuilder.DropTable(
                name: "StudentPlanCourses");

            migrationBuilder.DropTable(
                name: "Schedules");

            migrationBuilder.DropTable(
                name: "StudentPlans");

            migrationBuilder.DropTable(
                name: "Students");
        }
    }
}
