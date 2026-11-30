using System.ComponentModel.DataAnnotations;

namespace RepairConnect.Models.ViewModels;

public abstract class AccountCreationRequest
{
    [CustomValidation(typeof(AccountCreationRequest), nameof(ValidateDateOfBirth))]
    public DateOnly? DateOfBirth { get; set; }

    public static ValidationResult? ValidateDateOfBirth(DateOnly? dob, ValidationContext context)
    {
        if (dob.HasValue && dob.Value >= DateOnly.FromDateTime(DateTime.Today))
        {
            return new ValidationResult("Date of birth must be in the past.");
        }
        return ValidationResult.Success;
    }
    private string? _displayName;
    private string? _email;
    private string? _phoneNumber;

    [Required]
    [MaxLength(100)]
    public string? DisplayName { get => _displayName; set => _displayName = value?.Trim(); }

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string? Email { get => _email; set => _email = value?.Trim(); }

    [MaxLength(20)]
    public string? PhoneNumber { get => _phoneNumber; set => _phoneNumber = value?.Trim(); }

    [Required]
    [MinLength(8)]
    [MaxLength(128)]
    public string? Password { get; set; }

}
