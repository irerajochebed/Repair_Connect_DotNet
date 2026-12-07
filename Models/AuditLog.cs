namespace RepairConnect.Models;

/// <summary>One recorded action: who did what, to which record, when and from where.</summary>
public class AuditLog
{
    public int Id { get; set; }

    // Null for actions without a signed-in user, such as a failed sign-in
    public int? UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public required string Action { get; set; }
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
}
