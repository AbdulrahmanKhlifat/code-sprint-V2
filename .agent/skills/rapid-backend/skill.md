---
name: rapid-backend
description: Rapidly scaffold ASP.NET Core Web API using a clean 3-Layer Architecture (Controllers, Services, Repositories) with EF Core and PostgreSQL. Use for all backend features.
---

# Rapid .NET Backend (3-Layer Architecture)

## Tech Stack
- **Framework:** ASP.NET Core Web API (.NET 8/9/10)
- **ORM & DB:** Entity Framework Core + PostgreSQL (Supabase)
- **Docs:** Swagger / OpenAPI enabled by default.

## Strict 3-Layer Structure (Single Project)
Never dump logic into `Program.cs` or mix layers in the same file. Enforce this exact folder separation:

1. **Presentation Layer (`Controllers/` & `DTOs/`):**
   - Thin controllers only: accept request, call Service, return HTTP status (`200`, `201`, `400`, `404`, `500`).
   - Zero database or business logic in Controllers.
   - Use C# `record` types for Request/Response DTOs.
2. **Business Logic Layer (`Services/`):**
   - One service per feature (e.g., `IUserService` / `UserService`).
   - Handles validation, business rules, DTO mapping, and external AI calls.
   - Calls Repositories (never accesses `AppDbContext` directly).
3. **Data Access Layer (`Data/`, `Models/`, `Repositories/`):**
   - `Models/`: EF Core entities.
   - `Data/`: `AppDbContext` and `DbSeeder`.
   - `Repositories/`: Encapsulates EF Core queries (e.g., `IUserRepository` / `UserRepository`).

## Hackathon Pragmatism (Keep It Fast)
- **Single `.csproj`:** Keep all 3 layers as folders inside `backend/` to avoid multi-project reference overhead.
- **No Heavy Extra Patterns:** Skip MediatR, CQRS, AutoMapper, and Unit of Work unless explicitly requested.
- **DI Registration:** Register all Services and Repositories cleanly in `Program.cs` (or an extension method `ServiceExtensions.cs`).
- **Permissive CORS & Seeding:** Keep CORS open for frontend dev, and immediately add 5–10 realistic records to `DbSeeder.cs` for every new entity.