using ErrorOr;
using FriendCore.Application.Common.Interfaces;
using FriendCore.Application.Common.Models;
using FriendCore.Application.Common.Options;
using FriendCore.Application.Users.Email;
using FriendCore.Domain.Users;
using MediatR;
using Microsoft.Extensions.Options;

namespace FriendCore.Application.Users.Commands.RegisterUser;

internal sealed class RegisterUserCommandHandler(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IEmailHashService emailHashService,
    IJwtTokenService jwtTokenService,
    IRefreshTokenService refreshTokenService,
    IOptions<EmailOptions> emailOptions,
    IDateTimeProvider dateTimeProvider,
    IEmailService emailService)
    : IRequestHandler<RegisterUserCommand, ErrorOr<AuthTokens>>
{
    public async Task<ErrorOr<AuthTokens>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // The plaintext address lives only in this request: it is hashed for storage and
        // passed transiently for the verification send. Nothing below persists it.
        var email = User.NormalizeEmail(request.Email);
        var emailHash = emailHashService.Hash(email);
        var slug = User.ToUsernameSlug(request.Username);

        if (await userRepository.ExistsByEmailHashAsync(emailHash, cancellationToken))
        {
            var existingUser = await userRepository.GetByEmailHashAsync(emailHash, cancellationToken);
            await emailService.SendAsync(EmailContentBuilder.AlreadyRegistered(email,
                    existingUser?.DisplayName ?? email), cancellationToken);
            return new ErrorOr<AuthTokens>();
        }

        if (await userRepository.ExistsByUsernameSlugAsync(slug, cancellationToken))
            return UserErrors.UsernameAlreadyInUse;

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

        // Preview/demo escape hatch: without a mail provider a new user can never complete
        // verification, so treat the account as verified from the start. Off by default.
        if (emailOptions.Value.AutoVerifyNewUsers)
            user.MarkEmailVerified(now);

        var preferences = UserPreferences.CreateDefault(user.Id, now);

        await userRepository.AddAsync(user, preferences, cancellationToken);

        var token = jwtTokenService.GenerateAccessToken(user);
        var refresh = await refreshTokenService.IssueAsync(user.Id, cancellationToken);

        var auth = new AuthResponse(
            token.AccessToken,
            token.ExpiresAt,
            user.Id.ToString(),
            user.Username,
            user.DisplayName,
            user.IsVerified);
        return new AuthTokens(auth, refresh.Token, refresh.ExpiresAt);
    }
}
