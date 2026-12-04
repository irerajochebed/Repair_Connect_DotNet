using RepairConnect.Services.Common;

namespace RepairConnect.Services;

public sealed class RepairImageStorage : IRepairImageStorage
{
    public const long MaxFileSize = 5 * 1024 * 1024;
    private readonly string _root;

    public RepairImageStorage(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configured = configuration["RepairImages:StoragePath"];
        _root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "repair-images")
            : Path.IsPathRooted(configured) ? configured : Path.Combine(environment.ContentRootPath, configured));
        var webRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(environment.WebRootPath
            ?? Path.Combine(environment.ContentRootPath, "wwwroot")));
        if (_root.Equals(webRoot, StringComparison.OrdinalIgnoreCase) ||
            _root.StartsWith(webRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Repair image storage must be outside the public web root.");
    }

    public async Task<ServiceResult<string>> SaveAsync(int clientUserId, IFormFile file, CancellationToken cancellationToken = default)
    {
        if (file.Length <= 0 || file.Length > MaxFileSize)
            return ServiceResult<string>.Failure("Upload an image of at most 5 MB.");

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp"))
            return ServiceResult<string>.Failure("Upload a PNG, JPG, JPEG, or WEBP image.");

        await using var source = file.OpenReadStream();
        using var contents = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await source.ReadAsync(buffer, cancellationToken)) != 0)
        {
            if (contents.Length + count > MaxFileSize)
                return ServiceResult<string>.Failure("Upload an image of at most 5 MB.");
            await contents.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
        }

        var bytes = contents.ToArray();
        if (!MatchesSignature(extension, bytes))
            return ServiceResult<string>.Failure("The image contents do not match its PNG, JPEG, or WEBP file type.");

        var relativePath = $"{clientUserId}/{Guid.NewGuid():N}{extension}";
        var absolutePath = Resolve(relativePath)!;
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        try
        {
            await using var destination = new FileStream(absolutePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await destination.WriteAsync(bytes, cancellationToken);
        }
        catch
        {
            Delete(relativePath);
            throw;
        }
        return ServiceResult<string>.Success(relativePath);
    }

    public Task<StoredRepairImage?> OpenAsync(string imagePath, CancellationToken cancellationToken = default)
    {
        var absolutePath = Resolve(imagePath);
        if (absolutePath == null || !File.Exists(absolutePath)) return Task.FromResult<StoredRepairImage?>(null);
        var extension = Path.GetExtension(absolutePath).ToLowerInvariant();
        var contentType = extension switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => null
        };
        if (contentType == null) return Task.FromResult<StoredRepairImage?>(null);
        try
        {
            Stream content = new FileStream(absolutePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            return Task.FromResult<StoredRepairImage?>(new(content, $"RepairIssue{extension}", contentType));
        }
        catch (FileNotFoundException) { return Task.FromResult<StoredRepairImage?>(null); }
        catch (DirectoryNotFoundException) { return Task.FromResult<StoredRepairImage?>(null); }
    }

    public void Delete(string imagePath)
    {
        var absolutePath = Resolve(imagePath);
        if (absolutePath != null && File.Exists(absolutePath)) File.Delete(absolutePath);
    }

    private string? Resolve(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || Path.IsPathRooted(imagePath)) return null;
        try
        {
            var absolutePath = Path.GetFullPath(Path.Combine(_root, imagePath));
            return absolutePath.StartsWith(Path.TrimEndingDirectorySeparator(_root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                ? absolutePath : null;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (PathTooLongException) { return null; }
    }

    private static bool MatchesSignature(string extension, byte[] data) => extension switch
    {
        ".png" => data.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        ".jpg" or ".jpeg" => data.AsSpan().StartsWith(new byte[] { 255, 216, 255 }),
        ".webp" => data.Length >= 12 && data.AsSpan(0, 4).SequenceEqual("RIFF"u8) && data.AsSpan(8, 4).SequenceEqual("WEBP"u8),
        _ => false
    };
}

