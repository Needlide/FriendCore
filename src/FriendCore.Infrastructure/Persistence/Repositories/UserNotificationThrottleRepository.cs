using FriendCore.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace FriendCore.Infrastructure.Persistence.Repositories;

public class UserNotificationThrottleRepository(AppDbContext context) : IUserNotificationThrottleRepository
{ 
    public async Task<bool> TryClaimAsync(Ulid userId, string kind, DateTimeOffset now, TimeSpan cooldown,
        CancellationToken cancellationToken = default)
    {
        var cutoff = now - cooldown;
        var userIdText = userId.ToString();

        var affected = await context.Database
            .ExecuteSqlInterpolatedAsync($"""
                                          INSERT INTO user_notification_throttles AS t (user_id, kind, last_sent_at)
                                          VALUES ({userIdText}, {kind}, {now})
                                          ON CONFLICT (user_id, kind) DO UPDATE
                                              SET last_sent_at = EXCLUDED.last_sent_at
                                                                         WHERE t.last_sent_at <= {cutoff};
                                          """, cancellationToken);

        return affected == 1;
    }
}