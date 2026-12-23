using ErrorOr;
using FriendCore.Application.Common.Interfaces;
using FriendCore.Application.Common.Options;
using FriendCore.Application.Users.Email;
using FriendCore.Domain.Users;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FriendCore.Application.Users.Commands.RegisterUser;

internal sealed class RegisterUserCommandHandler(
    IUserRepository userRepository,
    IUserNotificationThrottleRepository throttleRepository,
    IPasswordHasher passwordHasher,
    IEmailHashService emailHashService,
    IDateTimeProvider dateTimeProvider,
    IEmailService emailService,
    IOptions<EmailOptions> emailOptions,
    ILogger<RegisterUserCommandHandler> logger)
    : IRequestHandler<RegisterUserCommand, ErrorOr<Success>>
{
    private const string AlreadyRegisteredNoticeKind = "AlreadyRegistered";

    public async Task<ErrorOr<Success>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // Check username uniqueness first: the response must not depend on whether the email
        // exists, even when the request pairs an existing email with a taken username.
        var slug = User.ToUsernameSlug(request.Username);

        if (await userRepository.ExistsByUsernameSlugAsync(slug, cancellationToken))
            return UserErrors.UsernameAlreadyInUse;

        // The plaintext address lives only in this request: it is hashed for storage and
        // passed transiently for the verification send. Nothing below persists it.
        var email = User.NormalizeEmail(request.Email);
        var emailHash = emailHashService.Hash(email);
        
        var now = dateTimeProvider.UtcNow;

        var existingUser = await userRepository.GetByEmailHashAsync(emailHash, cancellationToken);

        if (existingUser is not null)
        {
            try
            {
                var cooldown = TimeSpan.FromHours(emailOptions.Value.AlreadyRegisteredNoticeCooldownHours);

                if (await throttleRepository.TryClaimAsync(
                        existingUser.Id, AlreadyRegisteredNoticeKind, now, cooldown, cancellationToken))
                {
                    await emailService.SendAsync(
                        EmailContentBuilder.AlreadyRegistered(email, existingUser.DisplayName),
                        cancellationToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Failed to send already-registered notice to {EmailHash}", emailHash);
            }

            return Result.Success;
        }
        
        var passwordHash = passwordHasher.Hash(request.Password);

        var userResult = User.Register(
            request.Username,
            request.DisplayName,
            emailHash,
            email,
            passwordHash,
            now);

        if (userResult.IsError)
            return userResult.Errors;

        var user = userResult.Value;

        // Preview/demo escape hatch: without a mail provider a new user can never complete
        // verification, so treat the account as verified from the start. Off by default.
        if (emailOptions.Value.AutoVerifyNewUsers)
            user.MarkEmailVerified(now);

        var preferences = UserPreferences.CreateDefault(user.Id, now);

        await userRepository.AddAsync(user, preferences, cancellationToken);
        return Result.Success;
    }
}
