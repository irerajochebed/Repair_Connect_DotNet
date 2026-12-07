using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services;

namespace RepairConnect.Controllers;

[Route("api/admin/repairs")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminRepairsController(IAdminRepairService adminRepairs) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PaginatedList<AdminRepairRowVm>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRepairs(
        [FromQuery] RepairRequestStatus? status = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > 50 || page > int.MaxValue / pageSize ||
            (status.HasValue && !Enum.IsDefined(status.Value)))
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid Pagination",
                Detail = "Page must be at least 1 and pageSize must be between 1 and 50.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var result = await adminRepairs.GetRepairsAsync(status, categoryId, search, page, pageSize, cancellationToken);
        return ToActionResult(result);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(AdminRepairDetailVm), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRepair(int id, CancellationToken cancellationToken)
    {
        var result = await adminRepairs.GetRepairByIdAsync(id, cancellationToken);
        return ToActionResult(result);
    }

    [HttpPost("{id:int}/assign")]
    [AuditAction("RepairAssigned", "RepairRequest")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AssignTechnician(
        int id,
        [FromBody] AssignTechnicianRequest request,
        CancellationToken cancellationToken)
    {
        var result = await adminRepairs.AssignTechnicianAsync(id, request, CurrentUserId, cancellationToken);
        return ToActionResult(result);
    }
}

