namespace FriendCore.Domain.Users;

public interface IUserNotificationThrottleRepository
{
    Task<bool> TryClaimAsync(Ulid userId, string kind, DateTimeOffset now, TimeSpan cooldown,
        CancellationToken cancellationToken = default);
}