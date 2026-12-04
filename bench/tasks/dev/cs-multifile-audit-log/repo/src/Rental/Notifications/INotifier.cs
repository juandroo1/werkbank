namespace Rental.Notifications;

/// <summary>Sends messages to customers, e.g. the receipt after a rental.</summary>
public interface INotifier
{
    void Send(string email, string subject, string body);
}

/// <summary>Collects messages instead of sending them; used in tests and the demo.</summary>
public sealed class OutboxNotifier : INotifier
{
    private readonly List<(string Email, string Subject, string Body)> _sent = [];

    public IReadOnlyList<(string Email, string Subject, string Body)> Sent => _sent;

    public void Send(string email, string subject, string body) => _sent.Add((email, subject, body));
}

/// <summary>Sends nothing.</summary>
public sealed class NullNotifier : INotifier
{
    public static NullNotifier Instance { get; } = new();

    public void Send(string email, string subject, string body)
    {
    }
}
