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
            .Include(r => r.Bookings).ThenInclude(b => b.Technician).ThenInclude(t => t.User)
            .Include(r => r.Bookings).ThenInclude(b => b.Review)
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
                r.PreferredTime,
                r.Status,
                r.ImagePath,
                r.CreatedAt,
                Bookings = r.Bookings.OrderByDescending(b => b.Id).Select(b => new
                {
                    b.Status,
                    b.IsClientSelected,
                    TechnicianName = b.Technician.User.DisplayName,
                    ReviewRating = b.Review != null ? (int?)b.Review.Rating : null
                }).ToList()
            })
            .ToListAsync(cancellationToken);

        var rows = items.Select(r =>
        {
            var activeBooking = r.Bookings.FirstOrDefault(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Declined);
            var declinedCount = r.Bookings.Count(b => b.Status == BookingStatus.Declined);
            var reviewRating = activeBooking?.ReviewRating;

            var stage = ComputeLifecycleStage(r.Status, activeBooking?.Status, activeBooking?.IsClientSelected == true, reviewRating.HasValue);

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
                PreferredTime = r.PreferredTime,
                Status = r.Status,
                LifecycleStage = stage,
                HasImage = !string.IsNullOrEmpty(r.ImagePath),
                ImageUrl = !string.IsNullOrEmpty(r.ImagePath) ? $"/api/repair-requests/{r.Id}/image" : null,
                AssignedTechnicianName = activeBooking?.TechnicianName,
                BookingStatus = activeBooking?.Status,
                DeclinedCount = declinedCount,
                ReviewRating = reviewRating,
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
            .Include(r => r.Bookings).ThenInclude(b => b.Technician).ThenInclude(t => t.User)
            .Include(r => r.Bookings).ThenInclude(b => b.Review)
            .FirstOrDefaultAsync(r => r.Id == repairRequestId, cancellationToken);

        if (repair == null)
        {
            return ServiceResult<AdminRepairDetailVm>.NotFound("Repair request not found.");
        }

        var technicians = await context.TechnicianProfiles
            .AsNoTracking()
            .Include(tp => tp.User)
            .Include(tp => tp.Categories).ThenInclude(tc => tc.Category)
            .Include(tp => tp.Bookings).ThenInclude(b => b.RepairRequest)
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

            var isCurrentlyWorking = activeBookings.Any(b => b.Status == BookingStatus.InProgress);
            var inProgressOrAcceptedCount = activeBookings.Count(b => b.Status is BookingStatus.Accepted or BookingStatus.InProgress);

            var hasDateConflict = targetDate.HasValue && activeBookings.Any(b =>
            {
                if (b.RepairRequestId == repair.Id) return false;
                var bDate = b.ScheduledDate?.Date ?? b.RepairRequest.PreferredDate?.ToDateTime(TimeOnly.MinValue).Date;
                if (bDate != targetDate.Value) return false;
                if (repair.PreferredTime.HasValue && b.ScheduledDate.HasValue && b.ScheduledDate.Value.TimeOfDay != TimeSpan.Zero)
                {
                    var bTime = TimeOnly.FromDateTime(b.ScheduledDate.Value);
                    return Math.Abs((bTime.ToTimeSpan() - repair.PreferredTime.Value.ToTimeSpan()).TotalMinutes) < 120;
                }
                return true;
            });

            var isRecommended = matchesSkill && !hasDeclined && !isCurrentlyWorking && !hasDateConflict && tp.AvailabilityStatus == AvailabilityStatus.Available;

            string summary;
            if (isCurrentlyWorking)
            {
                summary = "Currently working on another job";
            }
            else if (hasDeclined)
            {
                summary = "Declined this request";
            }
            else if (hasDateConflict && repair.PreferredDate.HasValue)
            {
                summary = repair.PreferredTime.HasValue
                    ? $"Booked on {repair.PreferredDate.Value:dd MMM yyyy} around {repair.PreferredTime.Value:HH:mm}"
                    : $"Booked on {repair.PreferredDate.Value:dd MMM yyyy}";
            }
            else if (tp.AvailabilityStatus != AvailabilityStatus.Available)
            {
                summary = $"Profile status: {tp.AvailabilityStatus}";
            }
            else if (repair.PreferredDate.HasValue)
            {
                summary = repair.PreferredTime.HasValue
                    ? $"Available on {repair.PreferredDate.Value:dd MMM yyyy} at {repair.PreferredTime.Value:HH:mm}"
                    : $"Available on {repair.PreferredDate.Value:dd MMM yyyy}";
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
                ProfilePhotoUrl = string.IsNullOrEmpty(tp.ProfilePhoto) ? null : $"/api/technicians/{tp.UserId}/photo",
                Specialization = tp.Specialization,
                YearsOfExperience = tp.YearsOfExperience,
                Address = tp.Address ?? tp.User.Address,
                AvailabilityStatus = isCurrentlyWorking ? AvailabilityStatus.Busy : tp.AvailabilityStatus,
                MatchesSkill = matchesSkill,
                ApprovedCategories = approvedCategories,
                ActiveBookingCount = inProgressOrAcceptedCount,
                IsCurrentlyWorking = isCurrentlyWorking,
                HasDateConflict = hasDateConflict,
                HasDeclinedThisRequest = hasDeclined,
                IsRecommended = isRecommended,
                AvailabilitySummary = summary
            };
        })
        .OrderByDescending(t => t.MatchesSkill)
        .ThenBy(t => t.IsCurrentlyWorking)
        .ThenBy(t => t.HasDeclinedThisRequest)
        .ThenByDescending(t => t.IsRecommended)
        .ThenBy(t => t.HasDateConflict)
        .ThenBy(t => t.ActiveBookingCount)
        .ThenByDescending(t => t.YearsOfExperience)
        .ToList();

        var activeBooking = repair.Bookings
            .OrderByDescending(b => b.Id)
            .FirstOrDefault(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Declined);

        var review = activeBooking?.Review;
        var stage = ComputeLifecycleStage(repair.Status, activeBooking?.Status, activeBooking?.IsClientSelected == true, review != null);

        var timeline = BuildTimeline(repair, activeBooking, review);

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
            PreferredTime = repair.PreferredTime,
            Status = repair.Status,
            LifecycleStage = stage,
            ImageUrl = !string.IsNullOrEmpty(repair.ImagePath) ? $"/api/repair-requests/{repair.Id}/image" : null,
            CreatedAt = repair.CreatedAt,
            Review = review == null ? null : new ReviewSummaryVm
            {
                Id = review.Id,
                Rating = review.Rating,
                Comment = review.Comment,
                CreatedAt = review.CreatedAt
            },
            LifecycleTimeline = timeline,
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
                    AssignedAt = b.AssignedAt,
                    StartedAt = b.StartedAt,
                    CompletedAt = b.CompletedAt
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
            .Include(tp => tp.Bookings)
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

        if (technician.Bookings.Any(b => b.Status == BookingStatus.InProgress))
        {
            return ServiceResult.Failure($"{technician.User.DisplayName} is currently working on an active job and cannot be assigned.", ServiceErrorType.Conflict);
        }

        var existingConfirmed = repair.Bookings.FirstOrDefault(b => b.Status is BookingStatus.Accepted or BookingStatus.InProgress);
        if (existingConfirmed != null)
        {
            return ServiceResult.Failure("This repair request is already booked by a technician.", ServiceErrorType.Conflict);
        }

        var effectiveDate = request.ScheduledDate ?? repair.PreferredDate;
        var effectiveTime = request.ScheduledTime ?? repair.PreferredTime ?? TimeOnly.MinValue;
        var scheduledDate = effectiveDate?.ToDateTime(effectiveTime);
        var trimmedNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        var existingPending = repair.Bookings.FirstOrDefault(b => b.Status == BookingStatus.Pending);
        if (existingPending?.IsClientSelected == true)
            return ServiceResult.Failure("The client already invited a technician for this repair.", ServiceErrorType.Conflict);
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

        var datePart = scheduledDate.HasValue
            ? $" for {scheduledDate.Value:dd MMM yyyy}" + (scheduledDate.Value.TimeOfDay != TimeSpan.Zero ? $" at {scheduledDate.Value:HH:mm}" : "")
            : string.Empty;
        var notePart = !string.IsNullOrEmpty(trimmedNote) ? $" Note: {trimmedNote}" : string.Empty;

        await notificationService.CreateNotificationAsync(
            technician.UserId,
            "Repair Assignment Request",
            $"Admin matched you to '{repair.Title}' ({repair.Category.Name}) in {repair.ServiceLocation}{datePart}.{notePart} Apply on your Repair board if you would like the client to consider you.",
            $"/Dashboard?panel=board#request-{repair.Id}",
            cancellationToken);

        return ServiceResult.Success();
    }

    private static string ComputeLifecycleStage(RepairRequestStatus reqStatus, BookingStatus? bookingStatus, bool clientSelected, bool hasReview)
    {
        if (reqStatus == RepairRequestStatus.Cancelled) return "Cancelled";
        if (reqStatus == RepairRequestStatus.Completed || bookingStatus == BookingStatus.Completed)
            return hasReview ? "Completed & Reviewed" : "Completed (Awaiting Feedback)";
        if (bookingStatus == BookingStatus.InProgress) return "In Progress";
        if (bookingStatus == BookingStatus.Accepted) return "Scheduled (Confirmed)";
        if (bookingStatus == BookingStatus.Pending)
            return clientSelected ? "Awaiting Technician Confirmation" : "Technician Invited to Apply";
        return "Posted (Awaiting Technician)";
    }

    private static List<RepairLifecycleStepVm> BuildTimeline(RepairRequest repair, Booking? booking, Review? review)
    {
        var when = repair.PreferredDate.HasValue
            ? $"Preferred: {repair.PreferredDate.Value:dd MMM yyyy}" + (repair.PreferredTime.HasValue ? $" at {repair.PreferredTime.Value:HH:mm}" : "")
            : "Flexible date";

        var confirmed = booking is { Status: BookingStatus.Accepted or BookingStatus.InProgress or BookingStatus.Completed };
        var started = booking is { Status: BookingStatus.InProgress or BookingStatus.Completed };
        var completed = booking is { Status: BookingStatus.Completed } || repair.Status == RepairRequestStatus.Completed;

        return
        [
            new()
            {
                Title = "1. Client posted repair request",
                IsDone = true,
                Timestamp = repair.CreatedAt,
                Details = $"{repair.Client.DisplayName} requested {repair.Category.Name} in {repair.ServiceLocation} ({when})."
            },
            new()
            {
                Title = "2. Technician chosen / assigned",
                IsDone = booking != null,
                Timestamp = booking?.AssignedAt ?? booking?.CreatedAt,
                Details = booking != null
                    ? $"{booking.Technician.User.DisplayName} matched for this task."
                    : "Waiting for a technician selection or admin match."
            },
            new()
            {
                Title = "3. Technician confirmed availability",
                IsDone = confirmed,
                Timestamp = confirmed ? booking!.AssignedAt : null,
                Details = confirmed
                    ? (booking!.ScheduledDate.HasValue
                        ? $"Confirmed for {booking.ScheduledDate.Value:dd MMM yyyy}" + (booking.ScheduledDate.Value.TimeOfDay != TimeSpan.Zero ? $" at {booking.ScheduledDate.Value:HH:mm}" : "")
                        : "Availability confirmed.")
                    : booking switch
                    {
                        { Status: BookingStatus.Pending, IsClientSelected: true } => "Awaiting technician confirmation.",
                        { Status: BookingStatus.Pending } => "Awaiting application and client selection.",
                        _ => "Pending."
                    }
            },
            new()
            {
                Title = "4. Work started",
                IsDone = started,
                Timestamp = booking?.StartedAt,
                Details = started ? $"{booking!.Technician.User.DisplayName} started working on the repair." : "Not started yet."
            },
            new()
            {
                Title = "5. Repair completed",
                IsDone = completed,
                Timestamp = booking?.CompletedAt,
                Details = completed ? "Technician marked the repair as completed." : "Not completed yet."
            },
            new()
            {
                Title = "6. Client feedback submitted",
                IsDone = review != null,
                Timestamp = review?.CreatedAt,
                Details = review != null
                    ? $"Rating: {review.Rating}/5" + (!string.IsNullOrWhiteSpace(review.Comment) ? $" — \"{review.Comment}\"" : "")
                    : (completed ? "Waiting for client feedback." : "Available after completion.")
            }
        ];
    }
}
