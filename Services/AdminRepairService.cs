using System.Data;
using Microsoft.EntityFrameworkCore;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services.Common;

namespace RepairConnect.Services;

public class AdminRepairService(RepairConnectDbContext context, INotificationService notificationService) : IAdminRepairService
{
    public async Task<ServiceResult<PaginatedList<AdminRepairRowVm>>> GetRepairsAsync(
        RepairRequestStatus? status,
        int? categoryId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 50) pageSize = 50;

        var query = context.RepairRequests
            .AsNoTracking()
            .Include(r => r.Category)
            .Include(r => r.Client)
            .Include(r => r.Bookings)
                .ThenInclude(b => b.Technician)
                    .ThenInclude(t => t.User)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }

        if (categoryId.HasValue)
        {
            query = query.Where(r => r.CategoryId == categoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(r =>
                r.Title.Contains(term) ||
                r.Description.Contains(term) ||
                r.ServiceLocation.Contains(term) ||
                r.Client.DisplayName.Contains(term) ||
                r.Category.Name.Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(r => r.Status == RepairRequestStatus.Open ? 0 : 1)
            .ThenByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new
            {
                r.Id,
                r.Title,
                r.CategoryId,
                CategoryName = r.Category.Name,
                ClientName = r.Client.DisplayName,
                ClientEmail = r.Client.Email ?? string.Empty,
                r.ServiceLocation,
                r.Urgency,
                r.PreferredDate,
                r.Status,
                r.ImagePath,
                r.CreatedAt,
                Bookings = r.Bookings.OrderByDescending(b => b.Id).Select(b => new
                {
                    b.Status,
                    TechnicianName = b.Technician.User.DisplayName
                }).ToList()
            })
            .ToListAsync(cancellationToken);

        var rows = items.Select(r =>
        {
            var activeBooking = r.Bookings.FirstOrDefault(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Declined);
            var declinedCount = r.Bookings.Count(b => b.Status == BookingStatus.Declined);
            return new AdminRepairRowVm
            {
                Id = r.Id,
                Title = r.Title,
                CategoryId = r.CategoryId,
                CategoryName = r.CategoryName,
                ClientName = r.ClientName,
                ClientEmail = r.ClientEmail,
                ServiceLocation = r.ServiceLocation,
                Urgency = r.Urgency,
                PreferredDate = r.PreferredDate,
                Status = r.Status,
                HasImage = !string.IsNullOrEmpty(r.ImagePath),
                ImageUrl = !string.IsNullOrEmpty(r.ImagePath) ? $"/api/repair-requests/{r.Id}/image" : null,
                AssignedTechnicianName = activeBooking?.TechnicianName,
                BookingStatus = activeBooking?.Status,
                DeclinedCount = declinedCount,
                CreatedAt = r.CreatedAt
            };
        }).ToList();

        return ServiceResult<PaginatedList<AdminRepairRowVm>>.Success(
            new PaginatedList<AdminRepairRowVm>(rows, totalCount, page, pageSize));
    }

    public async Task<ServiceResult<AdminRepairDetailVm>> GetRepairByIdAsync(
        int repairRequestId,
        CancellationToken cancellationToken = default)
    {
        var repair = await context.RepairRequests
            .AsNoTracking()
            .Include(r => r.Category)
            .Include(r => r.Client)
            .Include(r => r.Bookings)
                .ThenInclude(b => b.Technician)
                    .ThenInclude(t => t.User)
            .FirstOrDefaultAsync(r => r.Id == repairRequestId, cancellationToken);

        if (repair == null)
        {
            return ServiceResult<AdminRepairDetailVm>.NotFound("Repair request not found.");
        }

        var technicians = await context.TechnicianProfiles
            .AsNoTracking()
            .Include(tp => tp.User)
            .Include(tp => tp.Categories)
                .ThenInclude(tc => tc.Category)
            .Include(tp => tp.Bookings)
                .ThenInclude(b => b.RepairRequest)
            .Where(tp => tp.Status == VerificationStatus.Approved && tp.User.Status == UserStatus.Active && tp.UserId != repair.ClientUserId)
            .ToListAsync(cancellationToken);

        var targetDate = repair.PreferredDate?.ToDateTime(TimeOnly.MinValue).Date;

        var matching = technicians.Select(tp =>
        {
            var approvedCategories = tp.Categories
                .Where(c => c.ReviewStatus == null)
                .Select(c => c.Category.Name)
                .ToList();

            var matchesSkill = tp.Categories.Any(c => c.CategoryId == repair.CategoryId && c.ReviewStatus == null);
            var hasDeclined = tp.Bookings.Any(b => b.RepairRequestId == repair.Id && b.Status == BookingStatus.Declined);

            var activeBookings = tp.Bookings
                .Where(b => b.Status is BookingStatus.Pending or BookingStatus.Accepted or BookingStatus.InProgress)
                .ToList();

            var inProgressOrAcceptedCount = activeBookings.Count(b => b.Status is BookingStatus.Accepted or BookingStatus.InProgress);

            var hasDateConflict = targetDate.HasValue && activeBookings.Any(b =>
                b.RepairRequestId != repair.Id &&
                ((b.ScheduledDate.HasValue && b.ScheduledDate.Value.Date == targetDate.Value) ||
                 (!b.ScheduledDate.HasValue && b.RepairRequest.PreferredDate == repair.PreferredDate)));

            var isRecommended = matchesSkill && !hasDeclined && !hasDateConflict && tp.AvailabilityStatus == AvailabilityStatus.Available;

            string summary;
            if (hasDeclined)
            {
                summary = "Declined this request";
            }
            else if (hasDateConflict && repair.PreferredDate.HasValue)
            {
                summary = $"Booked on {repair.PreferredDate.Value:dd MMM yyyy}";
            }
            else if (tp.AvailabilityStatus != AvailabilityStatus.Available)
            {
                summary = $"Profile status: {tp.AvailabilityStatus}";
            }
            else if (repair.PreferredDate.HasValue)
            {
                summary = $"Available on {repair.PreferredDate.Value:dd MMM yyyy}";
            }
            else
            {
                summary = "Available";
            }

            return new MatchingTechnicianVm
            {
                UserId = tp.UserId,
                DisplayName = tp.User.DisplayName,
                Email = tp.User.Email ?? string.Empty,
                PhoneNumber = tp.User.PhoneNumber,
                Specialization = tp.Specialization,
                YearsOfExperience = tp.YearsOfExperience,
                Address = tp.Address ?? tp.User.Address,
                AvailabilityStatus = tp.AvailabilityStatus,
                MatchesSkill = matchesSkill,
                ApprovedCategories = approvedCategories,
                ActiveBookingCount = inProgressOrAcceptedCount,
                HasDateConflict = hasDateConflict,
                HasDeclinedThisRequest = hasDeclined,
                IsRecommended = isRecommended,
                AvailabilitySummary = summary
            };
        })
        .OrderByDescending(t => t.MatchesSkill)
        .ThenBy(t => t.HasDeclinedThisRequest)
        .ThenByDescending(t => t.IsRecommended)
        .ThenBy(t => t.HasDateConflict)
        .ThenBy(t => t.ActiveBookingCount)
        .ThenByDescending(t => t.YearsOfExperience)
        .ToList();

        var vm = new AdminRepairDetailVm
        {
            Id = repair.Id,
            Title = repair.Title,
            Description = repair.Description,
            CategoryId = repair.CategoryId,
            CategoryName = repair.Category.Name,
            ClientName = repair.Client.DisplayName,
            ClientEmail = repair.Client.Email ?? string.Empty,
            ClientPhone = repair.Client.PhoneNumber,
            ServiceLocation = repair.ServiceLocation,
            Urgency = repair.Urgency,
            PreferredDate = repair.PreferredDate,
            Status = repair.Status,
            ImageUrl = !string.IsNullOrEmpty(repair.ImagePath) ? $"/api/repair-requests/{repair.Id}/image" : null,
            CreatedAt = repair.CreatedAt,
            Bookings = repair.Bookings
                .OrderByDescending(b => b.Id)
                .Select(b => new AdminRepairBookingVm
                {
                    Id = b.Id,
                    TechnicianUserId = b.TechnicianUserId,
                    TechnicianName = b.Technician.User.DisplayName,
                    Status = b.Status,
                    ScheduledDate = b.ScheduledDate,
                    ResponseNote = b.ResponseNote,
                    CreatedAt = b.CreatedAt,
                    AssignedAt = b.AssignedAt
                })
                .ToList(),
            MatchingTechnicians = matching
        };

        return ServiceResult<AdminRepairDetailVm>.Success(vm);
    }

    public async Task<ServiceResult> AssignTechnicianAsync(
        int repairRequestId,
        AssignTechnicianRequest request,
        int adminUserId,
        CancellationToken cancellationToken = default)
    {
        if (request.ScheduledDate.HasValue && request.ScheduledDate.Value < DateOnly.FromDateTime(DateTime.Today))
        {
            return ServiceResult.Failure("Scheduled date must not be in the past.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var repair = await context.RepairRequests
            .Include(r => r.Category)
            .Include(r => r.Bookings)
            .FirstOrDefaultAsync(r => r.Id == repairRequestId, cancellationToken);

        if (repair == null)
        {
            return ServiceResult.NotFound("Repair request not found.");
        }

        if (repair.Status != RepairRequestStatus.Open)
        {
            return ServiceResult.Failure("Only open repair requests can be assigned.", ServiceErrorType.Conflict);
        }

        var technician = await context.TechnicianProfiles
            .Include(tp => tp.User)
            .Include(tp => tp.Categories)
            .FirstOrDefaultAsync(tp => tp.UserId == request.TechnicianUserId && tp.Status == VerificationStatus.Approved && tp.User.Status == UserStatus.Active, cancellationToken);

        if (technician == null)
        {
            return ServiceResult.NotFound("Approved active technician not found.");
        }

        if (technician.UserId == repair.ClientUserId)
        {
            return ServiceResult.Failure("A client cannot be assigned to their own repair request.");
        }

        if (!technician.Categories.Any(c => c.CategoryId == repair.CategoryId && c.ReviewStatus == null))
        {
            return ServiceResult.Failure($"{technician.User.DisplayName} is not approved for {repair.Category.Name}.");
        }

        var existingConfirmed = repair.Bookings.FirstOrDefault(b => b.Status is BookingStatus.Accepted or BookingStatus.InProgress);
        if (existingConfirmed != null)
        {
            return ServiceResult.Failure("This repair request is already booked by a technician.", ServiceErrorType.Conflict);
        }

        var scheduledDate = (request.ScheduledDate ?? repair.PreferredDate)?.ToDateTime(TimeOnly.MinValue);
        var trimmedNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        var existingPending = repair.Bookings.FirstOrDefault(b => b.Status == BookingStatus.Pending);
        if (existingPending != null && existingPending.TechnicianUserId == technician.UserId)
        {
            existingPending.ScheduledDate = scheduledDate;
            existingPending.AssignedAt = DateTime.UtcNow;
            existingPending.ResponseNote = trimmedNote ?? existingPending.ResponseNote;
            await context.SaveChangesAsync(cancellationToken);
        }
        else
        {
            if (existingPending != null)
            {
                existingPending.Status = BookingStatus.Cancelled;
                existingPending.EndedAt = DateTime.UtcNow;
                await context.SaveChangesAsync(cancellationToken);
            }

            context.Bookings.Add(new Booking
            {
                RepairRequestId = repair.Id,
                TechnicianUserId = technician.UserId,
                Status = BookingStatus.Pending,
                ScheduledDate = scheduledDate,
                AssignedAt = DateTime.UtcNow,
                ResponseNote = trimmedNote
            });
            await context.SaveChangesAsync(cancellationToken);
        }

        // Dismiss unread admin decline notifications for this repair now that admin reassigned it
        var adminAlerts = await context.Notifications
            .Where(n => !n.IsRead && n.Link != null && n.Link.Contains($"repairId={repair.Id}"))
            .ToListAsync(cancellationToken);
        foreach (var alert in adminAlerts)
        {
            alert.IsRead = true;
        }
        if (adminAlerts.Count > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        var datePart = scheduledDate.HasValue ? $" for {scheduledDate.Value:dd MMM yyyy}" : string.Empty;
        var notePart = !string.IsNullOrEmpty(trimmedNote) ? $" Note: {trimmedNote}" : string.Empty;

        await notificationService.CreateNotificationAsync(
            technician.UserId,
            "Repair Assignment Request",
            $"Admin matched you to '{repair.Title}' ({repair.Category.Name}) in {repair.ServiceLocation}{datePart}.{notePart} Apply on your Repair board if you would like the client to consider you.",
            $"/Dashboard?panel=board#request-{repair.Id}",
            cancellationToken);

        return ServiceResult.Success();
    }
}

