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
        int[]? CategoryIds = null);

    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken ct)
    {
        var userId = CurrentUserId;
        var items = await db.RepairRequests.AsNoTracking()
            .Where(r => r.ClientUserId == userId)
            .Include(r => r.Category)
            .Include(r => r.Bookings).ThenInclude(b => b.Technician).ThenInclude(t => t.User)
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
                Status = r.Status,
                ImageUrl = string.IsNullOrEmpty(r.ImagePath) ? null : $"/api/repair-requests/{r.Id}/image",
                CreatedAt = r.CreatedAt,
                ActiveBooking = booking == null ? null : new ClientRepairBookingVm
                {
                    Id = booking.Id,
                    TechnicianName = booking.Technician.User.DisplayName,
                    Status = booking.Status,
                    ScheduledDate = booking.ScheduledDate,
                    ResponseNote = booking.ResponseNote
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

        var available = await db.RepairRequests.AsNoTracking()
            .Include(r => r.Category)
            .Where(r => r.Status == RepairRequestStatus.Open && r.ClientUserId != userId &&
                        !pendingRequestIds.Contains(r.Id) && !declinedRequestIds.Contains(r.Id))
            .OrderByDescending(r => r.Id)
            .ToListAsync(ct);

        var vm = new TechnicianBoardVm
        {
            EligibleCategoryIds = eligibleIds,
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
            ResponseNote = b.ResponseNote,
            ImageUrl = string.IsNullOrEmpty(b.RepairRequest.ImagePath) ? null : $"/api/repair-requests/{b.RepairRequestId}/image"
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

            input = new RequestInput(singleCatId, title, description, location, urgency, preferredDate, catIds.ToArray());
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
            ImagePath = savedImagePath
        }).ToArray();

        try
        {
            db.RepairRequests.AddRange(requests);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (savedImagePath != null) imageStorage.Delete(savedImagePath);
            throw;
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

    public sealed record AcceptInput(DateOnly? ScheduledDate = null, [StringLength(1000)] string? Note = null);

    [HttpPost("{id:int}/accept")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> Accept(int id, AcceptInput input, CancellationToken ct)
    {
        if (input.ScheduledDate.HasValue && input.ScheduledDate.Value < DateOnly.FromDateTime(DateTime.Today))
            return BadRequest(new { detail = "Scheduled date must not be in the past." });

        var technicianId = CurrentUserId;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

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
        var scheduled = input.ScheduledDate?.ToDateTime(TimeOnly.MinValue);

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

        // Mark assignment notifications for this technician on this request as read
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
        var dateSuffix = finalDate.HasValue ? $" for {finalDate.Value:dd MMM yyyy}" : string.Empty;
        var noteSuffix = note != null ? $" Message: \"{note}\"" : string.Empty;

        await notificationService.CreateNotificationAsync(
            repair.ClientUserId,
            "Repair Request Accepted",
            $"{techName} accepted your repair request '{repair.Title}'{dateSuffix}.{noteSuffix}",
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
            await notificationService.NotifyAdminsAsync(
                "Assigned Repair Declined",
                $"{techName} declined the assigned repair '{repair.Title}'.{reasonText} Please assign another available technician.",
                $"/Dashboard?panel=repairs&repairId={id}",
                ct);
        }

        return NoContent();
    }

    [HttpPost("{id:int}/start")]
    [Authorize(Policy = "TechnicianOnly")]
    public Task<IActionResult> Start(int id, CancellationToken ct) =>
        Advance(id, BookingStatus.Accepted, BookingStatus.InProgress, ct);

    [HttpPost("{id:int}/complete")]
    [Authorize(Policy = "TechnicianOnly")]
    public Task<IActionResult> Complete(int id, CancellationToken ct) =>
        Advance(id, BookingStatus.InProgress, BookingStatus.Completed, ct);

    private async Task<IActionResult> Advance(int id, BookingStatus from, BookingStatus to, CancellationToken ct)
    {
        var technicianId = CurrentUserId;
        var booking = db.Bookings.Where(b => b.RepairRequestId == id && b.TechnicianUserId == technicianId && b.Status == from);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = DateTime.UtcNow;
        var changed = to == BookingStatus.Completed
            ? await booking.ExecuteUpdateAsync(set => set.SetProperty(b => b.Status, to)
                .SetProperty(b => b.CompletedAt, now).SetProperty(b => b.EndedAt, now), ct)
            : await booking.ExecuteUpdateAsync(set => set.SetProperty(b => b.Status, to), ct);
        if (changed == 0) return Conflict(new { detail = "This booking is no longer available for that action." });
        if (to == BookingStatus.Completed)
            await db.RepairRequests.Where(r => r.Id == id).ExecuteUpdateAsync(set => set.SetProperty(r => r.Status, RepairRequestStatus.Completed), ct);
        await transaction.CommitAsync(ct);

        var info = await db.RepairRequests.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new { r.ClientUserId, r.Title })
            .FirstOrDefaultAsync(ct);
        if (info != null)
        {
            var techName = await db.Users.AsNoTracking()
                .Where(u => u.Id == technicianId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(ct) ?? "Your technician";

            var title = to == BookingStatus.InProgress ? "Repair In Progress" : "Repair Completed";
            var msg = to == BookingStatus.InProgress
                ? $"{techName} has started working on your repair '{info.Title}'."
                : $"{techName} marked your repair '{info.Title}' as completed.";
            await notificationService.CreateNotificationAsync(info.ClientUserId, title, msg, $"/Dashboard?panel=personal#request-{id}", ct);
        }

        return NoContent();
    }
}
