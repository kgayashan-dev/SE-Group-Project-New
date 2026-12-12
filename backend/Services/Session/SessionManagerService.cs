using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using backend.HelperClasses;
using Microsoft.Extensions.Logging;

namespace backend.Services.Session;

/// <summary>
/// Authoritative server-side session management service.
/// Coordinates session creation, validation, touch throttling, revocation,
/// and automated maintenance expiration.
/// Validates directly against database state with zero positive caching,
/// guaranteeing real-time multi-instance revocation and strict consistency.
/// </summary>
public class SessionManagerService : ISessionManagerService
{
    private readonly DBAccess _dba;
    private readonly ILogger<SessionManagerService> _logger;

    public SessionManagerService(DBAccess dba, ILogger<SessionManagerService> logger)
    {
        _dba = dba;
        _logger = logger;
    }

    public async Task<(string RawToken, string TokenHash, SessionCreationResult Metadata)> CreateSessionAsync(
        string loginId,
        int idleMinutes = 30,
        int absoluteHours = 8,
        string? ipAddress = null,
        string? userAgent = null,
        string authMethod = "Password")
    {
        var rawToken = SessionSecurityHelper.GenerateSecureToken();
        var tokenHash = SessionSecurityHelper.ComputeSha256Hash(rawToken);

        if (userAgent != null && userAgent.Length > 255)
            userAgent = userAgent[..255];

        var parameters = new[]
        {
            new SqlParameter("@SessionTokenHash", SqlDbType.VarChar, 64) { Value = tokenHash },
            new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId },
            new SqlParameter("@IdleMinutes", SqlDbType.Int) { Value = idleMinutes },
            new SqlParameter("@AbsoluteHours", SqlDbType.Int) { Value = absoluteHours },
            new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value },
            new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255) { Value = (object?)userAgent ?? DBNull.Value },
            new SqlParameter("@AuthMethod", SqlDbType.NVarChar, 50) { Value = authMethod }
        };

        var dt = _dba.GetData("[dbo].[usp_CreateUserSession]", parameters);
        if (dt == null || dt.Rows.Count == 0)
        {
            _logger.LogError("Failed to create server-side session for LoginID: {LoginID}", loginId);
            throw new InvalidOperationException("Failed to issue server-side session.");
        }

        var row = dt.Rows[0];
        byte[]? bindingHash = null;
        if (row.Table.Columns.Contains("BindingTokenHash") && row["BindingTokenHash"] != DBNull.Value)
        {
            bindingHash = (byte[])row["BindingTokenHash"];
        }

        string? sessionGen = null;
        if (row.Table.Columns.Contains("SessionGeneration") && row["SessionGeneration"] != DBNull.Value)
        {
            sessionGen = row["SessionGeneration"]?.ToString();
        }

        var metadata = new SessionCreationResult(
            Convert.ToInt64(row["UserSessionID"]),
            row["LoginID"]?.ToString() ?? loginId,
            row["UserName"]?.ToString() ?? string.Empty,
            row["SecurityStamp"]?.ToString() ?? string.Empty,
            Convert.ToDateTime(row["CreatedDateUtc"]),
            Convert.ToDateTime(row["IdleExpiresDateUtc"]),
            Convert.ToDateTime(row["AbsoluteExpiresDateUtc"]),
            bindingHash,
            sessionGen
        );

        await Task.CompletedTask;
        return (rawToken, tokenHash, metadata);
    }

    public async Task<SessionValidationResult> ValidateSessionAsync(string tokenHash)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
            return new SessionValidationResult(false, "InvalidToken", null, null, null, null, null, null, null, null, null);

        var parameters = new[]
        {
            new SqlParameter("@SessionTokenHash", SqlDbType.VarChar, 64) { Value = tokenHash }
        };

        var dt = _dba.GetData("[dbo].[usp_ValidateUserSession]", parameters);
        if (dt == null || dt.Rows.Count == 0)
        {
            return new SessionValidationResult(false, "NotFound", null, null, null, null, null, null, null, null, null);
        }

        var row = dt.Rows[0];
        var isValid = Convert.ToInt32(row["IsValid"]) == 1;
        var reason = row["Reason"]?.ToString() ?? "Unknown";

        byte[]? bindingHash = null;
        if (row.Table.Columns.Contains("BindingTokenHash") && row["BindingTokenHash"] != DBNull.Value)
        {
            bindingHash = (byte[])row["BindingTokenHash"];
        }

        string? sessionGen = null;
        if (row.Table.Columns.Contains("SessionGeneration") && row["SessionGeneration"] != DBNull.Value)
        {
            sessionGen = row["SessionGeneration"]?.ToString();
        }

        var result = new SessionValidationResult(
            isValid,
            reason,
            row["LoginID"] != DBNull.Value ? row["LoginID"]?.ToString() : null,
            row["UserName"] != DBNull.Value ? row["UserName"]?.ToString() : null,
            row["UserRole"] != DBNull.Value ? row["UserRole"]?.ToString() : null,
            row["SecurityStamp"] != DBNull.Value ? row["SecurityStamp"]?.ToString() : null,
            row["CreatedDateUtc"] != DBNull.Value ? Convert.ToDateTime(row["CreatedDateUtc"]) : null,
            row["IdleExpiresDateUtc"] != DBNull.Value ? Convert.ToDateTime(row["IdleExpiresDateUtc"]) : null,
            row["AbsoluteExpiresDateUtc"] != DBNull.Value ? Convert.ToDateTime(row["AbsoluteExpiresDateUtc"]) : null,
            bindingHash,
            sessionGen
        );

        await Task.CompletedTask;
        return result;
    }

    public async Task<SessionCreationResult?> GetSessionByTokenHashAsync(string tokenHash)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
            return null;

        var parameters = new[]
        {
            new SqlParameter("@SessionTokenHash", SqlDbType.VarChar, 64) { Value = tokenHash }
        };

        var dt = _dba.GetData("[dbo].[usp_ValidateUserSession]", parameters);
        if (dt == null || dt.Rows.Count == 0)
            return null;

        var row = dt.Rows[0];
        if (Convert.ToInt32(row["IsValid"]) != 1)
            return null;

        byte[]? bindingHash = null;
        if (row.Table.Columns.Contains("BindingTokenHash") && row["BindingTokenHash"] != DBNull.Value)
        {
            bindingHash = (byte[])row["BindingTokenHash"];
        }

        string? sessionGen = null;
        if (row.Table.Columns.Contains("SessionGeneration") && row["SessionGeneration"] != DBNull.Value)
        {
            sessionGen = row["SessionGeneration"]?.ToString();
        }

        await Task.CompletedTask;
        return new SessionCreationResult(
            row.Table.Columns.Contains("UserSessionID") && row["UserSessionID"] != DBNull.Value ? Convert.ToInt64(row["UserSessionID"]) : 0,
            row["LoginID"]?.ToString() ?? string.Empty,
            row["UserName"]?.ToString() ?? string.Empty,
            row["SecurityStamp"]?.ToString() ?? string.Empty,
            Convert.ToDateTime(row["CreatedDateUtc"]),
            Convert.ToDateTime(row["IdleExpiresDateUtc"]),
            Convert.ToDateTime(row["AbsoluteExpiresDateUtc"]),
            bindingHash,
            sessionGen
        );
    }

    public async Task<string> UpdateSessionBindingAsync(string sessionTokenHash, byte[] bindingTokenHash, string? sessionGeneration = null)
    {
        if (string.IsNullOrWhiteSpace(sessionTokenHash))
            throw new ArgumentException("Session token hash is required.", nameof(sessionTokenHash));

        if (bindingTokenHash == null || bindingTokenHash.Length != 32)
            throw new ArgumentException("Valid 32-byte binding token hash is required.", nameof(bindingTokenHash));

        var parameters = new[]
        {
            new SqlParameter("@SessionTokenHash", SqlDbType.VarChar, 64) { Value = sessionTokenHash },
            new SqlParameter("@BindingTokenHash", SqlDbType.VarBinary, 32) { Value = bindingTokenHash },
            new SqlParameter("@SessionGeneration", SqlDbType.NVarChar, 64) { Value = (object?)sessionGeneration ?? DBNull.Value }
        };

        var dt = _dba.GetData("[dbo].[usp_UpdateSessionBinding]", parameters);
        string newGen = sessionGeneration ?? string.Empty;
        if (dt != null && dt.Rows.Count > 0)
        {
            newGen = dt.Rows[0]["SessionGeneration"]?.ToString() ?? newGen;
        }

        await Task.CompletedTask;
        return newGen;
    }

    public async Task TouchSessionAsync(string tokenHash, int idleMinutes = 30, int throttleSeconds = 60)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
            return;

        var parameters = new[]
        {
            new SqlParameter("@SessionTokenHash", SqlDbType.VarChar, 64) { Value = tokenHash },
            new SqlParameter("@IdleMinutes", SqlDbType.Int) { Value = idleMinutes },
            new SqlParameter("@ThrottleSeconds", SqlDbType.Int) { Value = throttleSeconds }
        };

        await _dba.ExecuteCommandAsync("[dbo].[usp_TouchUserSession]", parameters);
    }

    public async Task RevokeSessionAsync(string tokenHash, string? revokedBy = null, string reason = "UserLogout")
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
            return;

        var parameters = new[]
        {
            new SqlParameter("@SessionTokenHash", SqlDbType.VarChar, 64) { Value = tokenHash },
            new SqlParameter("@RevokedBy", SqlDbType.NVarChar, 50) { Value = (object?)revokedBy ?? DBNull.Value },
            new SqlParameter("@Reason", SqlDbType.NVarChar, 255) { Value = reason }
        };

        await _dba.ExecuteCommandAsync("[dbo].[usp_RevokeUserSession]", parameters);
    }

    public async Task RevokeAllSessionsForUserAsync(
        string loginId,
        string? revokedBy = null,
        string reason = "PasswordOrRoleChange",
        bool rotateSecurityStamp = true)
    {
        if (string.IsNullOrWhiteSpace(loginId))
            return;

        var parameters = new[]
        {
            new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId },
            new SqlParameter("@RevokedBy", SqlDbType.NVarChar, 50) { Value = (object?)revokedBy ?? DBNull.Value },
            new SqlParameter("@Reason", SqlDbType.NVarChar, 255) { Value = reason },
            new SqlParameter("@RotateSecurityStamp", SqlDbType.Bit) { Value = rotateSecurityStamp ? 1 : 0 }
        };

        await _dba.ExecuteCommandAsync("[dbo].[usp_RevokeAllUserSessions]", parameters);
    }

    public async Task<List<ActiveSessionDto>> ListActiveSessionsAsync(string? loginId = null)
    {
        var parameters = new[]
        {
            new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = (object?)loginId ?? DBNull.Value }
        };

        var dt = _dba.GetData("[dbo].[usp_ListActiveUserSessions]", parameters);
        var list = new List<ActiveSessionDto>();

        if (dt != null)
        {
            foreach (DataRow row in dt.Rows)
            {
                list.Add(new ActiveSessionDto(
                    Convert.ToInt64(row["UserSessionID"]),
                    row["LoginID"]?.ToString() ?? string.Empty,
                    row["UserName"]?.ToString() ?? string.Empty,
                    row["FullName"]?.ToString() ?? string.Empty,
                    row["UserRole"]?.ToString() ?? "User",
                    Convert.ToDateTime(row["CreatedDateUtc"]),
                    Convert.ToDateTime(row["LastActivityDateUtc"]),
                    Convert.ToDateTime(row["IdleExpiresDateUtc"]),
                    Convert.ToDateTime(row["AbsoluteExpiresDateUtc"]),
                    row["IPAddress"] != DBNull.Value ? row["IPAddress"]?.ToString() : null,
                    row["UserAgent"] != DBNull.Value ? row["UserAgent"]?.ToString() : null,
                    row["AuthenticationMethod"]?.ToString() ?? "Password"
                ));
            }
        }

        await Task.CompletedTask;
        return list;
    }

    public async Task<int> ExpireSessionsAsync()
    {
        var dt = _dba.GetData("[dbo].[usp_ExpireUserSessions]", Array.Empty<SqlParameter>());
        if (dt != null && dt.Rows.Count > 0)
        {
            return Convert.ToInt32(dt.Rows[0]["ExpiredSessionsCount"]);
        }
        await Task.CompletedTask;
        return 0;
    }
}
