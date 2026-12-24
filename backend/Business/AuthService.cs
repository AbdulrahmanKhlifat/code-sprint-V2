using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace backend.Business;

public class AuthService
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "student", "admin", "advisor"
    };

    private readonly AppDbContext _db;
    private readonly PasswordHasher<Student> _passwordHasher = new();
    private readonly string _jwtSecret;

    public AuthService(AppDbContext db)
    {
        _db = db;
        _jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET")
            ?? throw new InvalidOperationException("JWT_SECRET environment variable is missing.");

        if (_jwtSecret.Length < 32)
        {
            throw new InvalidOperationException("JWT_SECRET must be at least 32 characters long.");
        }
    }

    public async Task<(AuthResponse? Response, ErrorResponse? Error)> RegisterAsync(RegisterRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await _db.Students.AnyAsync(s => s.Email == normalizedEmail);
        if (exists)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "EMAIL_ALREADY_EXISTS",
                "An account with this email already exists.",
                "يوجد حساب مسجل بهذا البريد الإلكتروني مسبقاً.")));
        }

        var role = string.IsNullOrWhiteSpace(request.Role)
            ? "student"
            : request.Role.Trim().ToLowerInvariant();

        if (!AllowedRoles.Contains(role))
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "INVALID_ROLE",
                "Role must be one of: student, admin, advisor.",
                "الدور يجب أن يكون أحد القيم: student أو admin أو advisor.")));
        }

        var student = new Student
        {
            Email = normalizedEmail,
            Role = role,
            DisplayName = request.DisplayName.Trim(),
            UniversityNumber = string.IsNullOrWhiteSpace(request.UniversityNumber)
                ? null
                : request.UniversityNumber.Trim(),
            CreatedAt = DateTime.UtcNow
        };
        student.PasswordHash = _passwordHasher.HashPassword(student, request.Password);

        _db.Students.Add(student);
        await _db.SaveChangesAsync();

        var token = GenerateJwt(student);
        return (new AuthResponse(token, ToProfile(student)), null);
    }

    public async Task<(AuthResponse? Response, ErrorResponse? Error)> LoginAsync(LoginRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var student = await _db.Students.FirstOrDefaultAsync(s => s.Email == normalizedEmail);

        if (student is null)
        {
            return (null, InvalidCredentialsError());
        }

        var result = _passwordHasher.VerifyHashedPassword(student, student.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return (null, InvalidCredentialsError());
        }

        var token = GenerateJwt(student);
        return (new AuthResponse(token, ToProfile(student)), null);
    }

    public async Task<UserProfileDto?> GetProfileAsync(Guid userId)
    {
        var student = await _db.Students
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == userId);

        return student is null ? null : ToProfile(student);
    }

    private string GenerateJwt(Student student)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, student.Id.ToString()),
            new(ClaimTypes.NameIdentifier, student.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, student.Email),
            new(ClaimTypes.Role, student.Role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: "smart-registration-advisor",
            audience: "smart-registration-advisor-clients",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(12),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static UserProfileDto ToProfile(Student student) =>
        new(student.Id, student.Email, student.Role, student.DisplayName);

    private static ErrorResponse InvalidCredentialsError() =>
        new(new ErrorPayload(
            "INVALID_CREDENTIALS",
            "Invalid email or password.",
            "البريد الإلكتروني أو كلمة المرور غير صحيحة."));
}
