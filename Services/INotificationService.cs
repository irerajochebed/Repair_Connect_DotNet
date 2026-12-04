using RepairConnect.Models;

namespace RepairConnect.Services;

public interface INotificationService
{
    Task CreateNotificationAsync(int userId, string title, string message, string? link = null, CancellationToken cancellationToken = default);
    Task NotifyAdminsAsync(string title, string message, string? link = null, CancellationToken cancellationToken = default);
    Task<List<Notification>> GetUserNotificationsAsync(int userId, CancellationToken cancellationToken = default);
    Task<bool> MarkAsReadAsync(int notificationId, int userId, CancellationToken cancellationToken = default);
    Task MarkAllAsReadAsync(int userId, CancellationToken cancellationToken = default);
    Task<bool> DeleteNotificationAsync(int notificationId, int userId, CancellationToken cancellationToken = default);
}
