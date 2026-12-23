using FriendCore.Application.Common.Interfaces;
using FriendCore.Application.Common.Options;
using FriendCore.Application.Users.Commands.RegisterUser;
using FriendCore.Domain.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FriendCore.UnitTests.Users;

public class RegisterUserCommandHandlerTests
{
    private readonly IUserRepository _repository = Substitute.For<IUserRepository>();
    private readonly IUserNotificationThrottleRepository _throttleRepository =
        Substitute.For<IUserNotificationThrottleRepository>();
    private readonly IPasswordHasher _passwordHasher = Substitute.For<IPasswordHasher>();
    private readonly IEmailHashService _emailHashService = Substitute.For<IEmailHashService>();
    private readonly IDateTimeProvider _dateTimeProvider = Substitute.For<IDateTimeProvider>();
    private readonly IEmailService _emailService = Substitute.For<IEmailService>();
    private IOptions<EmailOptions> _emailOptions = Options.Create(new EmailOptions());
    private readonly ILogger<RegisterUserCommandHandler> _logger = NullLogger<RegisterUserCommandHandler>.Instance;

    public RegisterUserCommandHandlerTests()
    {
        _passwordHasher.Hash(Arg.Any<string>()).Returns("hashed");
        // Deterministic stand-in: the real HMAC mapping is covered by HmacEmailHashServiceTests.
        _emailHashService.Hash(Arg.Any<string>()).Returns(call => "hash:" + call.Arg<string>());
        _dateTimeProvider.UtcNow.Returns(new DateTimeOffset(2026, 6, 16, 9, 0, 0, TimeSpan.Zero));
        _throttleRepository
            .TryClaimAsync(
                Arg.Any<Ulid>(),
                Arg.Any<string>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>())
            .Returns(true);
    }

    private RegisterUserCommandHandler CreateHandler()
    {
        return new RegisterUserCommandHandler(
            _repository,
            _throttleRepository,
            _passwordHasher,
            _emailHashService,
            _dateTimeProvider,
            _emailService,
            _emailOptions,
            _logger);
    }

    [Fact]
    public async Task Handle_ReturnsConflict_WhenUsernameAlreadyExists()
    {
        _repository.ExistsByUsernameSlugAsync(User.ToUsernameSlug("taken"), Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await CreateHandler().Handle(
            new RegisterUserCommand("taken", "New User", "new@example.com", "password123"),
            CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(result.Errors, error => error.Code == "User.UsernameAlreadyInUse");
        // Username conflicts must short-circuit before the email lookup so the response cannot
        // reveal whether an email exists when paired with a taken username.
        await _repository.DidNotReceive().GetByEmailHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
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
        Assert.False(added.IsVerified);
    }

    [Fact]
    public async Task Handle_MarksUserVerified_WhenAutoVerifyEnabled()
    {
        _emailOptions = Options.Create(new EmailOptions { AutoVerifyNewUsers = true });
        User? added = null;
        await _repository.AddAsync(
            Arg.Do<User>(u => added = u), Arg.Any<UserPreferences>(), Arg.Any<CancellationToken>());

        var result = await CreateHandler().Handle(
            new RegisterUserCommand("alice", "Alice", "alice@example.com", "password123"),
            CancellationToken.None);

        Assert.False(result.IsError);
        Assert.True(added!.IsVerified);
    }

    [Fact]
    public async Task Handle_ExistingEmail_ReturnsSuccessAndSendsNotice_WithoutCreatingUser()
    {
        var existing = User.Register(
            "existing", "Existing User", "hash:taken@example.com",
            "taken@example.com", "hashed", _dateTimeProvider.UtcNow).Value;

        _repository.GetByEmailHashAsync("hash:taken@example.com", Arg.Any<CancellationToken>())
            .Returns(existing);

        var result = await CreateHandler().Handle(
            new RegisterUserCommand("newuser", "New User", "taken@example.com", "password123"),
            CancellationToken.None);

        Assert.False(result.IsError);
        await _repository.DidNotReceiveWithAnyArgs()
            .AddAsync(default!, default!, default);
        await _emailService.Received(1).SendAsync(
            Arg.Is<EmailMessage>(m =>
                m.To == "taken@example.com" &&
                m.Subject == "FriendCore registration attempt" &&
                m.HtmlBody.Contains("Existing User") &&
                !m.HtmlBody.Contains("New User")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ExistingEmail_StillReturnsSuccess_WhenNoticeEmailFails()
    {
        var existing = User.Register(
            "existing", "Existing User", "hash:taken@example.com",
            "taken@example.com", "hashed", _dateTimeProvider.UtcNow).Value;

        _repository.GetByEmailHashAsync("hash:taken@example.com", Arg.Any<CancellationToken>())
            .Returns(existing);
        _emailService
            .SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("email provider down")));

        var result = await CreateHandler().Handle(
            new RegisterUserCommand("newuser", "New User", "taken@example.com", "password123"),
            CancellationToken.None);

        Assert.False(result.IsError);
        await _repository.DidNotReceiveWithAnyArgs()
            .AddAsync(default!, default!, default);
    }
}
