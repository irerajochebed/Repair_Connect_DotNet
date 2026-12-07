using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services;
using RepairConnect.Services.Common;

namespace RepairConnect.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ServiceFilter(typeof(ApiAntiforgeryFilter))]
public class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAccountCreationService _accountCreation;
    private readonly IUserClaimsPrincipalFactory<ApplicationUser> _claimsFactory;
    private readonly IAntiforgery _antiforgery;
    private readonly IAuditLogService _audit;

    private const string AuthenticatorIssuer = "RepairConnect";
    private const string RememberMeItem = "rc.rememberMe";
    private const string AttemptsItem = "rc.2faAttempts";
    private const int MaxTwoFactorAttempts = 5;
    private const int RecoveryCodeCount = 10;

    private int CurrentUserId
    {
        get
        {
            var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return int.TryParse(claim, out var id) ? id : 0;
        }
    }

    public AuthController(
        UserManager<ApplicationUser> userManager,
        IAccountCreationService accountCreation,
        IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory,
        IAntiforgery antiforgery,
        IAuditLogService audit)
    {
        _userManager = userManager;
        _accountCreation = accountCreation;
        _claimsFactory = claimsFactory;
        _antiforgery = antiforgery;
        _audit = audit;
    }

    [HttpGet("csrf")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult GetCsrfToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { requestToken = tokens.RequestToken });
    }

    [HttpPost("register")]
    [EnableRateLimiting(AuthRateLimit.PolicyName)]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthUserVm), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Already signed in",
                Detail = "Sign out before creating another account.",
                Status = StatusCodes.Status409Conflict
            });
        }

        var result = await _accountCreation.CreateAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            return result.ErrorType switch
            {
                ServiceErrorType.Conflict => Conflict(new ProblemDetails
                {
                    Title = "Conflict",
                    Detail = result.Error ?? "An error occurred.",
                    Status = StatusCodes.Status409Conflict
                }),
                _ => BadRequest(new ProblemDetails
                {
                    Title = "Bad Request",
                    Detail = result.Error ?? "An error occurred.",
                    Status = StatusCodes.Status400BadRequest
                })
            };
        }

        var user = result.Data!;
        var principal = await _claimsFactory.CreateAsync(user);
        await HttpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal,
            new AuthenticationProperties { IsPersistent = false });
        await _audit.LogAsync("AccountRegistered", user.Id, "User", user.Id);

        return Created("/api/auth/me", ToAuthUserVm(user));
    }

    [HttpPost("login")]
    [EnableRateLimiting(AuthRateLimit.PolicyName)]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var user = await _userManager.FindByEmailAsync(request.Email.Trim());

        if (user == null || user.Status == UserStatus.Inactive)
        {
            await _audit.LogAsync("LoginFailed", user?.Id, "User", user?.Id,
                user == null ? $"Unknown email: {request.Email.Trim()}" : "Inactive account");
            return BadRequest(new ProblemDetails
            {
                Title = "Authentication Failed",
                Detail = "Invalid email or password.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var isPasswordValid = await _userManager.CheckPasswordAsync(user, request.Password);
        if (!isPasswordValid)
        {
            await _audit.LogAsync("LoginFailed", user.Id, "User", user.Id, "Wrong password");
            return BadRequest(new ProblemDetails
            {
                Title = "Authentication Failed",
                Detail = "Invalid email or password.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (user.TwoFactorEnabled)
        {
            // Password is correct, but the user must still enter a code from their authenticator app.
            // Remember who they are in a short-lived cookie; they are not signed in yet.
            var pendingPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Name, user.Id.ToString()) },
                IdentityConstants.TwoFactorUserIdScheme));
            var pendingProperties = new AuthenticationProperties
            {
                IsPersistent = false,
                ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(5)
            };
            pendingProperties.Items[RememberMeItem] = request.RememberMe ? "1" : "0";
            pendingProperties.Items[AttemptsItem] = "0";
            await HttpContext.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, pendingPrincipal, pendingProperties);
            await _audit.LogAsync("TwoFactorCodeRequested", user.Id, "User", user.Id, "Password accepted, waiting for code");

            return Ok(new LoginTwoFactorRequiredVm { Email = user.Email ?? string.Empty });
        }

        await HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await SignInUserAsync(user, request.RememberMe);
        await _audit.LogAsync("LoginSucceeded", user.Id, "User", user.Id, "Password");
        return Ok(ToAuthUserVm(user));
    }

    [HttpPost("login/2fa")]
    [EnableRateLimiting(AuthRateLimit.PolicyName)]
    [AllowAnonymous]
    public async Task<IActionResult> LoginTwoFactor([FromBody] TwoFactorLoginRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var pending = await HttpContext.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        var userIdText = pending.Principal?.FindFirstValue(ClaimTypes.Name);
        var user = pending.Succeeded && int.TryParse(userIdText, out _)
            ? await _userManager.FindByIdAsync(userIdText!)
            : null;

        if (user == null || user.Status != UserStatus.Active || !user.TwoFactorEnabled || pending.Properties == null)
        {
            await HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
            return Error(StatusCodes.Status401Unauthorized, "Sign-in expired",
                "Your sign-in has expired. Enter your email and password again.");
        }

        if (!await IsValidTwoFactorCodeAsync(user, request.Code, allowRecoveryCode: true))
        {
            var attempts = int.TryParse(pending.Properties.GetString(AttemptsItem), out var count)
                ? count + 1
                : 1;
            if (attempts >= MaxTwoFactorAttempts)
            {
                await _audit.LogAsync("TwoFactorLocked", user.Id, "User", user.Id, $"{attempts} wrong codes");
                await HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
                return Error(StatusCodes.Status401Unauthorized, "Too many attempts",
                    "Too many incorrect codes. Enter your email and password again.");
            }

            // Save the attempt count; the original 5-minute expiry is kept.
            pending.Properties.Items[AttemptsItem] = attempts.ToString();
            await HttpContext.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, pending.Principal!, pending.Properties);
            await _audit.LogAsync("TwoFactorFailed", user.Id, "User", user.Id, $"Wrong code, attempt {attempts}");
            return Error(StatusCodes.Status400BadRequest, "Invalid code",
                "That code is not valid. Check your authenticator app and try again.");
        }

        var rememberMe = pending.Properties.GetString(RememberMeItem) == "1";
        await HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await SignInUserAsync(user, rememberMe);
        var usedRecoveryCode = request.Code.Count(char.IsAsciiDigit) != 6 || request.Code.Any(char.IsAsciiLetter);
        await _audit.LogAsync("LoginSucceeded", user.Id, "User", user.Id,
            usedRecoveryCode ? "Password and recovery code" : "Password and authenticator code");
        return Ok(ToAuthUserVm(user));
    }

    [HttpGet("2fa")]
    [Authorize]
    public async Task<IActionResult> GetTwoFactorStatus()
    {
        var user = await _userManager.FindByIdAsync(CurrentUserId.ToString());
        if (user == null) return UserNotFound();

        return Ok(new TwoFactorStatusVm
        {
            Enabled = user.TwoFactorEnabled,
            RecoveryCodesLeft = user.TwoFactorEnabled ? await _userManager.CountRecoveryCodesAsync(user) : 0
        });
    }

    [HttpPost("2fa/setup")]
    [Authorize]
    public async Task<IActionResult> SetUpTwoFactor()
    {
        var user = await _userManager.FindByIdAsync(CurrentUserId.ToString());
        if (user == null) return UserNotFound();
        if (user.TwoFactorEnabled)
        {
            return Error(StatusCodes.Status409Conflict, "Already enabled",
                "Two-factor authentication is already on. Turn it off first to connect a new app.");
        }

        // A new secret each time setup starts, so an old, unfinished QR code stops working.
        var reset = await _userManager.ResetAuthenticatorKeyAsync(user);
        if (!reset.Succeeded) return IdentityError(reset);

        var key = await _userManager.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        return Ok(new TwoFactorSetupVm
        {
            SharedKey = FormatKey(key),
            AuthenticatorUri = BuildAuthenticatorUri(user.Email ?? string.Empty, key)
        });
    }

    [HttpPost("2fa/enable")]
    [Authorize]
    public async Task<IActionResult> EnableTwoFactor([FromBody] EnableTwoFactorRequest request)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var user = await _userManager.FindByIdAsync(CurrentUserId.ToString());
        if (user == null) return UserNotFound();
        if (user.TwoFactorEnabled)
        {
            return Error(StatusCodes.Status409Conflict, "Already enabled", "Two-factor authentication is already on.");
        }
        if (string.IsNullOrEmpty(user.AuthenticatorKey))
        {
            return Error(StatusCodes.Status400BadRequest, "Setup not started", "Start the setup again to get a QR code.");
        }
        if (!await IsValidTwoFactorCodeAsync(user, request.Code, allowRecoveryCode: false))
        {
            return Error(StatusCodes.Status400BadRequest, "Invalid code",
                "That code is not valid. Enter the current 6-digit code from your authenticator app.");
        }

        var enabled = await _userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enabled.Succeeded) return IdentityError(enabled);

        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        await _audit.LogAsync("TwoFactorEnabled", user.Id, "User", user.Id);
        return Ok(new RecoveryCodesVm { RecoveryCodes = codes?.ToList() ?? new List<string>() });
    }

    [HttpPost("2fa/disable")]
    [Authorize]
    public async Task<IActionResult> DisableTwoFactor([FromBody] TwoFactorPasswordRequest request)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var user = await _userManager.FindByIdAsync(CurrentUserId.ToString());
        if (user == null) return UserNotFound();
        if (!await _userManager.CheckPasswordAsync(user, request.Password))
        {
            return Error(StatusCodes.Status400BadRequest, "Incorrect password", "Your password is incorrect.");
        }

        user.TwoFactorEnabled = false;
        user.AuthenticatorKey = null;
        user.TwoFactorRecoveryCodes = null;
        var updated = await _userManager.UpdateAsync(user);
        if (!updated.Succeeded) return IdentityError(updated);
        await _audit.LogAsync("TwoFactorDisabled", user.Id, "User", user.Id);

        return NoContent();
    }

    [HttpPost("2fa/recovery-codes")]
    [Authorize]
    public async Task<IActionResult> RegenerateRecoveryCodes([FromBody] TwoFactorPasswordRequest request)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var user = await _userManager.FindByIdAsync(CurrentUserId.ToString());
        if (user == null) return UserNotFound();
        if (!user.TwoFactorEnabled)
        {
            return Error(StatusCodes.Status400BadRequest, "Not enabled", "Turn on two-factor authentication first.");
        }
        if (!await _userManager.CheckPasswordAsync(user, request.Password))
        {
            return Error(StatusCodes.Status400BadRequest, "Incorrect password", "Your password is incorrect.");
        }

        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        await _audit.LogAsync("RecoveryCodesRegenerated", user.Id, "User", user.Id);
        return Ok(new RecoveryCodesVm { RecoveryCodes = codes?.ToList() ?? new List<string>() });
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _audit.LogAsync("Logout", CurrentUserId, "User", CurrentUserId);
        await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetCurrentUser()
    {
        var user = await _userManager.FindByIdAsync(CurrentUserId.ToString());
        if (user == null)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Not Found",
                Detail = "User not found.",
                Status = StatusCodes.Status404NotFound
            });
        }

        return Ok(ToAuthUserVm(user));
    }

    private async Task SignInUserAsync(ApplicationUser user, bool rememberMe)
    {
        var principal = await _claimsFactory.CreateAsync(user);
        var authProperties = new AuthenticationProperties
        {
            IsPersistent = rememberMe,
            ExpiresUtc = rememberMe ? DateTimeOffset.UtcNow.AddDays(14) : null
        };

        await HttpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal, authProperties);
    }

    /// <summary>
    /// Accepts a 6-digit authenticator code, or (at sign-in only) a one-time recovery code.
    /// A used recovery code is removed so it cannot be used again.
    /// </summary>
    private async Task<bool> IsValidTwoFactorCodeAsync(ApplicationUser user, string code, bool allowRecoveryCode)
    {
        var compact = new string(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        if (compact.Length == 6 && compact.All(char.IsAsciiDigit))
        {
            return await _userManager.VerifyTwoFactorTokenAsync(
                user, _userManager.Options.Tokens.AuthenticatorTokenProvider, compact);
        }

        return allowRecoveryCode
            && compact.Length > 0
            && (await _userManager.RedeemTwoFactorRecoveryCodeAsync(user, compact)).Succeeded;
    }

    private static string FormatKey(string key)
    {
        var groups = Enumerable.Range(0, (key.Length + 3) / 4)
            .Select(i => key.Substring(i * 4, Math.Min(4, key.Length - i * 4)));
        return string.Join(' ', groups).ToLowerInvariant();
    }

    private static string BuildAuthenticatorUri(string email, string key)
    {
        var issuer = UrlEncoder.Default.Encode(AuthenticatorIssuer);
        return $"otpauth://totp/{issuer}:{UrlEncoder.Default.Encode(email)}?secret={key}&issuer={issuer}&digits=6";
    }

    private ObjectResult Error(int status, string title, string detail) =>
        StatusCode(status, new ProblemDetails { Title = title, Detail = detail, Status = status });

    private ObjectResult UserNotFound() =>
        Error(StatusCodes.Status404NotFound, "Not Found", "User not found.");

    private ObjectResult IdentityError(IdentityResult result) =>
        Error(StatusCodes.Status400BadRequest, "Bad Request",
            string.Join(" ", result.Errors.Select(error => error.Description)));

    private static AuthUserVm ToAuthUserVm(ApplicationUser user) => new()
    {
        Id = user.Id,
        DisplayName = user.DisplayName,
        Email = user.Email ?? string.Empty,
        DateOfBirth = user.DateOfBirth,
        PhoneNumber = user.PhoneNumber,
        Roles = user.Roles,
        Status = user.Status,
        TwoFactorEnabled = user.TwoFactorEnabled
    };
}
