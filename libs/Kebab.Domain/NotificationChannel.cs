namespace Kebab.Domain;

public enum NotificationChannel
{
    Email,
    Sms,
    Slack,
}

public static class NotificationChannels
{
    public static string Label(this NotificationChannel channel) =>
        channel switch
        {
            NotificationChannel.Email => "Email",
            NotificationChannel.Sms => "Text message",
            NotificationChannel.Slack => "Slack",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };

    public static string Wire(this NotificationChannel channel) =>
        channel switch
        {
            NotificationChannel.Email => "email",
            NotificationChannel.Sms => "sms",
            NotificationChannel.Slack => "slack",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
}
