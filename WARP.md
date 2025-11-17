# WARP.md

This file provides guidance to WARP (warp.dev) when working with code in this repository.

## Common commands

All commands assume the repository root is the current directory unless noted.

### Build

- Build the entire solution:
  - `dotnet build`
  - or explicitly: `dotnet build LeaveApp.sln`

### Run applications

- Run the API (Kestrel, default HTTPS port from launch settings/config):
  - `dotnet run --project LeaveApp.Api/LeaveApp.Api.csproj`
  - or from `LeaveApp.Api`: `dotnet run`
- Run the Blazor web front-end:
  - `dotnet run --project LeaveApp.Web/LeaveApp.Web.csproj`
  - or from `LeaveApp.Web`: `dotnet run`
- Typical local dev flow is to run API and Web in separate terminals so the Web app can call the API at the configured base URL.

### Entity Framework Core / database

All EF Core commands should be executed with the working directory set to `LeaveApp.Api`.

- Apply pending migrations to the configured database:
  - `cd LeaveApp.Api`
  - `dotnet ef database update`
- Add a new migration:
  - `cd LeaveApp.Api`
  - `dotnet ef migrations add <MigrationName>`
- Reset the database and recreate the initial migration (PowerShell script):
  - `cd LeaveApp.Api`
  - `pwsh ./resetdb.ps1`

The API uses the `DefaultConnection` connection string from `LeaveApp.Api/appsettings.json` (by default `(localdb)\\MSSQLLocalDB;Database=LeaveApp;...`).

### Tests and linting

- There are currently no test projects in the solution; `dotnet test` will only run once test projects are added and included in `LeaveApp.sln`.
- When a test project exists, a single test can be run with a filter, for example:
  - `dotnet test --filter "FullyQualifiedName~SomeNamespace.SomeTests.SomeTestMethod"`
- There is no separate lint command defined; code analysis relies on the .NET SDK/Roslyn analyzers that run as part of `dotnet build`.

## Project structure and architecture

### Solution overview

- `LeaveApp.sln` defines two ASP.NET Core projects:
  - `LeaveApp.Api` – backend HTTP API using ASP.NET Core, EF Core (SQL Server), and cookie/Negotiate authentication.
  - `LeaveApp.Web` – Blazor (Razor Components) server-side front-end that talks to the API over HTTP.

### LeaveApp.Api (backend API)

**Hosting and middleware**

- `LeaveApp.Api/Program.cs` uses the minimal hosting model (`WebApplication.CreateBuilder`) and configures:
  - OpenAPI/Swagger (via `AddOpenApi`, `AddEndpointsApiExplorer`, `AddSwaggerGen`) enabled only in Development.
  - Authentication:
    - Cookie auth as the default scheme with a 1-hour sliding expiration, cookie name `LeaveApp.Auth`, `SameSite=None`, and `SecurePolicy=Always`.
    - Negotiate auth for Windows/AD integration.
  - Authorization via `AddAuthorization()` and the standard ASP.NET Core authorization middleware.
  - CORS policy named `Spa` that:
    - Reads allowed origins from `Cors:Origins` in configuration.
    - Defaults to allowing `https://localhost:7006` and `https://127.0.0.1:7006` if not configured.
    - Allows any header/method and credentials.
  - Standard pipeline: HTTPS redirection, authentication, authorization, CORS, and controller routing.

**Data access layer**

- `LeaveApp.Api/Data/AppDbContext.cs` defines the EF Core `AppDbContext` with `DbSet<T>`s for core domain entities:
  - Users, roles, and their link (`User`, `Role`, `UserRole`).
  - Departments and membership (`Department`, `UserDepartment`, `DepartmentCapacity`).
  - Approvers and department-approver mappings (`Approver`, `DepartmentApprover`).
  - Leave configuration and workflow (`LeaveType`, `LeaveTypeApprovalLevel`).
  - Leave requests and approvals (`LeaveRequest`, `LeaveApproval`).
  - User-specific preferences (`UserWorkPreference`, `UserPreferenceSettings`).
  - Calendar metadata (`CalendarDayType`, e.g. holidays).
- `OnModelCreating` explicitly configures primary keys and relationships for these entities, including:
  - Many-to-one links between join entities (e.g. `UserDepartment`, `DepartmentApprover`, `UserRole`) and their principals.
  - Unique index on `UserPreferenceSettings.UserID` (one settings row per user).
  - Required `Type` property on `CalendarDayType`.
  - Non-cascading delete for `LeaveApproval` → `LeaveRequest` to avoid cascade conflicts.

**Domain models and controllers**

- `LeaveApp.Api/Models/` contains POCO entity classes matching the DB schema.
- `LeaveApp.Api/Controllers/` groups HTTP API endpoints by concern, for example:
  - `LeaveController` – operations for requesting and managing leave for the authenticated user:
    - Resolves the current user from AD/claims, ensures the user exists in the DB, and loads/saves `LeaveRequest` records.
    - Enforces holiday-related rules via `UserPreferenceSettings` and `CalendarDayTypes`.
    - Triggers email notifications to approvers by combining data from departments, approvers, and users.
    - Uses `IActivityLogger` to log significant actions (e.g., request updates).
  - `AuthController` – explicit login/logout endpoints and profile retrieval:
    - Performs LDAP/Active Directory binds using configuration under the `Auth` section to validate credentials.
    - On successful login, issues a cookie-authenticated `ClaimsPrincipal` (1-hour persistent cookie) and logs the event.
    - Exposes `GET /api/auth/me` to return basic identity info (name, display name, email, photo flag).
    - `GET /api/auth/photo` optionally retrieves `thumbnailPhoto` from AD using a service account (`Auth:BindUser`/`Auth:BindPassword` and `Auth:BaseDn` if provided).
  - `UsersController` – basic CRUD/administration for users and roles:
    - Creates new `User` entities.
    - Optionally assigns a default role with `Level == 1` at user creation.
    - Lists and deletes users.
  - Additional controllers (e.g. `Admin*`, `CalendarController`, `DepartmentsController`, `RolesController`, etc.) expose admin and configuration endpoints around the same underlying entities.

**Cross-cutting services**

- Activity logging (`LeaveApp.Api/Services/ActivityLog/ActivityLogger.cs`):
  - `IActivityLogger` interface with a `FileActivityLogger` implementation.
  - Writes JSON log entries (`ActivityLogEntry`) to `Logs/activity.log` under the API content root.
  - Uses a `SemaphoreSlim` to serialize file writes and a `ReadTail` helper to efficiently read the last N entries.
- Email infrastructure (`LeaveApp.Api/Services/Email/*`):
  - `IEmailSender` with two implementations:
    - `SmtpEmailSender` – sends mail via `SmtpClient` using settings from `EmailOptions.Smtp`.
    - `FileEmailSender` – writes email messages to text files in a configurable directory (default for development), including headers (From/To/Subject/Date) and body.
  - `IEmailTemplateRenderer` (`EmailTemplateRenderer`):
    - Loads templates from an `EmailTemplates` directory under the API content root.
    - Performs simple `{{Key}}` placeholder replacement based on the supplied dictionary.
  - The `Email` options section is bound from configuration (`builder.Configuration.GetSection("Email")`), with `Mode` controlling sender selection (e.g. "File" vs "Smtp").

**Startup database behavior**

- During `Program.cs` startup, a scoped `AppDbContext` is created:
  - `Database.Migrate()` is called to apply any pending EF Core migrations automatically.
  - A block seeds `CalendarDayTypes` with Belgian public holidays for 2025 and 2026 if they are not already present.

### LeaveApp.Web (Blazor front-end)

**Hosting and composition**

- `LeaveApp.Web/Program.cs` configures a server-side Blazor (Razor Components) app:
  - `builder.Services.AddRazorComponents().AddInteractiveServerComponents();`
  - Maps static assets and the `App` root component via `app.MapRazorComponents<App>().AddInteractiveServerRenderMode();`.
  - Uses HTTPS redirection and antiforgery protection by default.

**HTTP and authentication integration with the API**

- An `HttpClient` named `"LeaveAppApi"` is registered with its `BaseAddress` taken from the `ApiBaseUrl` configuration key (defaults to `https://localhost:7293`).
- Two message handlers are added to this client:
  - `ForwardAuthCookieHandler` – forwards the browser auth cookie to the API so that the API sees the same authenticated user as the Web app.
  - `HttpUnauthorizedHandler` – centralizes handling of 401 responses from the API (for example, to redirect to login or show a message).
- A scoped default `HttpClient` is resolved from this named client so components/services can inject `HttpClient` directly.

**UI-level services**

- `AuthService` – encapsulates authentication-related calls and state for the UI (e.g., hitting `/api/auth/me`, login/logout flows).
- `ToastService` and `RequestModalService` – singleton services for UI messaging and request dialogs across components.

### Configuration interplay

- API configuration:
  - `LeaveApp.Api/appsettings.json` defines logging, the `DefaultConnection` SQL Server connection string using LocalDB, CORS origins, and `AllowedHosts`.
  - `LeaveApp.Api/appsettings.Development.json` overrides logging and provides example `Auth` and `Email` settings (e.g., domain/DC for AD and file-based email output directory).
- Web configuration:
  - `LeaveApp.Web/appsettings.json` and `LeaveApp.Web/appsettings.Development.json` configure logging and `ApiBaseUrl`, which must match the API's actual URL.
- For local development, the default setup assumes:
  - API running on `https://localhost:7293`.
  - Web front-end running on `https://localhost:7006`.
  - CORS configuration in the API allowing the Web origin(s).

These conventions are important when modifying ports, authentication configuration, or the deployment topology so that API, Web, CORS, and `ApiBaseUrl` remain aligned.