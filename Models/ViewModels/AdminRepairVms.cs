using System.ComponentModel.DataAnnotations;
using RepairConnect.Models.Enums;

namespace RepairConnect.Models.ViewModels;

public sealed class AdminRepairRowVm
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public int CategoryId { get; set; }
    public required string CategoryName { get; set; }
    public required string ClientName { get; set; }
    public required string ClientEmail { get; set; }
    public required string ServiceLocation { get; set; }
    public RepairUrgency Urgency { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public TimeOnly? PreferredTime { get; set; }
    public RepairRequestStatus Status { get; set; }
    public string LifecycleStage { get; set; } = string.Empty;
    public bool HasImage { get; set; }
    public string? ImageUrl { get; set; }
    public string? AssignedTechnicianName { get; set; }
    public BookingStatus? BookingStatus { get; set; }
    public int DeclinedCount { get; set; }
    public int? ReviewRating { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class AdminRepairBookingVm
{
    public int Id { get; set; }
    public int TechnicianUserId { get; set; }
    public required string TechnicianName { get; set; }
    public BookingStatus Status { get; set; }
    public DateTime? ScheduledDate { get; set; }
    public string? ResponseNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? AssignedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public sealed class RepairLifecycleStepVm
{
    public required string Title { get; set; }
    public bool IsDone { get; set; }
    public DateTime? Timestamp { get; set; }
    public string? Details { get; set; }
}

public sealed class MatchingTechnicianVm
{
    public int UserId { get; set; }
    public required string DisplayName { get; set; }
    public required string Email { get; set; }
    public string? PhoneNumber { get; set; }
    public string? ProfilePhotoUrl { get; set; }
    public required string Specialization { get; set; }
    public int YearsOfExperience { get; set; }
    public string? Address { get; set; }
    public AvailabilityStatus AvailabilityStatus { get; set; }
    public bool MatchesSkill { get; set; }
    public List<string> ApprovedCategories { get; set; } = [];
    public int ActiveBookingCount { get; set; }
    public bool IsCurrentlyWorking { get; set; }
    public bool HasDateConflict { get; set; }
    public bool HasDeclinedThisRequest { get; set; }
    public bool IsRecommended { get; set; }
    public required string AvailabilitySummary { get; set; }
}

public sealed class AdminRepairDetailVm
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public int CategoryId { get; set; }
    public required string CategoryName { get; set; }
    public required string ClientName { get; set; }
    public required string ClientEmail { get; set; }
    public string? ClientPhone { get; set; }
    public required string ServiceLocation { get; set; }
    public RepairUrgency Urgency { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public TimeOnly? PreferredTime { get; set; }
    public RepairRequestStatus Status { get; set; }
    public string LifecycleStage { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public ReviewSummaryVm? Review { get; set; }
    public List<RepairLifecycleStepVm> LifecycleTimeline { get; set; } = [];
    public List<AdminRepairBookingVm> Bookings { get; set; } = [];
    public List<MatchingTechnicianVm> MatchingTechnicians { get; set; } = [];
}

public sealed class AssignTechnicianRequest
{
    [Range(1, int.MaxValue)]
    public int TechnicianUserId { get; set; }
    public DateOnly? ScheduledDate { get; set; }
    public TimeOnly? ScheduledTime { get; set; }
    [MaxLength(1000)]
    public string? Note { get; set; }
}
