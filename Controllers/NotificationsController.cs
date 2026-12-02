using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RepairConnect.Services;

namespace RepairConnect.Controllers;

[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController(INotificationService notificationService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetNotifications(CancellationToken cancellationToken)
    {
        if (CurrentUserId <= 0)
        {
            return Unauthorized();
        }

        var notifications = await notificationService.GetUserNotificationsAsync(CurrentUserId, cancellationToken);
        return Ok(notifications);
    }

    [HttpPut("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id, CancellationToken cancellationToken)
    {
        if (CurrentUserId <= 0)
        {
            return Unauthorized();
        }

        var found = await notificationService.MarkAsReadAsync(id, CurrentUserId, cancellationToken);
        return found ? NoContent() : NotFound();
    }

    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken)
    {
        if (CurrentUserId <= 0)
        {
            return Unauthorized();
        }

        await notificationService.MarkAllAsReadAsync(CurrentUserId, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        if (CurrentUserId <= 0)
        {
            return Unauthorized();
        }

        var deleted = await notificationService.DeleteNotificationAsync(id, CurrentUserId, cancellationToken);
        return deleted ? NoContent() : NotFound();
    }
}
