using System.Text;
using backend.Business;
using backend.Data;
using backend.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

DotNetEnv.Env.Load();

var builder = WebApplication.CreateBuilder(args);

var connectionString = Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? throw new InvalidOperationException("DATABASE_URL is missing!");

var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET")
    ?? throw new InvalidOperationException("JWT_SECRET is missing!");

if (jwtSecret.Length < 32)
{
    throw new InvalidOperationException("JWT_SECRET must be at least 32 characters long.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<StudentResourceService>();
builder.Services.AddScoped<CsvLoaderService>();
builder.Services.AddScoped(sp => new RulesEngineService(
    sp.GetRequiredService<AppDbContext>(),
    sp.GetRequiredService<IWebHostEnvironment>()));
builder.Services.AddScoped(sp => new EligibilityService(
    sp.GetRequiredService<AppDbContext>(),
    sp.GetRequiredService<RulesEngineService>()));
builder.Services.AddScoped(sp => new ScheduleGeneratorService(
    sp.GetRequiredService<AppDbContext>(),
    sp.GetRequiredService<EligibilityService>(),
    sp.GetRequiredService<RulesEngineService>()));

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

var frontendUrl = Environment.GetEnvironmentVariable("FRONTEND_URL");
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (!string.IsNullOrWhiteSpace(frontendUrl))
        {
            policy.WithOrigins(frontendUrl, "http://localhost:5173", "http://localhost:3000")
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
        else
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        }
    });
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Apply EF Core migrations on startup (reliable on Supabase where system schemas already exist)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

// Clean error responses (no leaked stack traces or secrets)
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

app.UseCors();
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
