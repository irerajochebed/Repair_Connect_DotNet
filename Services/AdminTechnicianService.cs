using System.Data;
using Microsoft.EntityFrameworkCore;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services.Common;

namespace RepairConnect.Services;

public class AdminTechnicianService : IAdminTechnicianService
{
    private readonly RepairConnectDbContext _context;
    private readonly INotificationService _notificationService;

    public AdminTechnicianService(RepairConnectDbContext context, INotificationService? notificationService = null)
    {
        _context = context;
        _notificationService = notificationService ?? new NotificationService(context, Microsoft.Extensions.Logging.Abstractions.NullLogger<NotificationService>.Instance);
    }

    public async Task<ServiceResult<PaginatedList<TechnicianReviewRowVm>>> GetTechniciansAsync(
        VerificationStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 50) pageSize = 50;

        var targetStatus = status ?? VerificationStatus.Pending;

        var query = _context.TechnicianProfiles
            .Include(tp => tp.User)
            .Include(tp => tp.Documents)
            .Where(tp => (tp.Status == VerificationStatus.Approved && tp.Categories.Any(c => c.ReviewStatus == VerificationStatus.Pending)
                ? VerificationStatus.Pending : tp.Status) == targetStatus);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim();
            query = query.Where(tp =>
                tp.User.DisplayName.Contains(trimmed) ||
                tp.Specialization.Contains(trimmed));
        }

        query = query.OrderByDescending(tp => tp.CreatedAt);

        var count = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(tp => new TechnicianReviewRowVm
            {
                UserId = tp.UserId,
                DisplayName = tp.User.DisplayName,
                Specialization = tp.Specialization,
                YearsOfExperience = tp.YearsOfExperience,
                Status = targetStatus,
                CategoryReview = tp.Status == VerificationStatus.Approved && targetStatus == VerificationStatus.Pending,
                DocumentCount = tp.Documents.Count,
                CreatedAt = tp.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var paginatedList = new PaginatedList<TechnicianReviewRowVm>(items, count, page, pageSize);
        return ServiceResult<PaginatedList<TechnicianReviewRowVm>>.Success(paginatedList);
    }

    public async Task<ServiceResult<TechnicianReviewVm>> GetTechnicianByIdAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        var profile = await _context.TechnicianProfiles
            .Include(tp => tp.User)
            .Include(tp => tp.ReviewedByUser)
            .Include(tp => tp.Documents)
            .Include(tp => tp.Categories)
                .ThenInclude(tc => tc.Category)
            .FirstOrDefaultAsync(tp => tp.UserId == userId, cancellationToken);

        if (profile == null)
        {
            return ServiceResult<TechnicianReviewVm>.NotFound("Technician profile not found.");
        }

        var vm = new TechnicianReviewVm
        {
            UserId = profile.UserId,
            DisplayName = profile.User.DisplayName,
            Email = profile.User.Email ?? string.Empty,
            PhoneNumber = profile.User.PhoneNumber,
            Specialization = profile.Specialization,
            Bio = profile.Bio,
            YearsOfExperience = profile.YearsOfExperience,
            Address = profile.Address ?? profile.User.Address,
            Status = profile.Status,
            RejectionReason = profile.RejectionReason,
            ReviewedByName = profile.ReviewedByUser?.DisplayName,
            ReviewedAt = profile.ReviewedAt,
            PendingCategories = profile.Categories.Where(c => c.ReviewStatus == VerificationStatus.Pending)
                .Select(c => new ApplicationCategoryVm { Id = c.CategoryId, Name = c.Category.Name, Status = VerificationStatus.Pending }).ToList(),
            Categories = profile.Categories.Where(c => c.ReviewStatus == null).Select(c => c.Category.Name).ToList(),
            Documents = profile.Documents.Select(d => new DocumentVm
            {
                Id = d.Id,
                FileName = $"Qualification{System.IO.Path.GetExtension(d.Document)}",
                DownloadUrl = $"/api/technician-application/documents/{d.Id}",
                UploadedAt = d.UploadedAt
            }).ToList()
        };

        return ServiceResult<TechnicianReviewVm>.Success(vm);
    }

    private Task<bool> HasPendingCategories(int userId, CancellationToken ct) =>
        _context.TechnicianCategories.AnyAsync(c => c.TechnicianUserId == userId && c.ReviewStatus == VerificationStatus.Pending, ct);

    public async Task<ServiceResult> ReviewCategoriesAsync(int userId, int[] ids, bool approve, string? reason, CancellationToken ct)
    {
        var requested = ids.Distinct().ToArray();
        if (requested.Length == 0 || (!approve && (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 2000)))
            return ServiceResult.Failure("Select requested categories and give a reason for rejection.");
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var links = await _context.TechnicianCategories.Where(c => c.TechnicianUserId == userId &&
            c.Technician.Status == VerificationStatus.Approved && (!approve || c.Technician.User.Status == UserStatus.Active) &&
            requested.Contains(c.CategoryId) && c.ReviewStatus == VerificationStatus.Pending).ToListAsync(ct);
        if (links.Count != requested.Length)
            return ServiceResult.Failure("The application has changed. Refresh before reviewing.", ServiceErrorType.Conflict);
        foreach (var link in links)
        {
            link.ReviewStatus = approve ? null : VerificationStatus.Rejected;
            link.RejectionReason = approve ? null : reason!.Trim();
        }
        await _context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ServiceResult.Success();
    }

    public async Task<ServiceResult> ApproveTechnicianAsync(
        int userId,
        int currentAdminId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var profile = await _context.TechnicianProfiles
            .Include(tp => tp.User)
            .FirstOrDefaultAsync(tp => tp.UserId == userId, cancellationToken);

        if (profile == null)
        {
            return ServiceResult.NotFound("Technician profile not found.");
        }

        if (await HasPendingCategories(userId, cancellationToken)) return ServiceResult.Failure("Review the requested categories separately.", ServiceErrorType.Conflict);

        if (profile.User.Status != UserStatus.Active)
        {
            return ServiceResult.Failure("Activate the applicant's account before approving it.");
        }

        var wasAlreadyApproved = profile.Status == VerificationStatus.Approved;
        profile.Status = VerificationStatus.Approved;
        if (!wasAlreadyApproved)
        {
            profile.AvailabilityStatus = AvailabilityStatus.Available;
        }
        profile.User.Roles |= UserRoles.Client | UserRoles.Technician;
        profile.ReviewedByUserId = currentAdminId;
        profile.ReviewedAt = DateTime.UtcNow;
        profile.RejectionReason = null;

        var adminNotifications = await _context.Notifications
            .Where(n => !n.IsRead && (n.Link != null && n.Link.Contains($"userId={userId}") ||
                        (n.Title == "New Technician Application" && n.Message.Contains(profile.User.DisplayName))))
            .ToListAsync(cancellationToken);
        foreach (var notif in adminNotifications)
        {
            notif.IsRead = true;
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (!wasAlreadyApproved)
        {
            await _notificationService.CreateNotificationAsync(
                userId,
                "Technician Application Approved",
                "Congratulations! Your technician application has been approved. You can now access the Repair Board to apply for jobs.",
                "/Dashboard?panel=board",
                cancellationToken);
        }

        return ServiceResult.Success();
    }

    public async Task<ServiceResult> RejectTechnicianAsync(
        int userId,
        string reason,
        int currentAdminId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 2000)
        {
            return ServiceResult.Failure(
                "A rejection reason of at most 2000 characters is required.",
                ServiceErrorType.BadRequest);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var profile = await _context.TechnicianProfiles
            .Include(tp => tp.User)
            .FirstOrDefaultAsync(tp => tp.UserId == userId, cancellationToken);

        if (profile == null)
        {
            return ServiceResult.NotFound("Technician profile not found.");
        }

        if (await HasPendingCategories(userId, cancellationToken)) return ServiceResult.Failure("Review the requested categories separately.", ServiceErrorType.Conflict);

        profile.Status = VerificationStatus.Rejected;
        profile.AvailabilityStatus = AvailabilityStatus.Offline;
        profile.User.Roles = (profile.User.Roles | UserRoles.Client) & ~UserRoles.Technician;
        profile.RejectionReason = reason.Trim();
        profile.ReviewedByUserId = currentAdminId;
        profile.ReviewedAt = DateTime.UtcNow;

        var adminNotifications = await _context.Notifications
            .Where(n => !n.IsRead && (n.Link != null && n.Link.Contains($"userId={userId}") ||
                        (n.Title == "New Technician Application" && n.Message.Contains(profile.User.DisplayName))))
            .ToListAsync(cancellationToken);
        foreach (var notif in adminNotifications)
        {
            notif.IsRead = true;
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await _notificationService.CreateNotificationAsync(
            userId,
            "Technician Application Update",
            $"Your technician application was not approved. Reason: {reason.Trim()}",
            "/Dashboard?panel=technician",
            cancellationToken);

        return ServiceResult.Success();
    }
}
