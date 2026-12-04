using RepairConnect.Services.Common;

namespace RepairConnect.Services;

public sealed record StoredTechnicianPhoto(Stream Content, string ContentType);

public interface ITechnicianPhotoStorage
{
    Task<ServiceResult<string>> SaveAsync(int userId, IFormFile file, CancellationToken cancellationToken = default);
    Task<StoredTechnicianPhoto?> OpenAsync(string photoPath, CancellationToken cancellationToken = default);
    void Delete(string photoPath);
}

