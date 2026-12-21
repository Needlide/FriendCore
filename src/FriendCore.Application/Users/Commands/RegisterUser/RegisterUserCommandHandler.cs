using ErrorOr;
using FriendCore.Application.Common.Interfaces;
using FriendCore.Application.Users.Email;
using FriendCore.Domain.Users;
using MediatR;
using Microsoft.Extensions.Logging;

namespace FriendCore.Application.Users.Commands.RegisterUser;

internal sealed class RegisterUserCommandHandler(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IEmailHashService emailHashService,
    IDateTimeProvider dateTimeProvider,
    IEmailService emailService,
    ILogger<RegisterUserCommandHandler> logger)
    : IRequestHandler<RegisterUserCommand, ErrorOr<Success>>
{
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

        var existingUser = await userRepository.GetByEmailHashAsync(emailHash, cancellationToken);

        if (existingUser is not null)
        {
            try
            {
                await emailService.SendAsync(
                    EmailContentBuilder.AlreadyRegistered(email, existingUser.DisplayName),
                    cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Failed to send already-registered notice to {EmailHash}", emailHash);
            }

            return Result.Success;
        }

        var now = dateTimeProvider.UtcNow;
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

        var preferences = UserPreferences.CreateDefault(user.Id, now);

        await userRepository.AddAsync(user, preferences, cancellationToken);
        return Result.Success;
    }
}
