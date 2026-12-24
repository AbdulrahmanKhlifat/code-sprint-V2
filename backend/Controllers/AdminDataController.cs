using backend.Data;
using backend.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController]
[Route("api/admin")]
public class AdminDataController : ControllerBase
{
    private readonly CsvLoaderService _csvLoader;
    private readonly IWebHostEnvironment _env;

    public AdminDataController(CsvLoaderService csvLoader, IWebHostEnvironment env)
    {
        _csvLoader = csvLoader;
        _env = env;
    }

    [HttpPost("upload/catalog")]
    [Authorize(Roles = "admin")]
    [EnableRateLimiting("upload")]
    [RequestSizeLimit(10_000_000)]
    public async Task<IActionResult> UploadCatalog(IFormFile? file, [FromForm] string? termCode = null)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ErrorResponse(new ErrorPayload(
                "MISSING_FILE",
                "Please upload a non-empty CSV file.",
                "يرجى رفع ملف CSV غير فارغ.")));
        }

        if (!file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ErrorResponse(new ErrorPayload(
                "INVALID_FILE_TYPE",
                "Only .csv files are accepted for course catalog upload.",
                "يُقبل فقط رفع ملفات بامتداد .csv لدليل المواد.")));
        }

        await using var stream = file.OpenReadStream();
        var (response, error) = await _csvLoader.LoadCatalogAsync(stream, file.FileName, termCode);

        return error is not null ? BadRequest(error) : Ok(response);
    }

    [HttpPost("upload/timetable")]
    [Authorize(Roles = "admin")]
    [EnableRateLimiting("upload")]
    [RequestSizeLimit(10_000_000)]
    public async Task<IActionResult> UploadTimetable(IFormFile? file, [FromForm] string? termCode = null)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ErrorResponse(new ErrorPayload(
                "MISSING_FILE",
                "Please upload a non-empty CSV file.",
                "يرجى رفع ملف CSV غير فارغ.")));
        }

        if (!file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ErrorResponse(new ErrorPayload(
                "INVALID_FILE_TYPE",
                "Only .csv files are accepted for timetable upload.",
                "يُقبل فقط رفع ملفات بامتداد .csv للجدول الدراسي.")));
        }

        await using var stream = file.OpenReadStream();
        var (response, error) = await _csvLoader.LoadTimetableAsync(stream, file.FileName, termCode);

        return error is not null ? BadRequest(error) : Ok(response);
    }

    [HttpGet("datasets/active")]
    [Authorize]
    public async Task<IActionResult> GetActiveDatasets()
    {
        var active = await _csvLoader.GetActiveDatasetsAsync(_env.ContentRootPath);
        return Ok(active);
    }

    [HttpGet("courses")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> GetActiveCourses()
    {
        var courses = await _csvLoader.GetActiveCoursesAsync();
        return Ok(courses);
    }

    [HttpGet("sections")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> GetActiveSections()
    {
        var sections = await _csvLoader.GetActiveSectionsAsync();
        return Ok(sections);
    }
}
