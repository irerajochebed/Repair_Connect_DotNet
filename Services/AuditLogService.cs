using Microsoft.EntityFrameworkCore;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.ViewModels;

namespace RepairConnect.Services;

public interface IAuditLogService
{
    /// <summary>Records an action. Never throws: a logging problem must not break the user's action.</summary>
    Task LogAsync(string action, int? userId = null, string? entityType = null, int? entityId = null,
        string? details = null, CancellationToken cancellationToken = default);

    Task<PaginatedList<AuditLogVm>> GetLogsAsync(string? search, string? action, int page, int pageSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetActionNamesAsync(CancellationToken cancellationToken = default);
}

public sealed class AuditLogService(
    IServiceScopeFactory scopeFactory,
    IHttpContextAccessor httpContextAccessor,
    RepairConnectDbContext db,
    ILogger<AuditLogService> logger) : IAuditLogService
{
    public async Task LogAsync(string action, int? userId = null, string? entityType = null, int? entityId = null,
        string? details = null, CancellationToken cancellationToken = default)
    {
        try
        {
            // A separate DbContext, so the log row is saved on its own and never with half-finished changes
            using var scope = scopeFactory.CreateScope();
            var logDb = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
            logDb.AuditLogs.Add(new AuditLog
            {
                Action = action,
                UserId = userId is > 0 ? userId : null,
                EntityType = entityType,
                EntityId = entityId,
                Details = details is { Length: > 500 } ? details[..500] : details,
                IpAddress = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
                CreatedAt = DateTime.UtcNow,
            });
            await logDb.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not write audit log entry {Action}", action);
        }
    }

    public async Task<PaginatedList<AuditLogVm>> GetLogsAsync(string? search, string? action, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(a => a.Action == action);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(a =>
                (a.User != null && (a.User.Email!.Contains(term) || a.User.DisplayName.Contains(term))) ||
                (a.Details != null && a.Details.Contains(term)) ||
                (a.IpAddress != null && a.IpAddress.Contains(term)));
        }

        var rows = query
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Select(a => new AuditLogVm
            {
                Id = a.Id,
                CreatedAt = a.CreatedAt,
                Action = a.Action,
                UserId = a.UserId,
                UserName = a.User != null ? a.User.DisplayName : null,
                UserEmail = a.User != null ? a.User.Email : null,
                EntityType = a.EntityType,
                EntityId = a.EntityId,
                Details = a.Details,
                IpAddress = a.IpAddress,
            });
        return await PaginatedList<AuditLogVm>.CreateAsync(rows, page, pageSize, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetActionNamesAsync(CancellationToken cancellationToken = default) =>
        await db.AuditLogs.AsNoTracking().Select(a => a.Action).Distinct().OrderBy(a => a).ToListAsync(cancellationToken);
}
