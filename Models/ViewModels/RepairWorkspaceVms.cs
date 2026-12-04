using RepairConnect.Models.Enums;

namespace RepairConnect.Models.ViewModels;

public sealed class ReviewSummaryVm
{
    public int Id { get; set; }
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ClientRepairBookingVm
{
    public int Id { get; set; }
    public bool IsClientSelected { get; set; }
    public int TechnicianUserId { get; set; }
    public string TechnicianName { get; set; } = string.Empty;
    public string? TechnicianPhotoUrl { get; set; }
    public BookingStatus Status { get; set; }
    public DateTime? ScheduledDate { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ResponseNote { get; set; }
    public ReviewSummaryVm? Review { get; set; }
}

public sealed record RepairApplicantVm(int TechnicianId, string Name, string Specialization, int YearsOfExperience,
    string? Bio, string? Message, DateOnly? ProposedDate, TimeOnly? ProposedTime);

public sealed class ClientRepairRequestVm
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string ServiceLocation { get; set; } = string.Empty;
    public RepairUrgency Urgency { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public TimeOnly? PreferredTime { get; set; }
    public RepairRequestStatus Status { get; set; }
    public string? ImageUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<RepairApplicantVm> Applicants { get; set; } = [];
    public ClientRepairBookingVm? ActiveBooking { get; set; }
}

public sealed class OpenRepairCardVm
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string ServiceLocation { get; set; } = string.Empty;
    public RepairUrgency Urgency { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public TimeOnly? PreferredTime { get; set; }
    public string? ImageUrl { get; set; }
    public bool HasApplied { get; set; }
    public bool IsEligible { get; set; }
    public bool IsClientSelected { get; set; }
    public TimeOnly? AssignedScheduledTime { get; set; }
    public bool IsAdminAssignment { get; set; }
    public string? ClientName { get; set; }
    public DateOnly? AssignedScheduledDate { get; set; }
    public string? AdminNote { get; set; }
}

public sealed class TechnicianBoardVm
{
    public List<int> EligibleCategoryIds { get; set; } = [];
    public bool IsCurrentlyWorking { get; set; }
    public List<OpenRepairCardVm> PendingAssignments { get; set; } = [];
    public List<OpenRepairCardVm> OpenRepairs { get; set; } = [];
}

public sealed class TechnicianJobVm
{
    public int BookingId { get; set; }
    public int RepairRequestId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string ServiceLocation { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public BookingStatus Status { get; set; }
    public DateTime? ScheduledDate { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public TimeOnly? PreferredTime { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ResponseNote { get; set; }
    public string? ImageUrl { get; set; }
    public ReviewSummaryVm? Review { get; set; }
}
