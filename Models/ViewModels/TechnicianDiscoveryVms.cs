using RepairConnect.Models.Enums;

namespace RepairConnect.Models.ViewModels;

public sealed class TechnicianOptionVm
{
    public int UserId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string? ProfilePhotoUrl { get; set; }
    public string Specialization { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public int YearsOfExperience { get; set; }
    public List<string> ApprovedCategories { get; set; } = [];
    public List<int> MatchingCategoryIds { get; set; } = [];
    public AvailabilityStatus AvailabilityStatus { get; set; }
    public bool IsAvailableForSlot { get; set; }
    public string AvailabilityNote { get; set; } = string.Empty;
    public double? AverageRating { get; set; }
    public int ReviewCount { get; set; }
}

