using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace RepairConnect.Models;

[PrimaryKey(nameof(RepairRequestId), nameof(TechnicianId))]
public sealed class RepairApplication
{
    public int RepairRequestId { get; set; }
    public RepairRequest RepairRequest { get; set; } = null!;
    public int TechnicianId { get; set; }
    public TechnicianProfile Technician { get; set; } = null!;
    [MaxLength(1000)]
    public string? Message { get; set; }
    public DateOnly? ProposedDate { get; set; }
    public TimeOnly? ProposedTime { get; set; }
    public DateTime AppliedAt { get; set; } = DateTime.UtcNow;
}
