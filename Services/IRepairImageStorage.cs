using RepairConnect.Services.Common;

namespace RepairConnect.Services;

public sealed record StoredRepairImage(Stream Content, string FileName, string ContentType);

public interface IRepairImageStorage
{
    Task<ServiceResult<string>> SaveAsync(int clientUserId, IFormFile file, CancellationToken cancellationToken = default);
    Task<StoredRepairImage?> OpenAsync(string imagePath, CancellationToken cancellationToken = default);
    void Delete(string imagePath);
}

