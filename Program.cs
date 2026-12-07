using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using RepairConnect.Controllers;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Security & CORS: Allow the React (Vite) frontend to call this Web API with cookies & CSRF tokens.
builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "https://localhost:5173")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddScoped<ApiAntiforgeryFilter>();
// Cookies are HTTPS-only in Production. A server reached over plain http://IP:port sets
// Security__HttpsOnlyCookies=false so sign-in still works; the cookies stay HttpOnly and SameSite.
var httpsOnlyCookies = builder.Configuration.GetValue("Security:HttpsOnlyCookies", builder.Environment.IsProduction());
var cookieSecurePolicy = httpsOnlyCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "RepairConnect.Csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
});

// 2. Web API Controllers (No Razor Pages — pure JSON API)
// AuditActionFilter writes every successful [AuditAction] endpoint call to the AuditLogs table
builder.Services.AddControllers(options => options.Filters.Add<AuditActionFilter>()).AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// 3. Database (EF Core + SQL Server)
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? builder.Configuration.GetConnectionString("RepairConnect");
builder.Services.AddDbContext<RepairConnectDbContext>(options =>
{
    if (!string.IsNullOrWhiteSpace(connectionString)) options.UseSqlServer(connectionString);
});

// 4. ASP.NET Core Identity + Cookie Authentication
builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    // The email is the user name; registration already validates its format.
    options.User.AllowedUserNameCharacters = string.Empty;
    options.Password.RequireDigit = false;
    options.Password.RequiredLength = 6;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
})
.AddUserStore<CustomUserStore>()
.AddSignInManager<SignInManager<ApplicationUser>>()
.AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
.AddDefaultTokenProviders();
builder.Services.AddScoped<IPasswordHasher<ApplicationUser>, PasswordHasher<ApplicationUser>>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddCookie(IdentityConstants.ApplicationScheme, options =>
    {
        options.Cookie.Name = "RepairConnect.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = cookieSecurePolicy;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        // Pure API: return 401/403 JSON instead of redirecting to HTML login pages
        options.Events.OnRedirectToLogin = context => ApiJsonError(context, 401, "Authentication required.");
        options.Events.OnRedirectToAccessDenied = context => ApiJsonError(context, 403, "Access denied.");
        options.Events.OnValidatePrincipal = async context =>
        {
            var idText = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var db = context.HttpContext.RequestServices.GetRequiredService<RepairConnectDbContext>();
            var user = int.TryParse(idText, out var id)
                ? await db.Users.AsNoTracking().Where(user => user.Id == id)
                    .Select(user => new { user.Status, user.Roles })
                    .SingleOrDefaultAsync(context.HttpContext.RequestAborted)
                : null;
            var expectedRoles = new HashSet<string>(StringComparer.Ordinal);
            if (user != null)
            {
                if ((user.Roles & UserRoles.Client) != 0) expectedRoles.Add("Client");
                if ((user.Roles & UserRoles.Technician) != 0) expectedRoles.Add("Technician");
                if ((user.Roles & UserRoles.Admin) != 0) expectedRoles.Add("Admin");
            }
            var cookieRoles = context.Principal?.FindAll(ClaimTypes.Role).Select(claim => claim.Value)
                ?? Enumerable.Empty<string>();
            if (user == null || user.Status != UserStatus.Active || !expectedRoles.SetEquals(cookieRoles))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            }
        };
    })
    // Short-lived cookie that remembers who passed the password step while they enter their 2FA code
    .AddCookie(IdentityConstants.TwoFactorUserIdScheme, options =>
    {
        options.Cookie.Name = "RepairConnect.2FA";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = cookieSecurePolicy;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = context => ApiJsonError(context, 401, "Authentication required.");
        options.Events.OnRedirectToAccessDenied = context => ApiJsonError(context, 403, "Access denied.");
    });

// 5. Role-based Authorization Policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ClientOnly", policy => policy.RequireRole("Client", "Admin"));
    options.AddPolicy("TechnicianOnly", policy => policy.RequireRole("Technician", "Admin"));
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
});

// 5b. Abuse protection: limit how often one client address can try to sign in, register or enter a 2FA code.
// This slows down password guessing and code guessing. Limits are read from configuration
// ("RateLimiting:AuthPermitLimit" requests per "RateLimiting:AuthWindowSeconds"), so tests and demos can change them.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthRateLimit.PolicyName, httpContext =>
    {
        var configuration = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = configuration.GetValue("RateLimiting:AuthPermitLimit", AuthRateLimit.DefaultPermitLimit);
        var windowSeconds = configuration.GetValue("RateLimiting:AuthWindowSeconds", AuthRateLimit.DefaultWindowSeconds);
        var clientKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(clientKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, permitLimit),
            Window = TimeSpan.FromSeconds(Math.Max(1, windowSeconds)),
            QueueLimit = 0
        });
    });
    options.OnRejected = async (context, cancellationToken) =>
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
        // Log the path and address only - never the request body, which holds the password or code.
        logger.LogWarning("Rate limit reached for {Path} from {Address}",
            context.HttpContext.Request.Path, context.HttpContext.Connection.RemoteIpAddress);
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            title = "Too many requests",
            status = StatusCodes.Status429TooManyRequests,
            detail = "Too many attempts. Please wait a minute and try again."
        }, cancellationToken);
    };
});

// 6. Application Services (Business logic layer)
builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();
builder.Services.AddScoped<IAdminTechnicianService, AdminTechnicianService>();
builder.Services.AddScoped<IAdminRepairService, AdminRepairService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();
builder.Services.AddScoped<IAccountCreationService, AccountCreationService>();
builder.Services.AddScoped<ITechnicianApplicationService, TechnicianApplicationService>();
builder.Services.AddScoped<ITechnicianDocumentStorage, TechnicianDocumentStorage>();
builder.Services.AddScoped<ITechnicianPhotoStorage, TechnicianPhotoStorage>();
builder.Services.AddScoped<IRepairImageStorage, RepairImageStorage>();
builder.Services.AddScoped<IServiceCategoryService, ServiceCategoryService>();

// 7. Swagger API Documentation
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.SwaggerDoc("v1", new OpenApiInfo
{
    Title = "RepairConnect Web API",
    Version = "v1"
}));

var app = builder.Build();

app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
    var failure = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
    logger.LogError(failure?.Error, "Request failed: {Path}", context.Request.Path);
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await Results.Problem(statusCode: 500, title: "Service unavailable",
        detail: "The service could not complete your request. Please try again.").ExecuteAsync(context);
}));

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHsts();
}

// Creates the administrator from SeedAdmin settings, if they are set, in any environment except tests.
if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
    try
    {
        if (await db.Database.CanConnectAsync())
            await DbInitializer.SeedAsync(db, app.Configuration,
                scope.ServiceProvider.GetRequiredService<IPasswordHasher<ApplicationUser>>(),
                scope.ServiceProvider.GetRequiredService<ILogger<Program>>());
        // Optional synthetic sample data (DemoData:Enabled + DemoData:Password in User Secrets).
        if (await db.Database.CanConnectAsync())
            await DemoDataSeeder.SeedFromConfigurationAsync(db, app.Configuration,
                scope.ServiceProvider.GetRequiredService<IPasswordHasher<ApplicationUser>>(),
                scope.ServiceProvider.GetRequiredService<ILogger<Program>>());
    }
    catch (Exception exception)
    {
        app.Logger.LogError(exception, "Initial data could not be loaded. Check the database configuration and migrations.");
    }
}

// Swagger is always on in Development; a server turns it on with Swagger__Enabled=true
if (!app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
var hasFrontend = app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists;
if (hasFrontend)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
app.UseCors("FrontendPolicy");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

if (hasFrontend)
{
    // React handles browser routes. Unknown API paths and missing assets keep their HTTP errors.
    app.MapFallbackToFile("{*path:nonfile:regex(^(?!api(/|$)).*)}", "index.html");
}
else if (app.Environment.IsDevelopment())
{
    app.MapGet("/", () => Results.Redirect("/swagger"));
}

app.Run();

static Task ApiJsonError(RedirectContext<CookieAuthenticationOptions> context, int status, string message)
{
    context.Response.StatusCode = status;
    return context.Response.WriteAsJsonAsync(new
    {
        title = status == 401 ? "Unauthorized" : "Forbidden",
        status,
        detail = message
    });
}

public partial class Program { }

public static class AuthRateLimit
{
    public const string PolicyName = "auth";
    public const int DefaultPermitLimit = 10;
    public const int DefaultWindowSeconds = 60;
}
