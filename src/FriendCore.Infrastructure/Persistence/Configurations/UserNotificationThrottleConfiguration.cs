using FriendCore.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FriendCore.Infrastructure.Persistence.Configurations;

public class UserNotificationThrottleConfiguration : IEntityTypeConfiguration<UserNotificationThrottle>
{
    public void Configure(EntityTypeBuilder<UserNotificationThrottle> builder)
    {
        builder.ToTable("user_notification_throttles");
        
        builder.HasKey(t => new { t.UserId, t.Kind });
        
        builder.Property(unt => unt.UserId)
            .HasColumnName("user_id")
            .HasConversion(
                id => id.ToString(),
                value => Ulid.Parse(value));

        builder.Property(unt => unt.Kind)
            .HasColumnName("kind")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(unt => unt.LastSentAt)
            .HasColumnName("last_sent_at")
            .IsRequired();
        
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}