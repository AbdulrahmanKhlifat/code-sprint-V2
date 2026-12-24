using System.Text;
using System.Threading.RateLimiting;
using backend.Business;
using backend.Data;
using backend.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

DotNetEnv.Env.Load();
if (File.Exists("backend.env"))
    DotNetEnv.Env.Load("backend.env");

var builder = WebApplication.CreateBuilder(args);

var connectionString = Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? builder.Configuration["DATABASE_URL"]
    ?? throw new InvalidOperationException("DATABASE_URL is missing!");

var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET")
    ?? builder.Configuration["JWT_SECRET"]
    ?? throw new InvalidOperationException("JWT_SECRET is missing!");

if (jwtSecret.Length < 32)
{
    throw new InvalidOperationException("JWT_SECRET must be at least 32 characters long.");
}

var npgsqlBuilder = new NpgsqlConnectionStringBuilder(connectionString);
if (npgsqlBuilder.Timeout == 15) npgsqlBuilder.Timeout = 30;
if (npgsqlBuilder.CommandTimeout == 30) npgsqlBuilder.CommandTimeout = 30;
if (npgsqlBuilder.KeepAlive == 0) npgsqlBuilder.KeepAlive = 30;
if (npgsqlBuilder.MaxPoolSize == 100) npgsqlBuilder.MaxPoolSize = 15;
npgsqlBuilder.ConnectionIdleLifetime = 60;
npgsqlBuilder.NoResetOnClose = true;

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(npgsqlBuilder.ConnectionString, npgsql =>
    {
        npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(3), errorCodesToAdd: null);
        npgsql.CommandTimeout(30);
    }));

builder.Services.AddSingleton<InputGuardService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<StudentResourceService>();
builder.Services.AddScoped<CsvLoaderService>();
builder.Services.AddScoped(sp => new RulesEngineService(
    sp.GetRequiredService<AppDbContext>(),
    sp.GetRequiredService<IWebHostEnvironment>()));
builder.Services.AddScoped(sp => new EligibilityService(
    sp.GetRequiredService<AppDbContext>(),
    sp.GetRequiredService<RulesEngineService>(),
    sp.GetService<IHuStudentAuthService>()));
builder.Services.AddScoped(sp => new ScheduleGeneratorService(
    sp.GetRequiredService<AppDbContext>(),
    sp.GetRequiredService<EligibilityService>(),
    sp.GetRequiredService<RulesEngineService>(),
    sp.GetRequiredService<InputGuardService>(),
    sp.GetRequiredService<IAiAdvisorService>(),
    sp.GetService<IHuStudentAuthService>()));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "smart-registration-advisor",
            ValidateAudience = true,
            ValidAudience = "smart-registration-advisor-clients",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });

builder.Services.AddAuthorization();

// Hardened CORS configured explicitly for the frontend origin(s)
var configuredFrontendUrls = (Environment.GetEnvironmentVariable("FRONTEND_URL") ?? builder.Configuration["FRONTEND_URL"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

var allowedOrigins = configuredFrontendUrls
    .Concat(new[]
    {
        "http://localhost:5173", "http://127.0.0.1:5173",
        "http://localhost:5500", "http://127.0.0.1:5500",
        "http://localhost:8080", "http://127.0.0.1:8080",
        "http://localhost:3000", "http://127.0.0.1:3000"
    })
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS")
            .WithHeaders("Authorization", "Content-Type", "Accept", "Accept-Language", "X-Hu-Session");
    });
});

// Rate limiting on auth, upload, and schedule generation endpoints
var authPermitLimit = builder.Configuration.GetValue("RateLimiting:AuthPerMinute", 20);
var uploadPermitLimit = builder.Configuration.GetValue("RateLimiting:UploadPerMinute", 20);
var generatePermitLimit = builder.Configuration.GetValue("RateLimiting:GeneratePerMinute", 30);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsJsonAsync(new ErrorResponse(new ErrorPayload(
            "RATE_LIMIT_EXCEEDED",
            "Too many requests. Please wait a moment before trying again.",
            "تم تجاوز الحد المسموح من الطلبات. يرجى الانتظار قليلاً ثم المحاولة مجدداً.")), cancellationToken);
    };

    options.AddPolicy("auth", httpContext =>
    {
        var limit = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:AuthPerMinute", authPermitLimit);
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    options.AddPolicy("upload", httpContext =>
    {
        var limit = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:UploadPerMinute", uploadPermitLimit);
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.Identity?.Name ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    options.AddPolicy("generate", httpContext =>
    {
        var limit = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:GeneratePerMinute", generatePermitLimit);
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.Identity?.Name ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
});

builder.Services.AddPerson2Services();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Apply EF Core migrations on startup when running against relational PostgreSQL/Supabase
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsRelational())
    {
        await db.Database.MigrateAsync();
    }
}

// Clean global exception handler (never leaks stack traces, SQL errors, or secrets in any environment)
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new ErrorResponse(new ErrorPayload(
            "INTERNAL_SERVER_ERROR",
            "An unexpected server error occurred.",
            "حدث خطأ غير متوقع في الخادم.")));
    });
});

// Lightweight security headers + query-string SQLi/XSS guard middleware
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";

    if (context.Request.QueryString.HasValue)
    {
        var guard = context.RequestServices.GetRequiredService<InputGuardService>();
        var decodedQuery = Uri.UnescapeDataString(context.Request.QueryString.Value ?? string.Empty);
        var check = guard.InspectUserPrompt(decodedQuery);
        if (check.IsBlocked && check.ThreatCategory == "MALICIOUS_PAYLOAD_BLOCKED")
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new ErrorResponse(new ErrorPayload(
                "MALICIOUS_PAYLOAD_BLOCKED",
                check.ReasonEn ?? "Unsafe request query blocked.",
                check.ReasonAr ?? "تم رفض الطلب لاحتوائه على محتوى غير آمن.")));
            return;
        }
    }

    await next();
});

app.UseCors();
app.UseRateLimiter();
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.MapGet("/api/health", async (StudentResourceService resourceService) =>
{
    var (connected, activeTerm) = await resourceService.GetHealthInfoAsync();
    var guidePath = Path.Combine(app.Environment.ContentRootPath, "..", "data", "guide", "registration-guide.md");
    var guideLoaded = File.Exists(guidePath);

    return connected
        ? Results.Ok(new
        {
            status = "ok",
            database = "connected",
            activeTerm = activeTerm ?? "none",
            guideLoaded
        })
        : Results.Problem("Failed to connect to Supabase PostgreSQL.");
});

app.Run();

public partial class Program { }
