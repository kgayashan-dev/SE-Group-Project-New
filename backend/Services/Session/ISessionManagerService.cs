using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace backend.Services.Session;

public record SessionCreationResult(
    long UserSessionID,
    string LoginID,
    string UserName,
    string SecurityStamp,
    DateTime CreatedDateUtc,
    DateTime IdleExpiresDateUtc,
    DateTime AbsoluteExpiresDateUtc,
    byte[]? BindingTokenHash = null,
    string? SessionGeneration = null
);

public record SessionValidationResult(
    bool IsValid,
    string Reason,
    string? LoginID,
    string? UserName,
    string? UserRole,
    string? SecurityStamp,
    DateTime? CreatedDateUtc,
    DateTime? IdleExpiresDateUtc,
    DateTime? AbsoluteExpiresDateUtc,
    byte[]? BindingTokenHash = null,
    string? SessionGeneration = null
);

public record ActiveSessionDto(
    long UserSessionID,
    string LoginID,
    string UserName,
    string FullName,
    string UserRole,
    DateTime CreatedDateUtc,
    DateTime LastActivityDateUtc,
    DateTime IdleExpiresDateUtc,
    DateTime AbsoluteExpiresDateUtc,
    string? IPAddress,
    string? UserAgent,
    string AuthenticationMethod
);

public interface ISessionManagerService
{
    /// <summary>
    /// Creates a new cryptographically tracked server-side session after successful credentials validation.
    /// Returns the raw session token (for the client cookie), its SHA-256 hash, and metadata.
    /// </summary>
    Task<(string RawToken, string TokenHash, SessionCreationResult Metadata)> CreateSessionAsync(
        string loginId,
        int idleMinutes = 30,
        int absoluteHours = 8,
        string? ipAddress = null,
        string? userAgent = null,
        string authMethod = "Password");

    /// <summary>
    /// Validates an active session token hash against server-side session storage,
    /// checking idle expiry, absolute expiry, security stamp, and account lockout/deactivation.
    /// </summary>
    Task<SessionValidationResult> ValidateSessionAsync(string tokenHash);

    /// <summary>
    /// Retrieves active session metadata by token hash without touching activity timestamp.
    /// </summary>
    Task<SessionCreationResult?> GetSessionByTokenHashAsync(string tokenHash);

    /// <summary>
    /// Updates the cryptographic binding token hash and rotates session generation for an active session.
    /// Returns the new session generation identifier.
    /// </summary>
    Task<string> UpdateSessionBindingAsync(
        string sessionTokenHash,
        byte[] bindingTokenHash,
        string? sessionGeneration = null);

    /// <summary>
    /// Safely updates last activity timestamp with throttling to prevent database write saturation.
    /// </summary>
    Task TouchSessionAsync(string tokenHash, int idleMinutes = 30, int throttleSeconds = 60);

    /// <summary>
    /// Explicitly revokes a single session by its token hash (e.g., user logout).
    /// </summary>
    Task RevokeSessionAsync(string tokenHash, string? revokedBy = null, string reason = "UserLogout");

    /// <summary>
    /// Revokes all active sessions for a user, optionally rotating the user's security stamp
    /// (e.g., password change, lockout, deactivation, or role modification).
    /// </summary>
    Task RevokeAllSessionsForUserAsync(
        string loginId,
        string? revokedBy = null,
        string reason = "PasswordOrRoleChange",
        bool rotateSecurityStamp = true);

    /// <summary>
    /// Lists active server-side sessions for authorized administrators.
    /// </summary>
    Task<List<ActiveSessionDto>> ListActiveSessionsAsync(string? loginId = null);

    /// <summary>
    /// Runs maintenance expiration for idle or absolute expired sessions.
    /// </summary>
    Task<int> ExpireSessionsAsync();
}
