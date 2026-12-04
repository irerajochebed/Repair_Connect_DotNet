using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services;

namespace RepairConnect.Controllers;

[Route("api/repair-requests")]
[Authorize]
public sealed class RepairRequestsController(
    RepairConnectDbContext db,
    IRepairImageStorage imageStorage,
    INotificationService notificationService,
    IOptions<JsonOptions> jsonOptions) : ApiControllerBase
{
    public sealed record RequestInput(
        int? CategoryId,
        [Required, StringLength(150)] string Title,
        [Required, StringLength(4000)] string Description,
        [Required, StringLength(300)] string ServiceLocation,
        RepairUrgency Urgency,
        DateOnly? PreferredDate,
        int[]? CategoryIds = null,
        TimeOnly? PreferredTime = null,
        int? SelectedTechnicianUserId = null);

    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken ct)
    {
        var userId = CurrentUserId;
        var items = await db.RepairRequests.AsNoTracking()
            .Where(r => r.ClientUserId == userId)
            .Include(r => r.Category)
            .Include(r => r.Bookings).ThenInclude(b => b.Technician).ThenInclude(t => t.User)
            .Include(r => r.Bookings).ThenInclude(b => b.Review)
            .OrderByDescending(r => r.Id)
            .ToListAsync(ct);

        var result = items.Select(r =>
        {
            var booking = r.Bookings
                .OrderByDescending(b => b.Id)
                .FirstOrDefault(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Declined);

            return new ClientRepairRequestVm
            {
                Id = r.Id,
                Title = r.Title,
                Description = r.Description,
                CategoryId = r.CategoryId,
                CategoryName = r.Category.Name,
                ServiceLocation = r.ServiceLocation,
                Urgency = r.Urgency,
                PreferredDate = r.PreferredDate,
                PreferredTime = r.PreferredTime,
                Status = r.Status,
                ImageUrl = string.IsNullOrEmpty(r.ImagePath) ? null : $"/api/repair-requests/{r.Id}/image",
                CreatedAt = r.CreatedAt,
                ActiveBooking = booking == null ? null : new ClientRepairBookingVm
                {
                    Id = booking.Id,
                    TechnicianUserId = booking.TechnicianUserId,
                    TechnicianName = booking.Technician.User.DisplayName,
                    TechnicianPhotoUrl = string.IsNullOrEmpty(booking.Technician.ProfilePhoto) ? null : $"/api/technicians/{booking.TechnicianUserId}/photo",
                    Status = booking.Status,
                    ScheduledDate = booking.ScheduledDate,
                    StartedAt = booking.StartedAt,
                    CompletedAt = booking.CompletedAt,
                    ResponseNote = booking.ResponseNote,
                    Review = booking.Review == null ? null : new ReviewSummaryVm
                    {
                        Id = booking.Review.Id,
                        Rating = booking.Review.Rating,
                        Comment = booking.Review.Comment,
                        CreatedAt = booking.Review.CreatedAt
                    }
                }
            };
        }).ToList();

        return Ok(result);
    }

    [HttpGet("board")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> GetBoard(CancellationToken ct)
    {
        var userId = CurrentUserId;
        var eligibleIds = await db.TechnicianCategories.AsNoTracking()
            .Where(c => c.TechnicianUserId == userId && c.ReviewStatus == null && c.Technician.Status == VerificationStatus.Approved)
            .Select(c => c.CategoryId)
            .ToListAsync(ct);
        var eligibleSet = eligibleIds.ToHashSet();

        var isCurrentlyWorking = await db.Bookings.AsNoTracking()
            .AnyAsync(b => b.TechnicianUserId == userId && b.Status == BookingStatus.InProgress, ct);

        var pendingAssignments = await db.Bookings.AsNoTracking()
            .Include(b => b.RepairRequest).ThenInclude(r => r.Category)
            .Include(b => b.RepairRequest).ThenInclude(r => r.Client)
            .Where(b => b.TechnicianUserId == userId && b.Status == BookingStatus.Pending && b.RepairRequest.Status == RepairRequestStatus.Open)
            .OrderByDescending(b => b.Id)
            .ToListAsync(ct);

        var pendingRequestIds = pendingAssignments.Select(b => b.RepairRequestId).ToHashSet();
        var declinedRequestIds = (await db.Bookings.AsNoTracking()
            .Where(b => b.TechnicianUserId == userId && b.Status == BookingStatus.Declined)
            .Select(b => b.RepairRequestId)
            .ToListAsync(ct)).ToHashSet();

        var available = await db.RepairRequests.AsNoTracking().Include(r => r.Category)
            .Where(r => r.Status == RepairRequestStatus.Open && r.ClientUserId != userId &&
                        !pendingRequestIds.Contains(r.Id) && !declinedRequestIds.Contains(r.Id))
            .OrderByDescending(r => r.Id)
            .ToListAsync(ct);

        var vm = new TechnicianBoardVm
        {
            EligibleCategoryIds = eligibleIds,
            IsCurrentlyWorking = isCurrentlyWorking,
            PendingAssignments = pendingAssignments.Select(b => new OpenRepairCardVm
            {
                Id = b.RepairRequest.Id,
                Title = b.RepairRequest.Title,
                Description = b.RepairRequest.Description,
                CategoryId = b.RepairRequest.CategoryId,
                CategoryName = b.RepairRequest.Category.Name,
                ServiceLocation = b.RepairRequest.ServiceLocation,
                Urgency = b.RepairRequest.Urgency,
                PreferredDate = b.RepairRequest.PreferredDate,
                PreferredTime = b.RepairRequest.PreferredTime,
                ImageUrl = string.IsNullOrEmpty(b.RepairRequest.ImagePath) ? null : $"/api/repair-requests/{b.RepairRequest.Id}/image",
                IsEligible = true,
                IsAdminAssignment = true,
                ClientName = b.RepairRequest.Client.DisplayName,
                AssignedScheduledDate = b.ScheduledDate.HasValue ? DateOnly.FromDateTime(b.ScheduledDate.Value) : b.RepairRequest.PreferredDate,
                AdminNote = b.ResponseNote
            }).ToList(),
            OpenRepairs = available.Select(r =>
            {
                var isEligible = eligibleSet.Contains(r.CategoryId);
                return new OpenRepairCardVm
                {
                    Id = r.Id,
                    Title = r.Title,
                    Description = r.Description,
                    CategoryId = r.CategoryId,
                    CategoryName = r.Category.Name,
                    ServiceLocation = isEligible ? r.ServiceLocation : string.Empty,
                    Urgency = r.Urgency,
                    PreferredDate = r.PreferredDate,
                    PreferredTime = r.PreferredTime,
                    ImageUrl = string.IsNullOrEmpty(r.ImagePath) ? null : $"/api/repair-requests/{r.Id}/image",
                    IsEligible = isEligible,
                    IsAdminAssignment = false
                };
            }).ToList()
        };

        return Ok(vm);
    }

    [HttpGet("jobs")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> GetJobs(CancellationToken ct)
    {
        var userId = CurrentUserId;
        var jobs = await db.Bookings.AsNoTracking()
            .Include(b => b.RepairRequest).ThenInclude(r => r.Category)
            .Include(b => b.RepairRequest).ThenInclude(r => r.Client)
            .Include(b => b.Review)
            .Where(b => b.TechnicianUserId == userId && b.Status != BookingStatus.Cancelled)
            .OrderByDescending(b => b.Id)
            .ToListAsync(ct);

        var result = jobs.Select(b => new TechnicianJobVm
        {
            BookingId = b.Id,
            RepairRequestId = b.RepairRequestId,
            Title = b.RepairRequest.Title,
            Description = b.RepairRequest.Description,
            CategoryName = b.RepairRequest.Category.Name,
            ServiceLocation = b.RepairRequest.ServiceLocation,
            ClientName = b.RepairRequest.Client.DisplayName,
            Status = b.Status,
            ScheduledDate = b.ScheduledDate,
            PreferredDate = b.RepairRequest.PreferredDate,
            PreferredTime = b.RepairRequest.PreferredTime,
            StartedAt = b.StartedAt,
            CompletedAt = b.CompletedAt,
            ResponseNote = b.ResponseNote,
            ImageUrl = string.IsNullOrEmpty(b.RepairRequest.ImagePath) ? null : $"/api/repair-requests/{b.RepairRequestId}/image",
            Review = b.Review == null ? null : new ReviewSummaryVm
            {
                Id = b.Review.Id,
                Rating = b.Review.Rating,
                Comment = b.Review.Comment,
                CreatedAt = b.Review.CreatedAt
            }
        }).ToList();

        return Ok(result);
    }

    [HttpPost]
    [Authorize(Policy = "ClientOnly")]
    [RequestSizeLimit(7 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        RequestInput? input;
        IFormFile? imageFile = null;

        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(ct);
            var catIds = new List<int>();
            foreach (var raw in form["categoryIds"])
            {
                if (int.TryParse(raw, out var cid)) catIds.Add(cid);
            }
            int? singleCatId = int.TryParse(form["categoryId"], out var sCid) ? sCid : null;

            var title = form["title"].ToString().Trim();
            var description = form["description"].ToString().Trim();
            var location = form["serviceLocation"].ToString().Trim();

            var urgencyRaw = form["urgency"].ToString().Trim();
            var urgency = string.IsNullOrEmpty(urgencyRaw)
                ? RepairUrgency.Medium
                : Enum.TryParse<RepairUrgency>(urgencyRaw, ignoreCase: true, out var parsedUrgency)
                    ? parsedUrgency
                    : (RepairUrgency)(-1);

            DateOnly? preferredDate = null;
            var dateRaw = form["preferredDate"].ToString().Trim();
            if (!string.IsNullOrEmpty(dateRaw))
            {
                if (!DateOnly.TryParse(dateRaw, out var parsedDate))
                    return BadRequest(new { detail = "Enter a valid preferred date." });
                preferredDate = parsedDate;
            }

            TimeOnly? preferredTime = null;
            var timeRaw = form["preferredTime"].ToString().Trim();
            if (!string.IsNullOrEmpty(timeRaw))
            {
                if (!TimeOnly.TryParse(timeRaw, out var parsedTime))
                    return BadRequest(new { detail = "Enter a valid preferred time." });
                preferredTime = parsedTime;
            }

            int? selectedTechId = int.TryParse(form["selectedTechnicianUserId"], out var stid) && stid > 0 ? stid : null;

            input = new RequestInput(singleCatId, title, description, location, urgency, preferredDate, catIds.ToArray(), preferredTime, selectedTechId);
            imageFile = form.Files.GetFile("image");
        }
        else
        {
            try
            {
                input = await Request.ReadFromJsonAsync<RequestInput>(jsonOptions.Value.JsonSerializerOptions, ct);
            }
            catch (JsonException)
            {
                return BadRequest(new { detail = "Invalid repair request payload." });
            }
        }

        if (input == null)
            return BadRequest(new { detail = "Repair request details are required." });

        var validationErrors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), validationErrors, validateAllProperties: true))
            return BadRequest(new { detail = validationErrors[0].ErrorMessage ?? "Check the repair request details." });

        var ids = input.CategoryIds?.Distinct().ToArray() is { Length: > 0 } multi
            ? multi
            : input.CategoryId is int single ? [single] : Array.Empty<int>();

        if (ids.Length == 0 || !Enum.IsDefined(input.Urgency) ||
            await db.ServiceCategories.CountAsync(c => ids.Contains(c.Id) && c.IsActive, ct) != ids.Length)
            return BadRequest(new { detail = "Choose available services and a valid urgency." });

        if (input.PreferredDate.HasValue && input.PreferredDate.Value < DateOnly.FromDateTime(DateTime.Today))
            return BadRequest(new { detail = "Preferred date for repair must not be in the past." });

        TechnicianProfile? selectedTechnician = null;
        if (input.SelectedTechnicianUserId is int chosenTechId)
        {
            if (chosenTechId == CurrentUserId)
                return BadRequest(new { detail = "You cannot select yourself for your own repair request." });

            selectedTechnician = await db.TechnicianProfiles
                .Include(tp => tp.User)
                .Include(tp => tp.Categories)
                .Include(tp => tp.Bookings).ThenInclude(b => b.RepairRequest)
                .FirstOrDefaultAsync(tp => tp.UserId == chosenTechId && tp.Status == VerificationStatus.Approved && tp.User.Status == UserStatus.Active, ct);

            if (selectedTechnician == null)
                return BadRequest(new { detail = "Selected technician is not available." });

            var approvedTechCats = selectedTechnician.Categories
                .Where(c => c.ReviewStatus == null)
                .Select(c => c.CategoryId)
                .ToHashSet();

            if (!ids.All(id => approvedTechCats.Contains(id)))
                return BadRequest(new { detail = $"{selectedTechnician.User.DisplayName} is not approved for all selected service categories." });

            if (selectedTechnician.Bookings.Any(b => b.Status == BookingStatus.InProgress))
                return Conflict(new { detail = $"{selectedTechnician.User.DisplayName} is currently working on another repair and cannot take new services right now." });

            if (selectedTechnician.AvailabilityStatus != AvailabilityStatus.Available)
                return Conflict(new { detail = $"{selectedTechnician.User.DisplayName} is currently {selectedTechnician.AvailabilityStatus}." });

            if (input.PreferredDate.HasValue)
            {
                var targetDate = input.PreferredDate.Value.ToDateTime(TimeOnly.MinValue).Date;
                var conflict = selectedTechnician.Bookings
                    .Where(b => b.Status is BookingStatus.Pending or BookingStatus.Accepted or BookingStatus.InProgress)
                    .Any(b =>
                    {
                        var bookingDate = b.ScheduledDate?.Date ?? b.RepairRequest.PreferredDate?.ToDateTime(TimeOnly.MinValue).Date;
                        if (bookingDate != targetDate) return false;
                        if (input.PreferredTime.HasValue && b.ScheduledDate.HasValue && b.ScheduledDate.Value.TimeOfDay != TimeSpan.Zero)
                        {
                            var bTime = TimeOnly.FromDateTime(b.ScheduledDate.Value);
                            return Math.Abs((bTime.ToTimeSpan() - input.PreferredTime.Value.ToTimeSpan()).TotalMinutes) < 120;
                        }
                        return true;
                    });
                if (conflict)
                    return Conflict(new { detail = $"{selectedTechnician.User.DisplayName} is already booked for the selected date and time." });
            }
        }

        string? savedImagePath = null;
        if (imageFile is { Length: > 0 })
        {
            var saveResult = await imageStorage.SaveAsync(CurrentUserId, imageFile, ct);
            if (!saveResult.Succeeded)
                return BadRequest(new { detail = saveResult.Error });
            savedImagePath = saveResult.Data;
        }

        var requests = ids.Select(id => new RepairRequest
        {
            ClientUserId = CurrentUserId,
            CategoryId = id,
            Title = input.Title.Trim(),
            Description = input.Description.Trim(),
            ServiceLocation = input.ServiceLocation.Trim(),
            Urgency = input.Urgency,
            PreferredDate = input.PreferredDate,
            PreferredTime = input.PreferredTime,
            ImagePath = savedImagePath
        }).ToArray();

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.RepairRequests.AddRange(requests);
            await db.SaveChangesAsync(ct);

            if (selectedTechnician != null)
            {
                DateTime? scheduled = input.PreferredDate.HasValue
                    ? input.PreferredDate.Value.ToDateTime(input.PreferredTime ?? TimeOnly.MinValue)
                    : null;

                foreach (var req in requests)
                {
                    db.Bookings.Add(new Booking
                    {
                        RepairRequestId = req.Id,
                        TechnicianUserId = selectedTechnician.UserId,
                        Status = BookingStatus.Pending,
                        ScheduledDate = scheduled,
                        AssignedAt = DateTime.UtcNow
                    });
                }
                await db.SaveChangesAsync(ct);
            }

            await transaction.CommitAsync(ct);
        }
        catch
        {
            if (savedImagePath != null) imageStorage.Delete(savedImagePath);
            throw;
        }

        if (selectedTechnician != null)
        {
            var clientName = await db.Users.AsNoTracking()
                .Where(u => u.Id == CurrentUserId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(ct) ?? "A client";

            var when = input.PreferredDate.HasValue
                ? $" on {input.PreferredDate.Value:dd MMM yyyy}" + (input.PreferredTime.HasValue ? $" at {input.PreferredTime.Value:HH:mm}" : "")
                : string.Empty;

            await notificationService.CreateNotificationAsync(
                selectedTechnician.UserId,
                "Client Selected You for a Repair",
                $"{clientName} selected you for '{requests[0].Title}' in {requests[0].ServiceLocation}{when}. Please confirm your availability on the Repair board.",
                $"/Dashboard?panel=board#request-{requests[0].Id}",
                ct);
        }

        return Created($"/Dashboard#request-{requests[0].Id}", new { id = requests[0].Id, ids = requests.Select(r => r.Id) });
    }

    [HttpGet("{id:int}/image")]
    public async Task<IActionResult> GetImage(int id, CancellationToken ct)
    {
        var repair = await db.RepairRequests.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new { r.ClientUserId, r.ImagePath })
            .FirstOrDefaultAsync(ct);

        if (repair == null || string.IsNullOrEmpty(repair.ImagePath))
            return NotFound();

        if (repair.ClientUserId != CurrentUserId && !User.IsInRole("Admin") && !User.IsInRole("Technician"))
            return Forbid();

        var stored = await imageStorage.OpenAsync(repair.ImagePath, ct);
        if (stored == null)
            return NotFound();

        Response.Headers.XContentTypeOptions = "nosniff";
        return File(stored.Content, stored.ContentType);
    }

    public sealed record AcceptInput(DateOnly? ScheduledDate = null, TimeOnly? ScheduledTime = null, [StringLength(1000)] string? Note = null);

    [HttpPost("{id:int}/accept")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> Accept(int id, AcceptInput input, CancellationToken ct)
    {
        if (input.ScheduledDate.HasValue && input.ScheduledDate.Value < DateOnly.FromDateTime(DateTime.Today))
            return BadRequest(new { detail = "Scheduled date must not be in the past." });

        var technicianId = CurrentUserId;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        // Rule: If technician is currently working on an active InProgress repair, they cannot take another service!
        var isAlreadyWorking = await db.Bookings.AnyAsync(b => b.TechnicianUserId == technicianId && b.Status == BookingStatus.InProgress, ct);
        if (isAlreadyWorking)
            return Conflict(new { detail = "You are currently working on an active repair and cannot take another service until it is completed." });

        var repair = await db.RepairRequests
            .Include(r => r.Bookings)
            .FirstOrDefaultAsync(r => r.Id == id && r.ClientUserId != technicianId && r.Status == RepairRequestStatus.Open, ct);

        if (repair == null)
            return Conflict(new { detail = "This request is no longer available to you." });

        var isApprovedForCategory = await db.TechnicianCategories.AnyAsync(c =>
            c.TechnicianUserId == technicianId &&
            c.CategoryId == repair.CategoryId &&
            c.ReviewStatus == null &&
            c.Technician.Status == VerificationStatus.Approved, ct);

        if (!isApprovedForCategory)
            return Conflict(new { detail = "This request is no longer available to you." });

        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        var effectiveDate = input.ScheduledDate ?? repair.PreferredDate;
        var effectiveTime = input.ScheduledTime ?? repair.PreferredTime ?? TimeOnly.MinValue;
        DateTime? scheduled = effectiveDate?.ToDateTime(effectiveTime);

        var existingPending = repair.Bookings.FirstOrDefault(b => b.Status == BookingStatus.Pending);
        if (existingPending != null && existingPending.TechnicianUserId == technicianId)
        {
            existingPending.Status = BookingStatus.Accepted;
            existingPending.AssignedAt ??= DateTime.UtcNow;
            existingPending.ScheduledDate = scheduled ?? existingPending.ScheduledDate;
            if (note != null) existingPending.ResponseNote = note;
        }
        else
        {
            if (existingPending != null)
            {
                existingPending.Status = BookingStatus.Cancelled;
                existingPending.EndedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }

            db.Bookings.Add(new Booking
            {
                RepairRequestId = id,
                TechnicianUserId = technicianId,
                Status = BookingStatus.Accepted,
                AssignedAt = DateTime.UtcNow,
                ScheduledDate = scheduled,
                ResponseNote = note
            });
        }

        repair.Status = RepairRequestStatus.Booked;

        var techAlerts = await db.Notifications
            .Where(n => n.UserId == technicianId && !n.IsRead && n.Link != null && n.Link.Contains($"#request-{id}"))
            .ToListAsync(ct);
        foreach (var alert in techAlerts) alert.IsRead = true;

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var techName = await db.Users.AsNoTracking()
            .Where(u => u.Id == technicianId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(ct) ?? "A technician";

        var finalDate = scheduled ?? existingPending?.ScheduledDate;
        var dateSuffix = finalDate.HasValue
            ? $" for {finalDate.Value:dd MMM yyyy}" + (finalDate.Value.TimeOfDay != TimeSpan.Zero ? $" at {finalDate.Value:HH:mm}" : "")
            : string.Empty;
        var noteSuffix = note != null ? $" Message: \"{note}\"" : string.Empty;

        await notificationService.CreateNotificationAsync(
            repair.ClientUserId,
            "Repair Request Accepted",
            $"{techName} confirmed availability and accepted your repair request '{repair.Title}'{dateSuffix}.{noteSuffix}",
            $"/Dashboard?panel=personal#request-{id}",
            ct);

        return NoContent();
    }

    public sealed record DeclineInput([StringLength(1000)] string? Note = null);

    [HttpPost("{id:int}/decline")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> Decline(int id, DeclineInput input, CancellationToken ct)
    {
        var technicianId = CurrentUserId;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var repair = await db.RepairRequests
            .Include(r => r.Bookings)
            .FirstOrDefaultAsync(r => r.Id == id && r.ClientUserId != technicianId && r.Status == RepairRequestStatus.Open, ct);

        if (repair == null)
            return Conflict(new { detail = "This request is no longer open." });

        var pendingAssignment = repair.Bookings.FirstOrDefault(b => b.TechnicianUserId == technicianId && b.Status == BookingStatus.Pending);
        var isApprovedForCategory = await db.TechnicianCategories.AnyAsync(c =>
            c.TechnicianUserId == technicianId &&
            c.CategoryId == repair.CategoryId &&
            c.ReviewStatus == null &&
            c.Technician.Status == VerificationStatus.Approved, ct);

        if (pendingAssignment == null && !isApprovedForCategory)
            return Forbid();

        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        var wasAssigned = pendingAssignment != null;

        if (pendingAssignment != null)
        {
            pendingAssignment.Status = BookingStatus.Declined;
            pendingAssignment.EndedAt = DateTime.UtcNow;
            pendingAssignment.ResponseNote = note;
        }
        else if (!repair.Bookings.Any(b => b.TechnicianUserId == technicianId && b.Status == BookingStatus.Declined))
        {
            db.Bookings.Add(new Booking
            {
                RepairRequestId = id,
                TechnicianUserId = technicianId,
                Status = BookingStatus.Declined,
                EndedAt = DateTime.UtcNow,
                ResponseNote = note
            });
        }

        var techAlerts = await db.Notifications
            .Where(n => n.UserId == technicianId && !n.IsRead && n.Link != null && n.Link.Contains($"#request-{id}"))
            .ToListAsync(ct);
        foreach (var alert in techAlerts) alert.IsRead = true;

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (wasAssigned)
        {
            var techName = await db.Users.AsNoTracking()
                .Where(u => u.Id == technicianId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(ct) ?? "A technician";
            var reasonText = note != null ? $" Reason: {note}" : string.Empty;

            await notificationService.CreateNotificationAsync(
                repair.ClientUserId,
                "Technician Unavailable",
                $"{techName} declined '{repair.Title}'.{reasonText} Another technician can accept or an admin will assist.",
                $"/Dashboard?panel=personal#request-{id}",
                ct);

            await notificationService.NotifyAdminsAsync(
                "Assigned Repair Declined",
                $"{techName} declined '{repair.Title}'.{reasonText} Please check available matching technicians.",
                $"/Dashboard?panel=repairs&repairId={id}",
                ct);
        }

        return NoContent();
    }

    [HttpPost("{id:int}/start")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> Start(int id, CancellationToken ct)
    {
        var technicianId = CurrentUserId;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var hasOtherInProgress = await db.Bookings.AnyAsync(
            b => b.TechnicianUserId == technicianId && b.Status == BookingStatus.InProgress && b.RepairRequestId != id, ct);
        if (hasOtherInProgress)
            return Conflict(new { detail = "You already have another repair in progress. Complete it before starting a new job." });

        var now = DateTime.UtcNow;
        var changed = await db.Bookings
            .Where(b => b.RepairRequestId == id && b.TechnicianUserId == technicianId && b.Status == BookingStatus.Accepted)
            .ExecuteUpdateAsync(set => set
                .SetProperty(b => b.Status, BookingStatus.InProgress)
                .SetProperty(b => b.StartedAt, now), ct);

        if (changed == 0)
            return Conflict(new { detail = "This booking is no longer available for that action." });

        // Mark technician as Busy while actively working on the repair so they cannot take other services
        await db.TechnicianProfiles
            .Where(tp => tp.UserId == technicianId)
            .ExecuteUpdateAsync(set => set.SetProperty(tp => tp.AvailabilityStatus, AvailabilityStatus.Busy), ct);

        await transaction.CommitAsync(ct);

        await NotifyClientBookingProgress(id, technicianId, BookingStatus.InProgress, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/complete")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> Complete(int id, CancellationToken ct)
    {
        var technicianId = CurrentUserId;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var now = DateTime.UtcNow;
        var changed = await db.Bookings
            .Where(b => b.RepairRequestId == id && b.TechnicianUserId == technicianId && b.Status == BookingStatus.InProgress)
            .ExecuteUpdateAsync(set => set
                .SetProperty(b => b.Status, BookingStatus.Completed)
                .SetProperty(b => b.CompletedAt, now)
                .SetProperty(b => b.EndedAt, now), ct);

        if (changed == 0)
            return Conflict(new { detail = "This booking is no longer available for that action." });

        await db.RepairRequests
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.Status, RepairRequestStatus.Completed), ct);

        // Restore technician availability back to Available once no active InProgress job remains
        var stillWorking = await db.Bookings.AnyAsync(b => b.TechnicianUserId == technicianId && b.Status == BookingStatus.InProgress, ct);
        if (!stillWorking)
        {
            await db.TechnicianProfiles
                .Where(tp => tp.UserId == technicianId && tp.AvailabilityStatus == AvailabilityStatus.Busy)
                .ExecuteUpdateAsync(set => set.SetProperty(tp => tp.AvailabilityStatus, AvailabilityStatus.Available), ct);
        }

        await transaction.CommitAsync(ct);

        await NotifyClientBookingProgress(id, technicianId, BookingStatus.Completed, ct);
        return NoContent();
    }

    public sealed record ReviewInput([Range(1, 5)] int Rating, [StringLength(2000)] string? Comment = null);

    [HttpPost("{id:int}/review")]
    [Authorize(Policy = "ClientOnly")]
    public async Task<IActionResult> SubmitReview(int id, [FromBody] ReviewInput input, CancellationToken ct)
    {
        if (input.Rating < 1 || input.Rating > 5)
            return BadRequest(new { detail = "Rating must be between 1 and 5." });

        var clientId = CurrentUserId;
        var booking = await db.Bookings
            .Include(b => b.RepairRequest)
            .Include(b => b.Technician).ThenInclude(t => t.User)
            .Include(b => b.Review)
            .FirstOrDefaultAsync(b => b.RepairRequestId == id && b.RepairRequest.ClientUserId == clientId && b.Status == BookingStatus.Completed, ct);

        if (booking == null)
        {
            var exists = await db.RepairRequests.AnyAsync(r => r.Id == id && r.ClientUserId == clientId, ct);
            return exists
                ? Conflict(new { detail = "You can leave feedback only after the repair is completed." })
                : NotFound(new { detail = "Repair request not found." });
        }

        if (booking.Review != null)
            return Conflict(new { detail = "Feedback has already been submitted for this repair." });

        var review = new Review
        {
            BookingId = booking.Id,
            Rating = input.Rating,
            Comment = string.IsNullOrWhiteSpace(input.Comment) ? null : input.Comment.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        db.Reviews.Add(review);
        await db.SaveChangesAsync(ct);

        var clientName = await db.Users.AsNoTracking()
            .Where(u => u.Id == clientId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(ct) ?? "Client";

        await notificationService.CreateNotificationAsync(
            booking.TechnicianUserId,
            "New Client Feedback",
            $"{clientName} rated your work on '{booking.RepairRequest.Title}' {input.Rating}/5." + (review.Comment != null ? $" \"{review.Comment}\"" : ""),
            "/Dashboard?panel=jobs",
            ct);

        await notificationService.NotifyAdminsAsync(
            "Client Feedback Submitted",
            $"{clientName} submitted {input.Rating}/5 feedback for '{booking.RepairRequest.Title}' (Technician: {booking.Technician.User.DisplayName}).",
            $"/Dashboard?panel=repairs&repairId={id}",
            ct);

        return Ok(new ReviewSummaryVm
        {
            Id = review.Id,
            Rating = review.Rating,
            Comment = review.Comment,
            CreatedAt = review.CreatedAt
        });
    }

    private async Task NotifyClientBookingProgress(int repairRequestId, int technicianId, BookingStatus status, CancellationToken ct)
    {
        var info = await db.RepairRequests.AsNoTracking()
            .Where(r => r.Id == repairRequestId)
            .Select(r => new { r.ClientUserId, r.Title })
            .FirstOrDefaultAsync(ct);
        if (info == null) return;

        var techName = await db.Users.AsNoTracking()
            .Where(u => u.Id == technicianId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(ct) ?? "Your technician";

        var title = status == BookingStatus.InProgress ? "Repair In Progress" : "Repair Completed";
        var msg = status == BookingStatus.InProgress
            ? $"{techName} has started working on your repair '{info.Title}'."
            : $"{techName} marked your repair '{info.Title}' as completed. Please leave feedback on your workspace.";
        await notificationService.CreateNotificationAsync(info.ClientUserId, title, msg, $"/Dashboard?panel=personal#request-{repairRequestId}", ct);
    }
}
