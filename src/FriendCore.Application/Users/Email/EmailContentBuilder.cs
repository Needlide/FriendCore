using System.Net;
using FriendCore.Application.Common.Interfaces;
using FriendCore.Application.Common.Options;

namespace FriendCore.Application.Users.Email;

internal static class EmailContentBuilder
{
    public static EmailMessage Welcome(string to, string displayName, EmailOptions options)
    {
        return new EmailMessage(
            to,
            "Welcome to FriendCore",
            $"""
             <p>Hi {Encode(displayName)},</p>
             <p>Thanks for joining FriendCore. We are glad you are here.</p>
             <p>Please verify your email address so you can post and use all features.</p>
             <p>— The FriendCore team</p>
             """,
            $"Hi {displayName},\n\nThanks for joining FriendCore. Please verify your email to unlock posting.\n\n— The FriendCore team");
    }

    public static EmailMessage Verification(
        string to,
        string displayName,
        string verificationUrl,
        EmailOptions options)
    {
        return new EmailMessage(
            to,
            "Verify your FriendCore email",
            $"""
             <p>Hi {Encode(displayName)},</p>
             <p>Click the link below to verify your email address. This link expires in {options.VerificationTokenExpirationHours} hours.</p>
             <p><a href="{Encode(verificationUrl)}">Verify email</a></p>
             <p>If you did not create an account, you can ignore this email.</p>
             """,
            $"Hi {displayName},\n\nVerify your email: {verificationUrl}\n\nThis link expires in {options.VerificationTokenExpirationHours} hours.");
    }

    public static string BuildVerificationUrl(EmailOptions options, string rawToken)
    {
        var baseUrl = options.VerificationBaseUrl.TrimEnd('/');
        return $"{baseUrl}/verify-email?token={Uri.EscapeDataString(rawToken)}";
    }

    public static EmailMessage AlreadyRegistered(string to, string displayName)
    {
        return new EmailMessage(
            to,
            "FriendCore registration attempt",
            $"""
             <p>Hi {Encode(displayName)},</p>
             <p>Someone recently tried to create a new FriendCore account using this email address. 
             You already have a FriendCore account, so no changes were made.</p>
             <p>If this was you, you can simply log in to your existing account. If you don’t recognize this attempt, 
             you can safely ignore this email.</p>
             <p>— The FriendCore team</p>
             """,
            $"Hi {displayName},\n\nSomeone recently tried to create a new FriendCore account " +
            $"using this email address. You already have a FriendCore account, so no changes were made." +
            $"\n\nIf this was you, you can simply log in to your existing account. " +
            $"If you don't recognize this attempt, you can safely ignore this email.\n\n— The FriendCore team");
    }
    
    public static EmailMessage PasswordReset(
        string to,
        string displayName,
        string resetUrl,
        EmailOptions options)
    {
        return new EmailMessage(
            to,
            "Reset your FriendCore password",
            $"""
             <p>Hi {Encode(displayName)},</p>
             <p>Click the link below to set a new password. This link expires in {options.ResetTokenExpirationHours} hours.</p>
             <p><a href="{Encode(resetUrl)}">Reset password</a></p>
             <p>If you did not request this, you can ignore this email.</p>
             """,
            $"Hi {displayName},\n\nReset your password: {resetUrl}\n\nThis link expires in {options.ResetTokenExpirationHours} hours.");
    }

    public static string BuildResetUrl(EmailOptions options, string rawToken)
    {
        var baseUrl = options.ResetBaseUrl.TrimEnd('/');
        return $"{baseUrl}/reset-password?token={Uri.EscapeDataString(rawToken)}";
    }

    private static string Encode(string value)
    {
        return WebUtility.HtmlEncode(value);
    }
}