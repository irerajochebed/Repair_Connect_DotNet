using System.ComponentModel.DataAnnotations;

namespace RepairConnect.Models.ViewModels;

/// <summary>Second sign-in step: a 6-digit authenticator code or a recovery code.</summary>
public class TwoFactorLoginRequest
{
    [Required]
    [MaxLength(32)]
    public required string Code { get; set; }
}

/// <summary>Confirms the authenticator app is set up by checking its first code.</summary>
public class EnableTwoFactorRequest
{
    [Required]
    [MaxLength(16)]
    public required string Code { get; set; }
}

/// <summary>Turning 2FA off or making new recovery codes requires the current password.</summary>
public class TwoFactorPasswordRequest
{
    [Required]
    public required string Password { get; set; }
}

public class LoginTwoFactorRequiredVm
{
    public bool RequiresTwoFactor { get; set; } = true;
    public required string Email { get; set; }
}

public class TwoFactorStatusVm
{
    public bool Enabled { get; set; }
    public int RecoveryCodesLeft { get; set; }
}

public class TwoFactorSetupVm
{
    public required string SharedKey { get; set; }
    public required string AuthenticatorUri { get; set; }
}

public class RecoveryCodesVm
{
    public required IReadOnlyList<string> RecoveryCodes { get; set; }
}
