using FriendCore.Application.Common.Interfaces;
using FriendCore.Application.Common.Options;
using FriendCore.Application.Users.Email;
using FriendCore.Domain.Users;
using FriendCore.Domain.Users.Events;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FriendCore.Application.Users.EventHandlers;

internal sealed class UserRegisteredEventHandler(
    IEmailVerificationTokenRepository tokenRepository,
    IEmailVerificationTokenHasher tokenHasher,
    IEmailQueue emailQueue,
    IDateTimeProvider dateTimeProvider,
    IOptions<EmailOptions> emailOptions,
    ILogger<UserRegisteredEventHandler> logger) : INotificationHandler<UserRegisteredEvent>
{
    public async Task Handle(UserRegisteredEvent notification, CancellationToken cancellationToken)
    {
        var options = emailOptions.Value;
        var now = dateTimeProvider.UtcNow;

        // Auto-verified registrations have nothing to confirm; sending a token would only
        // create dead rows and a link that is already useless.
        if (options.AutoVerifyNewUsers)
        {
            logger.LogInformation(
                "Skipping verification email for auto-verified user {UserId}", notification.UserId);
            return;
        }

        try
        {
            var rawToken = tokenHasher.GenerateToken();
            var tokenHash = tokenHasher.Hash(rawToken);
            var validity = TimeSpan.FromHours(options.VerificationTokenExpirationHours);

            await tokenRepository.RevokeActiveForUserAsync(notification.UserId, now, cancellationToken);

            var verificationToken = EmailVerificationToken.Create(
                notification.UserId,
                tokenHash,
                now,
                validity);

            await tokenRepository.AddAsync(verificationToken, cancellationToken);

            var verificationUrl = EmailContentBuilder.BuildVerificationUrl(options, rawToken);
            
            await emailQueue.EnqueueAsync(
                EmailContentBuilder.Welcome(notification.ContactEmail, notification.DisplayName, options),
                cancellationToken);

            await emailQueue.EnqueueAsync(
                EmailContentBuilder.Verification(
                    notification.ContactEmail,
                    notification.DisplayName,
                    verificationUrl,
                    options),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to send registration emails for user {UserId}",
                notification.UserId);
        }
    }
}