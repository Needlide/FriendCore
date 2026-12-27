using System.Net;
using System.Net.Http.Json;
using FriendCore.Application.Common.Models;
using FriendCore.IntegrationTests.Infrastructure;

namespace FriendCore.IntegrationTests.Auth;

public class UserRegistrationFlowTests(FriendCoreApiFactory factory) : IClassFixture<FriendCoreApiFactory>
{
    private readonly AuthScenarios _scenarios = new(factory);

    [Fact]
    public async Task Register_WithValidPayload_PersistsHashedUser_DoesNotSignIn_AndSendsEmailsOnce()
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();
        var email = AuthScenarios.UniqueEmail();
        var username = AuthScenarios.NewUsername();

        var registered = await AuthScenarios.Register(client, email, username);

        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
        Assert.False(registered.Headers.Contains("Set-Cookie"));

        var body = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.False(string.IsNullOrWhiteSpace(body!.Message));

        await factory.WaitForEmailsAsync();
        
        var messages = factory.Emails.For(email).ToList();
        Assert.Equal(1, messages.Count(m => m.Subject == "Welcome to FriendCore"));
        Assert.Equal(1, messages.Count(m => m.Subject == "Verify your FriendCore email"));

        await _scenarios.AssertUser(email, user =>
        {
            // Only the HMAC of the address is stored — the plaintext must be nowhere.
            Assert.Equal(AuthScenarios.EmailHash(email), user.EmailHash);
            Assert.NotEqual(AuthScenarios.DefaultPassword, user.PasswordHash);
            Assert.Equal(username, user.Username);
            Assert.False(user.IsVerified);
        });
    }

    [Fact]
    public async Task Register_NormalizesEmailBeforeHashing()
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();
        var email = AuthScenarios.UniqueEmail();
        var mixedCase = email.ToUpperInvariant();

        var registered = await AuthScenarios.Register(client, mixedCase);
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);

        await _scenarios.AssertUser(email, user => Assert.Equal(AuthScenarios.EmailHash(email), user.EmailHash));
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_ReturnsSameNeutralResponse_AndSendsNotice()
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();
        var email = AuthScenarios.UniqueEmail();

        var first = await AuthScenarios.Register(client, email);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await AuthScenarios.Register(client, email);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        Assert.Equal(
            await first.Content.ReadAsStringAsync(),
            await second.Content.ReadAsStringAsync());

        // AssertUser uses SingleAsync, so this also proves no duplicate account was created.
        await _scenarios.AssertUser(email, _ => { });

        await factory.WaitForEmailsAsync();
        
        var messages = factory.Emails.For(email).ToList();
        Assert.Equal(1, messages.Count(m => m.Subject == "Welcome to FriendCore"));
        Assert.Equal(1, messages.Count(m => m.Subject == "Verify your FriendCore email"));
        Assert.Equal(1, messages.Count(m => m.Subject == "FriendCore registration attempt"));
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_TriggerNoticeThrottling_AndReclaimAfterCooldown()
    {
        var start = new DateTimeOffset(2026, 6, 16, 9, 0, 0, TimeSpan.Zero);
        factory.Clock.Set(start);

        try
        {
            var client = factory.CreateClient();
            var email = AuthScenarios.UniqueEmail();
            
            await AuthScenarios.Register(client, email);
            
            await AuthScenarios.Register(client, email);
            
            await AuthScenarios.Register(client, email);

            Assert.Equal(
                1,
                factory.Emails.For(email).Count(m => m.Subject == "FriendCore registration attempt"));
            
            factory.Clock.Set(start.AddHours(24).AddMinutes(-1));
            await AuthScenarios.Register(client, email);

            Assert.Equal(
                1,
                factory.Emails.For(email).Count(m => m.Subject == "FriendCore registration attempt"));
            
            factory.Clock.Set(start.AddHours(24));
            await AuthScenarios.Register(client, email);

            Assert.Equal(
                2,
                factory.Emails.For(email).Count(m => m.Subject == "FriendCore registration attempt"));
        }
        finally
        {
            factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Register_WithTakenUsername_ReturnsConflict_RegardlessOfWhetherEmailExists()
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();
        var existingEmail = AuthScenarios.UniqueEmail();
        var username = AuthScenarios.NewUsername();

        var first = await AuthScenarios.Register(client, existingEmail, username);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Vary only the email: both an unused address and an existing one must get the same
        // username-conflict response, otherwise the username check becomes an email oracle.
        var freshEmail = AuthScenarios.UniqueEmail();
        var freshEmailWithTakenUsername = await AuthScenarios.Register(client, freshEmail, username);
        var existingEmailWithTakenUsername = await AuthScenarios.Register(client, existingEmail, username);

        Assert.Equal(HttpStatusCode.Conflict, freshEmailWithTakenUsername.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, existingEmailWithTakenUsername.StatusCode);
        Assert.Equal(
            await freshEmailWithTakenUsername.Content.ReadAsStringAsync(),
            await existingEmailWithTakenUsername.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Register_WithDuplicateUsername_ReturnsConflict()
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();
        var username = AuthScenarios.NewUsername();

        var first = await AuthScenarios.Register(client, AuthScenarios.UniqueEmail(), username);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await AuthScenarios.Register(client, AuthScenarios.UniqueEmail(), username);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        var body = await second.Content.ReadAsStringAsync();
        Assert.Contains("User.UsernameAlreadyInUse", body);
    }

    [Theory]
    [InlineData("ab", "User.Username.TooShort")]
    [InlineData("not valid", "User.Username.InvalidFormat")]
    public async Task Register_WithInvalidUsername_ReturnsBadRequest(string username, string expectedCode)
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new
            {
                username,
                displayName = "Test User",
                email = AuthScenarios.UniqueEmail(),
                password = AuthScenarios.DefaultPassword
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(expectedCode, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("not-an-email", "password123", "User.Email.InvalidFormat")]
    [InlineData("valid@example.com", "short", "User.Password.TooShort")]
    public async Task Register_WithInvalidEmailOrPassword_ReturnsBadRequest(
        string email,
        string password,
        string expectedCode)
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new { username = AuthScenarios.NewUsername(), displayName = "Test User", email, password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(expectedCode, await response.Content.ReadAsStringAsync());
    }
}