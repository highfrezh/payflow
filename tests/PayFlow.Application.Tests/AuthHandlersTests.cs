using PayFlow.Application.Auth;
using PayFlow.Application.Common;
using PayFlow.Application.Tests.Fakes;
using Xunit;

namespace PayFlow.Application.Tests;

public class AuthHandlersTests
{
    private readonly FakeIdentityService _identity = new();
    private readonly RegisterUserHandler _register;
    private readonly LoginHandler _login;

    public AuthHandlersTests()
    {
        _register = new RegisterUserHandler(_identity);
        _login = new LoginHandler(_identity, new FakeTokenService());
    }

    // ---------- registering ----------

    [Fact]
    public async Task Registering_creates_the_account()
    {
        var user = await _register.HandleAsync(new RegisterUserCommand("alice@example.com", "Str0ngPassword1"));

        Assert.Equal("alice@example.com", user.Email);
        Assert.False(user.Id == Guid.Empty);
    }

    [Fact]
    public async Task The_email_is_trimmed()
    {
        var user = await _register.HandleAsync(new RegisterUserCommand("  alice@example.com  ", "Str0ngPassword1"));

        Assert.Equal("alice@example.com", user.Email);
    }

    [Fact]
    public async Task A_blank_email_is_rejected()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _register.HandleAsync(new RegisterUserCommand("", "Str0ngPassword1")));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _register.HandleAsync(new RegisterUserCommand("   ", "Str0ngPassword1")));
    }

    [Fact]
    public async Task An_overlong_email_is_rejected()
    {
        var tooLong = new string('a', 250) + "@example.com";

        await Assert.ThrowsAsync<InvalidRequestException>(() => _register.HandleAsync(new RegisterUserCommand(tooLong, "Str0ngPassword1")));
    }

    [Fact]
    public async Task A_missing_password_is_rejected()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _register.HandleAsync(new RegisterUserCommand("alice@example.com", "")));
    }

    [Fact]
    public async Task Registering_the_same_email_twice_is_a_conflict()
    {
        await _register.HandleAsync(new RegisterUserCommand("alice@example.com", "Str0ngPassword1"));

        await Assert.ThrowsAsync<ConflictException>(() => _register.HandleAsync(new RegisterUserCommand("ALICE@example.com", "An0therPassword")));
    }

    // ---------- signing in ----------

    [Fact]
    public async Task Correct_credentials_return_a_token_and_its_expiry()
    {
        var user = await _register.HandleAsync(new RegisterUserCommand("alice@example.com", "Str0ngPassword1"));

        var result = await _login.HandleAsync(new LoginCommand("alice@example.com", "Str0ngPassword1"));

        Assert.Equal($"token-for-{user.Id}", result.AccessToken);
        Assert.Equal(FakeTokenService.Expiry, result.ExpiresAt);
    }

    [Fact]
    public async Task A_wrong_password_is_refused()
    {
        await _register.HandleAsync(new RegisterUserCommand("alice@example.com", "Str0ngPassword1"));

        await Assert.ThrowsAsync<AuthenticationFailedException>(() => _login.HandleAsync(new LoginCommand("alice@example.com", "WrongPassword1")));
    }

    [Fact]
    public async Task An_unknown_email_is_refused()
    {
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => _login.HandleAsync(new LoginCommand("nobody@example.com", "Str0ngPassword1")));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_give_the_same_message()
    {
        await _register.HandleAsync(new RegisterUserCommand("alice@example.com", "Str0ngPassword1"));

        var wrongPassword = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => _login.HandleAsync(new LoginCommand("alice@example.com", "WrongPassword1")));
        var unknownEmail = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => _login.HandleAsync(new LoginCommand("nobody@example.com", "Str0ngPassword1")));

        Assert.Equal(wrongPassword.Message, unknownEmail.Message); // an attacker learns nothing about which accounts exist
    }

    [Fact]
    public async Task Blank_credentials_are_refused()
    {
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => _login.HandleAsync(new LoginCommand("", "x")));
        await Assert.ThrowsAsync<AuthenticationFailedException>(() => _login.HandleAsync(new LoginCommand("alice@example.com", "")));
    }
}