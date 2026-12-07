using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RepairConnect.Models.Enums;
using RepairConnect.Models.ViewModels;
using RepairConnect.Services;

namespace RepairConnect.Controllers;

[Route("api/technician-application")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TechnicianApplicationController(ITechnicianApplicationService applications) : ApiControllerBase
{
    [HttpGet]
    [Authorize(Roles = "Client")]
    [ProducesResponseType(typeof(TechnicianApplicationVm), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var result = await applications.GetAsync(CurrentUserId, cancellationToken);
        return ToActionResult(result);
    }

    [HttpPost]
    [AuditAction("TechnicianApplicationSubmitted", "TechnicianProfile")]
    [Authorize(Roles = "Client")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 11 * 1024 * 1024)]
    [ProducesResponseType(typeof(TechnicianApplicationVm), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(TechnicianApplicationVm), StatusCodes.Status200OK)]
    public async Task<IActionResult> Submit([FromForm] TechnicianApplicationRequest request, CancellationToken cancellationToken)
    {
        var result = await applications.SubmitAsync(CurrentUserId, request, cancellationToken);
        if (!result.Succeeded) return ToActionResult(result);
        return result.Data!.Created ? Created("/api/technician-application", result.Data.Application) : Ok(result.Data.Application);
    }

    public sealed record CategoryRequest(int[] CategoryIds);

    [HttpPost("categories")]
    [AuditAction("TechnicianCategoriesAdded", "TechnicianProfile")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> AddCategories(CategoryRequest request, CancellationToken ct) =>
        ToActionResult(await applications.AddCategoriesAsync(CurrentUserId, request.CategoryIds, ct));

    [HttpPost("photo")]
    [Authorize(Roles = "Client")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadPhoto(IFormFile photo, CancellationToken ct)
    {
        if (photo == null) return BadRequest(new { detail = "Select a profile photo to upload." });
        return ToActionResult(await applications.UpdatePhotoAsync(CurrentUserId, photo, ct));
    }

    public sealed record AvailabilityUpdateRequest(AvailabilityStatus Status);

    [HttpPut("availability")]
    [AuditAction("AvailabilityChanged", "TechnicianProfile")]
    [Authorize(Policy = "TechnicianOnly")]
    public async Task<IActionResult> UpdateAvailability([FromBody] AvailabilityUpdateRequest request, CancellationToken ct) =>
        ToActionResult(await applications.UpdateAvailabilityAsync(CurrentUserId, request.Status, ct));

    [HttpGet("documents/{id:int}")]
    public async Task<IActionResult> Document(int id, CancellationToken cancellationToken)
    {
        var result = await applications.GetDocumentAsync(id, CurrentUserId, User.IsInRole("Admin"), cancellationToken);
        if (!result.Succeeded) return ToActionResult(result);
        Response.Headers.XContentTypeOptions = "nosniff";
        var document = result.Data!;
        return File(document.Content, document.ContentType, document.FileName);
    }
}
