using RepairConnect.Models.Enums;

namespace RepairConnect.Models;

public sealed class Booking
{
    public int Id { get; set; }
    public int RepairRequestId { get; set; }
    public RepairRequest RepairRequest { get; set; } = null!;
    public int TechnicianUserId { get; set; }
    public TechnicianProfile Technician { get; set; } = null!;
    public BookingStatus Status { get; set; } = BookingStatus.Pending;
    public bool IsClientSelected { get; set; }
    public DateTime? ScheduledDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? AssignedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ResponseNote { get; set; }
    public Review? Review { get; set; }
}
