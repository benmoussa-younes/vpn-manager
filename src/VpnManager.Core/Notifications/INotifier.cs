namespace VpnManager.Core.Notifications;

public interface INotifier
{
    Task NotifyAsync(string title, string body, CancellationToken cancellationToken = default);
}
