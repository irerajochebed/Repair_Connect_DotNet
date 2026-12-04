using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services.Common;

namespace RepairConnect.Services;

public interface IAdminRepairService
{
    Task<ServiceResult<PaginatedList<AdminRepairRowVm>>> GetRepairsAsync(
        RepairRequestStatus? status,
        int? categoryId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<AdminRepairDetailVm>> GetRepairByIdAsync(
        int repairRequestId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult> AssignTechnicianAsync(
        int repairRequestId,
        AssignTechnicianRequest request,
        int adminUserId,
        CancellationToken cancellationToken = default);
}

