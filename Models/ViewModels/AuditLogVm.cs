namespace RepairConnect.Models.ViewModels;

public class AuditLogVm
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public required string Action { get; set; }
    public int? UserId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
}
