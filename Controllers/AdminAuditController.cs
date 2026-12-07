using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RepairConnect.Models;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services;

namespace RepairConnect.Controllers;

[Route("api/admin/audit-logs")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminAuditController(IAuditLogService audit) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PaginatedList<AuditLogVm>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetLogs(
        [FromQuery] string? search = null,
        [FromQuery] string? action = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > 100 || page > int.MaxValue / pageSize)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid Pagination",
                Detail = "Page must be at least 1 and pageSize must be between 1 and 100.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        return Ok(await audit.GetLogsAsync(search, action, page, pageSize, cancellationToken));
    }

    [HttpGet("actions")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActions(CancellationToken cancellationToken) =>
        Ok(await audit.GetActionNamesAsync(cancellationToken));
}
