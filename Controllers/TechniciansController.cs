using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services;

namespace RepairConnect.Controllers;

[Route("api/technicians")]
public sealed class TechniciansController(
    RepairConnectDbContext db,
    ITechnicianPhotoStorage photoStorage,
    IConfiguration configuration) : ApiControllerBase
{
    [HttpGet("available")]
    [AllowAnonymous]
    public async Task<IActionResult> GetAvailable(
        [FromQuery] int[]? categoryIds = null,
        [FromQuery] DateOnly? date = null,
        [FromQuery] TimeOnly? time = null,
        CancellationToken ct = default)
    {
        var requestedCatIds = categoryIds?.Distinct().ToHashSet() ?? [];

        // Performance: the original version loaded every booking (with its request and review) of every
        // approved technician, in one big joined query, then filtered in memory. The optimized version
        // (default) filters categories in SQL, loads only open bookings and gets ratings with one GROUP BY.
        // "Performance:OptimizedTechnicianQuery" = false switches back to the original version so the
        // load test can measure both under the same conditions (see docs/PERFORMANCE.md).
        var useOptimizedQuery = configuration.GetValue("Performance:OptimizedTechnicianQuery", true);
        var candidates = useOptimizedQuery
            ? await LoadCandidatesOptimizedAsync(requestedCatIds, ct)
            : await LoadCandidatesOriginalAsync(requestedCatIds, ct);

        var targetDate = date?.ToDateTime(TimeOnly.MinValue).Date;

        var results = candidates
            .Select(candidate =>
            {
                var tp = candidate.Profile;
                var approvedCats = tp.Categories
                    .Where(c => c.ReviewStatus == null)
                    .OrderBy(c => c.Category.Name)
                    .ToList();

                var approvedCatIds = approvedCats.Select(c => c.CategoryId).ToHashSet();
                var matchingIds = requestedCatIds.Where(id => approvedCatIds.Contains(id)).ToList();

                var isCurrentlyWorking = candidate.Bookings.Any(b => b.Status == BookingStatus.InProgress);
                var activeOrPending = candidate.Bookings
                    .Where(b => b.Status is BookingStatus.Pending or BookingStatus.Accepted or BookingStatus.InProgress)
                    .ToList();

                bool hasSlotConflict = false;
                if (targetDate.HasValue)
                {
                    hasSlotConflict = activeOrPending.Any(b =>
                    {
                        var bookingDate = b.ScheduledDate?.Date ?? b.RepairRequest.PreferredDate?.ToDateTime(TimeOnly.MinValue).Date;
                        if (bookingDate != targetDate.Value) return false;

                        // If both the requested slot and existing booking have specific times, conflict within +/- 2 hours
                        if (time.HasValue && b.ScheduledDate.HasValue && b.ScheduledDate.Value.TimeOfDay != TimeSpan.Zero)
                        {
                            var bookingTime = TimeOnly.FromDateTime(b.ScheduledDate.Value);
                            var diffMinutes = Math.Abs((bookingTime.ToTimeSpan() - time.Value.ToTimeSpan()).TotalMinutes);
                            return diffMinutes < 120;
                        }

                        if (time.HasValue && !b.ScheduledDate.HasValue && b.RepairRequest.PreferredTime.HasValue)
                        {
                            var diffMinutes = Math.Abs((b.RepairRequest.PreferredTime.Value.ToTimeSpan() - time.Value.ToTimeSpan()).TotalMinutes);
                            return diffMinutes < 120;
                        }

                        return true;
                    });
                }

                var isAvailable = !isCurrentlyWorking
                    && tp.AvailabilityStatus == AvailabilityStatus.Available
                    && !hasSlotConflict;

                string availabilityNote;
                if (isCurrentlyWorking)
                {
                    availabilityNote = "Currently working on another repair";
                }
                else if (tp.AvailabilityStatus != AvailabilityStatus.Available)
                {
                    availabilityNote = $"Currently {tp.AvailabilityStatus}";
                }
                else if (hasSlotConflict && date.HasValue)
                {
                    availabilityNote = time.HasValue
                        ? $"Booked on {date.Value:dd MMM yyyy} around {time.Value:HH:mm}"
                        : $"Booked on {date.Value:dd MMM yyyy}";
                }
                else if (date.HasValue)
                {
                    availabilityNote = time.HasValue
                        ? $"Available on {date.Value:dd MMM yyyy} at {time.Value:HH:mm}"
                        : $"Available on {date.Value:dd MMM yyyy}";
                }
                else
                {
                    availabilityNote = "Available";
                }

                return new TechnicianOptionVm
                {
                    UserId = tp.UserId,
                    DisplayName = tp.User.DisplayName,
                    Location = tp.Address ?? tp.User.Address ?? "Location not listed",
                    ProfilePhotoUrl = string.IsNullOrEmpty(tp.ProfilePhoto) ? null : $"/api/technicians/{tp.UserId}/photo",
                    Specialization = tp.Specialization,
                    Bio = tp.Bio,
                    YearsOfExperience = tp.YearsOfExperience,
                    ApprovedCategories = approvedCats.Select(c => c.Category.Name).ToList(),
                    MatchingCategoryIds = matchingIds,
                    AvailabilityStatus = isCurrentlyWorking ? AvailabilityStatus.Busy : tp.AvailabilityStatus,
                    IsAvailableForSlot = isAvailable,
                    AvailabilityNote = availabilityNote,
                    AverageRating = candidate.ReviewCount > 0
                        ? Math.Round((double)candidate.RatingSum / candidate.ReviewCount, 1)
                        : null,
                    ReviewCount = candidate.ReviewCount
                };
            })
            .OrderByDescending(t => t.IsAvailableForSlot)
            .ThenByDescending(t => t.MatchingCategoryIds.Count)
            .ThenByDescending(t => t.AverageRating ?? 0)
            .ThenByDescending(t => t.YearsOfExperience)
            .ToList();

        return Ok(results);
    }

    // One technician plus the data needed to work out availability and rating.
    private sealed record TechnicianCandidate(
        TechnicianProfile Profile, IReadOnlyList<Booking> Bookings, int ReviewCount, int RatingSum);

    private IQueryable<TechnicianProfile> VisibleTechnicians()
    {
        var currentUserId = CurrentUserId;
        var query = db.TechnicianProfiles
            .AsNoTracking()
            .Where(tp => tp.Status == VerificationStatus.Approved && tp.User.Status == UserStatus.Active);
        if (currentUserId > 0)
        {
            query = query.Where(tp => tp.UserId != currentUserId);
        }
        // A fixed order makes results repeatable when technicians tie in the final sort.
        return query.OrderBy(tp => tp.UserId);
    }

    // BEFORE (baseline): every booking of every technician, joined with requests and reviews.
    private async Task<List<TechnicianCandidate>> LoadCandidatesOriginalAsync(HashSet<int> requestedCatIds, CancellationToken ct)
    {
        var profiles = await VisibleTechnicians()
            .Include(tp => tp.User)
            .Include(tp => tp.Categories).ThenInclude(tc => tc.Category)
            .Include(tp => tp.Bookings).ThenInclude(b => b.RepairRequest)
            .Include(tp => tp.Bookings).ThenInclude(b => b.Review)
            .ToListAsync(ct);

        return profiles
            .Where(tp =>
            {
                if (requestedCatIds.Count == 0) return true;
                var approvedIds = tp.Categories.Where(c => c.ReviewStatus == null).Select(c => c.CategoryId).ToHashSet();
                return requestedCatIds.Any(id => approvedIds.Contains(id));
            })
            .Select(tp =>
            {
                var ratings = tp.Bookings.Where(b => b.Review != null).Select(b => b.Review!.Rating).ToList();
                return new TechnicianCandidate(tp, tp.Bookings.ToList(), ratings.Count, ratings.Sum());
            })
            .ToList();
    }

    // AFTER (optimized): category filter runs in SQL, only open bookings are loaded,
    // separate small queries instead of one joined result, and ratings are counted by the database.
    private async Task<List<TechnicianCandidate>> LoadCandidatesOptimizedAsync(HashSet<int> requestedCatIds, CancellationToken ct)
    {
        var query = VisibleTechnicians();
        if (requestedCatIds.Count > 0)
        {
            var requested = requestedCatIds.ToArray();
            query = query.Where(tp => tp.Categories.Any(c => c.ReviewStatus == null && requested.Contains(c.CategoryId)));
        }

        var profiles = await query
            .Include(tp => tp.User)
            .Include(tp => tp.Categories).ThenInclude(tc => tc.Category)
            .Include(tp => tp.Bookings.Where(b =>
                    b.Status == BookingStatus.Pending ||
                    b.Status == BookingStatus.Accepted ||
                    b.Status == BookingStatus.InProgress))
                .ThenInclude(b => b.RepairRequest)
            .AsSplitQuery()
            .ToListAsync(ct);

        var technicianIds = profiles.Select(tp => tp.UserId).ToList();
        var ratings = await db.Reviews
            .AsNoTracking()
            .Where(r => technicianIds.Contains(r.Booking.TechnicianUserId))
            .GroupBy(r => r.Booking.TechnicianUserId)
            .Select(g => new { TechnicianUserId = g.Key, Count = g.Count(), Sum = g.Sum(r => r.Rating) })
            .ToDictionaryAsync(x => x.TechnicianUserId, ct);

        return profiles
            .Select(tp =>
            {
                ratings.TryGetValue(tp.UserId, out var rating);
                return new TechnicianCandidate(tp, tp.Bookings.ToList(), rating?.Count ?? 0, rating?.Sum ?? 0);
            })
            .ToList();
    }

    [HttpGet("{userId:int}/photo")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPhoto(int userId, CancellationToken ct)
    {
        var photoPath = await db.TechnicianProfiles.AsNoTracking()
            .Where(tp => tp.UserId == userId)
            .Select(tp => tp.ProfilePhoto)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrEmpty(photoPath))
            return NotFound();

        var stored = await photoStorage.OpenAsync(photoPath, ct);
        if (stored == null)
            return NotFound();

        Response.Headers.XContentTypeOptions = "nosniff";
        return File(stored.Content, stored.ContentType);
    }
}

