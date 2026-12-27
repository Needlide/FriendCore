namespace FriendCore.Domain.Users;

/// <summary>
/// DB record storing the data about the last time email about registration was sent
/// </summary>
public sealed class UserNotificationThrottle
{
    private UserNotificationThrottle()
    {
    }
    
    public Ulid UserId { get; private set; }
    public string Kind { get; private set; } = null!;
    public DateTimeOffset LastSentAt { get; private set; }

    public static UserNotificationThrottle Create(Ulid  userId, string kind, DateTimeOffset lastSentAt)
    {
        return new UserNotificationThrottle
        {
            UserId =  userId,
            Kind =  kind,
            LastSentAt =  lastSentAt
        };
    }
}