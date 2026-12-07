using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using RepairConnect.Services;

namespace RepairConnect.Controllers;

/// <summary>
/// Marks an endpoint whose successful calls are written to the audit log.
/// Example: [AuditAction("TechnicianApproved", "TechnicianProfile", "userId")]
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AuditActionAttribute(string action, string? entityType = null, string idRouteValue = "id") : Attribute
{
    public string Action { get; } = action;
    public string? EntityType { get; } = entityType;
    public string IdRouteValue { get; } = idRouteValue;
}

/// <summary>Global filter: after an [AuditAction] endpoint succeeds (2xx), records who did it and on which record.</summary>
public sealed class AuditActionFilter(IAuditLogService audit) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();

        var attribute = context.ActionDescriptor.EndpointMetadata.OfType<AuditActionAttribute>().FirstOrDefault();
        if (attribute == null || executed.Exception != null && !executed.ExceptionHandled)
        {
            return;
        }

        var status = executed.Result switch
        {
            IStatusCodeActionResult { StatusCode: { } code } => code,
            ObjectResult or EmptyResult => StatusCodes.Status200OK,
            _ => executed.HttpContext.Response.StatusCode,
        };
        if (status is < 200 or >= 300)
        {
            return;
        }

        var userId = int.TryParse(context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
        int? entityId = context.RouteData.Values.TryGetValue(attribute.IdRouteValue, out var raw) &&
                        int.TryParse(raw?.ToString(), out var parsed) ? parsed : null;
        if (entityId == null && executed.Result is ObjectResult { Value: { } value })
        {
            // Newly created records: take the Id from the response body when there is one
            entityId = value.GetType().GetProperty("Id")?.GetValue(value) as int?;
        }

        await audit.LogAsync(attribute.Action, userId, attribute.EntityType, entityId,
            cancellationToken: context.HttpContext.RequestAborted);
    }
}
