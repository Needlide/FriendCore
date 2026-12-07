using FriendCore.Application.Common.Interfaces;
using FriendCore.Application.Common.Models;
using FriendCore.Application.Common.Options;
using FriendCore.Application.Users.Commands.RegisterUser;
using FriendCore.Domain.Users;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FriendCore.UnitTests.Users;

public class RegisterUserCommandHandlerTests
{
    private readonly IUserRepository _repository = Substitute.For<IUserRepository>();
    private readonly IPasswordHasher _passwordHasher = Substitute.For<IPasswordHasher>();
    private readonly IEmailHashService _emailHashService = Substitute.For<IEmailHashService>();
    private readonly IJwtTokenService _jwtTokenService = Substitute.For<IJwtTokenService>();
    private readonly IRefreshTokenService _refreshTokenService = Substitute.For<IRefreshTokenService>();
    private readonly IDateTimeProvider _dateTimeProvider = Substitute.For<IDateTimeProvider>();
    private readonly IEmailService _emailService = Substitute.For<IEmailService>();
    private readonly IEmailVerificationTokenHasher _tokenHasher = Substitute.For<IEmailVerificationTokenHasher>();
    private readonly IOptions<EmailOptions> _emailOptions = Substitute.For<IOptions<EmailOptions>>();
    private readonly IEmailVerificationTokenRepository _tokenRepository = Substitute.For<IEmailVerificationTokenRepository>();

    public RegisterUserCommandHandlerTests()
    {
        _passwordHasher.Hash(Arg.Any<string>()).Returns("hashed");
        // Deterministic stand-in: the real HMAC mapping is covered by HmacEmailHashServiceTests.
        _emailHashService.Hash(Arg.Any<string>()).Returns(call => "hash:" + call.Arg<string>());
        _jwtTokenService.GenerateAccessToken(Arg.Any<User>())
            .Returns(new AuthTokenResult("token", new DateTimeOffset(2026, 6, 16, 9, 0, 0, TimeSpan.Zero)));
        _refreshTokenService.IssueAsync(Arg.Any<Ulid>(), Arg.Any<CancellationToken>())
            .Returns(new IssuedRefreshToken("refresh", new DateTimeOffset(2026, 8, 16, 9, 0, 0, TimeSpan.Zero)));
        _dateTimeProvider.UtcNow.Returns(new DateTimeOffset(2026, 6, 16, 9, 0, 0, TimeSpan.Zero));
    }

    private RegisterUserCommandHandler CreateHandler()
    {
        return new(_repository, _passwordHasher, _emailHashService, _dateTimeProvider,
            _emailService, _tokenHasher, _emailOptions, _tokenRepository);
    }

    [Fact]
    public async Task Handle_ReturnsConflict_WhenEmailAlreadyExists()
    {
        _repository.ExistsByEmailHashAsync("hash:taken@example.com", Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await CreateHandler().Handle(
            new RegisterUserCommand("newuser", "New User", "taken@example.com", "password123"),
            CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(result.Errors, error => error.Code == "User.EmailAlreadyInUse");
    }

    [Fact]
    public async Task Handle_StoresHash_NeverPlaintext()
    {
        User? added = null;
        await _repository.AddAsync(
            Arg.Do<User>(u => added = u), Arg.Any<UserPreferences>(), Arg.Any<CancellationToken>());

        var result = await CreateHandler().Handle(
            new RegisterUserCommand("alice", "Alice", "alice@example.com", "password123"),
            CancellationToken.None);

        Assert.False(result.IsError);
        Assert.Equal(UserRole.User, added!.Role);
        Assert.Equal("hash:alice@example.com", added.EmailHash);
    }
}