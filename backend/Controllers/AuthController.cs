using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Notification;
using backend.Services.Session;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles auth API requests, validation, session security, and responses.
public class AuthController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly INotificationService? _notificationService;
    private readonly ISessionManagerService _sessionManager;
    private readonly IAntiforgery _antiforgery;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        DBAccess dba,
        ISessionManagerService sessionManager,
        IAntiforgery antiforgery,
        ILogger<AuthController> logger,
        INotificationService? notificationService = null)
    {
        _dba = dba;
        _sessionManager = sessionManager;
        _antiforgery = antiforgery;
        _logger = logger;
        _notificationService = notificationService;
    }

    // ─────────────────────────────────────────────
    // POST api/Auth/login
    // ─────────────────────────────────────────────
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (request == null ||
            string.IsNullOrWhiteSpace(request.Username) ||
            string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Invalid login request." });

        try
        {
            var userName = request.Username.Trim();

            // Get user login details via stored procedure
            var sp = "[dbo].[getUserLoginDetails]";
            SqlParameter[] parameters =
            {
                new("@UserName", SqlDbType.NVarChar) { Value = userName }
            };

            var dt = _dba.GetData(sp, parameters);

            if (dt == null || dt.Rows.Count == 0)
                return Unauthorized(new { message = "Invalid UserID or Password." });

            var row = dt.Rows[0];

            // Check lock status
            var isLockedOut = row["IsLockedOut"] != DBNull.Value && Convert.ToBoolean(row["IsLockedOut"]);
            var isLockedPermanently = row["IsLockedPermanently"] != DBNull.Value &&
                                      Convert.ToBoolean(row["IsLockedPermanently"]);

            if (isLockedOut || isLockedPermanently)
                return Unauthorized(new { message = row["LoginMessage"]?.ToString() ?? "Account is locked." });

            // Verify password (BCrypt = type 2)
            var storedHash = row["PasswordHash"]?.ToString();
            if (string.IsNullOrWhiteSpace(storedHash))
                return Unauthorized(new { message = "Invalid UserID or Password." });

            var isValidPassword = CryptoHelper.PasswordVerify(request.Password, storedHash, 3);

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = Request.Headers.UserAgent.ToString();
            if (userAgent.Length > 255) userAgent = userAgent[..255];

            if (!isValidPassword)
            {
                // Register failed attempt with audit metadata
                var failSp = "[dbo].[RegisterFailedLoginAttempt]";
                SqlParameter[] failParams =
                {
                    new("@UserName", SqlDbType.NVarChar) { Value = userName },
                    new("@MaxFailedAttempts", SqlDbType.Int) { Value = 5 },
                    new("@IPAddress", SqlDbType.VarChar) { Value = (object?)ipAddress ?? DBNull.Value },
                    new("@UserAgent", SqlDbType.NVarChar) { Value = (object?)userAgent ?? DBNull.Value }
                };
                await _dba.ExecuteCommandAsync(failSp, failParams);

                // Re-read to check if now locked
                var retryDt = _dba.GetData(sp, new[]
                {
                    new SqlParameter("@UserName", SqlDbType.NVarChar) { Value = userName }
                });

                if (retryDt != null && retryDt.Rows.Count > 0)
                {
                    var nowLocked = retryDt.Rows[0]["IsLockedOut"] != DBNull.Value &&
                                    Convert.ToBoolean(retryDt.Rows[0]["IsLockedOut"]);
                    var failedCount = retryDt.Rows[0]["FailedLoginAttemptCount"] != DBNull.Value
                        ? Convert.ToInt32(retryDt.Rows[0]["FailedLoginAttemptCount"])
                        : 0;

                    if (nowLocked)
                    {
                        if (_notificationService != null)
                        {
                            var targetLoginId = retryDt.Rows[0]["LoginID"]?.ToString();
                            if (!string.IsNullOrWhiteSpace(targetLoginId))
                            {
                                _ = _notificationService.QueueOutboxEventAsync(
                                    "ACCOUNT_LOCKED",
                                    "Security",
                                    targetLoginId,
                                    new Dictionary<string, object?>
                                    {
                                        ["TargetLoginID"] = targetLoginId,
                                        ["UserName"] = userName,
                                        ["Reason"] = "User ID locked due to too many failed login attempts."
                                    },
                                    $"ACCOUNT_LOCKED:{targetLoginId}:{DateTime.UtcNow:yyyyMMddHHmmss}");
                            }
                        }
                        return Unauthorized(new { message = "User ID is locked due to too many failed login attempts." });
                    }

                    return Unauthorized(new { message = "Invalid UserID or Password.", failedAttempts = failedCount });
                }

                return Unauthorized(new { message = "Invalid UserID or Password." });
            }

            // Successful login — reset failed attempts with audit metadata
            var resetSp = "[dbo].[ResetFailedLoginAttempt]";
            SqlParameter[] resetParams =
            {
                new("@UserName", SqlDbType.NVarChar) { Value = userName },
                new("@IPAddress", SqlDbType.VarChar) { Value = (object?)ipAddress ?? DBNull.Value },
                new("@UserAgent", SqlDbType.NVarChar) { Value = (object?)userAgent ?? DBNull.Value }
            };
            await _dba.ExecuteCommandAsync(resetSp, resetParams);

            var loginId   = row["LoginID"]?.ToString() ?? "";
            var userCode  = row["UserName"]?.ToString() ?? "";
            var fullName  = row["FullName"]?.ToString() ?? "";
            var displayName = row["DisplayName"]?.ToString() ?? "";
            var isPwdChanged = row["isPwdChanged"] != DBNull.Value
                ? Convert.ToInt16(row["isPwdChanged"])
                : (short)0;
            var userRole = row.Table.Columns.Contains("UserRole") && row["UserRole"] != DBNull.Value
                ? row["UserRole"]?.ToString() ?? "User"
                : "User";

            // ─────────────────────────────────────────────────────────────
            // SESSION FIXATION DEFENSE:
            // 1. Wipe pre-login session state completely.
            // 2. Sign out any existing principal.
            // 3. Issue a fresh cryptographically random tracked session.
            // 4. Sign in with validated ClaimsPrincipal into secure cookie.
            // ─────────────────────────────────────────────────────────────
            HttpContext.Session.Clear();
            await HttpContext.SignOutAsync("CompanyCookie");

            var (rawToken, tokenHash, sessionMeta) = await _sessionManager.CreateSessionAsync(
                loginId,
                idleMinutes: 30,
                absoluteHours: 8,
                ipAddress: ipAddress,
                userAgent: userAgent,
                authMethod: "Password"
            );

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, loginId),
                new(ClaimTypes.Name, userCode),
                new(ClaimTypes.Role, string.IsNullOrWhiteSpace(userRole) ? "User" : userRole),
                new("SessionToken", rawToken),
                new("SecurityStamp", sessionMeta.SecurityStamp),
                new("AuthTimestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString()),
                new("AuthMethod", "Password")
            };

            var claimsIdentity = new ClaimsIdentity(claims, "CompanyCookie");
            var principal = new ClaimsPrincipal(claimsIdentity);
            var authProperties = new AuthenticationProperties
            {
                IsPersistent = false,
                IssuedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
            };

            await HttpContext.SignInAsync("CompanyCookie", principal, authProperties);
            HttpContext.User = principal;

            // Start cryptographically bound browser session (.GroupProject.Bind)
            var sessionGen = await SessionGuard.StartAsync(HttpContext, _sessionManager, tokenHash, authProperties.ExpiresUtc);

            // Generate CSRF token bound directly to the authenticated principal
            var csrfTokens = _antiforgery.GetAndStoreTokens(HttpContext);

            // Remove sensitive password hash column before returning
            if (dt.Columns.Contains("PasswordHash"))
                dt.Columns.Remove("PasswordHash");

            return Ok(new
            {
                message = "Login Successful",
                requirePasswordChange = isPwdChanged == 0,
                csrfToken = csrfTokens.RequestToken,
                sessionGeneration = sessionGen,
                user = APIHelper.ConvertAnonymousType(dt)
            });
        }
        catch (Exception ex)
        {
            var (statusCode, response) = APIHelper.SanitizeException(ex, _logger, "Auth.Login");
            return StatusCode(statusCode, response);
        }
    }

    // ─────────────────────────────────────────────
    // GET api/Auth/csrf-token
    // ─────────────────────────────────────────────
    [HttpGet("csrf-token")]
    public IActionResult GetCsrfToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new
        {
            csrfToken = tokens.RequestToken,
            headerName = "X-CSRF-TOKEN"
        });
    }

    // ─────────────────────────────────────────────
    // POST api/Auth/reauthenticate
    // ─────────────────────────────────────────────
    [HttpPost("reauthenticate")]
    public async Task<IActionResult> Reauthenticate([FromBody] ReauthenticateRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Password is required for reauthentication." });

        if (!APIHelper.TryGetAuthenticatedUserId(HttpContext, out var loginId))
            return Unauthorized(new { message = "Authentication required." });

        try
        {
            var sp = "[dbo].[getUserLoginDetails]";
            var dt = _dba.GetData(sp, new[] { new SqlParameter("@UserName", SqlDbType.NVarChar) { Value = loginId } });

            if (dt == null || dt.Rows.Count == 0)
                return Unauthorized(new { message = "Authentication failed." });

            var row = dt.Rows[0];
            var storedHash = row["PasswordHash"]?.ToString();
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = Request.Headers.UserAgent.ToString();
            if (userAgent.Length > 255) userAgent = userAgent[..255];

            if (string.IsNullOrWhiteSpace(storedHash) || !CryptoHelper.PasswordVerify(request.Password, storedHash, 3))
            {
                // Register failed attempt and audit
                var failSp = "[dbo].[RegisterFailedLoginAttempt]";
                await _dba.ExecuteCommandAsync(failSp, new[]
                {
                    new SqlParameter("@UserName", SqlDbType.NVarChar) { Value = loginId },
                    new SqlParameter("@MaxFailedAttempts", SqlDbType.Int) { Value = 5 },
                    new SqlParameter("@IPAddress", SqlDbType.VarChar) { Value = (object?)ipAddress ?? DBNull.Value },
                    new SqlParameter("@UserAgent", SqlDbType.NVarChar) { Value = (object?)userAgent ?? DBNull.Value }
                });

                await _dba.ExecuteCommandAsync("[dbo].[usp_InsertAuditTrail]", new[]
                {
                    new SqlParameter("@TableName", SqlDbType.NVarChar, 100) { Value = "GP_UserSessions" },
                    new SqlParameter("@RecordId", SqlDbType.NVarChar, 100) { Value = loginId },
                    new SqlParameter("@ActionType", SqlDbType.VarChar, 50) { Value = "REAUTHENTICATION_FAILED" },
                    new SqlParameter("@Module", SqlDbType.NVarChar, 50) { Value = "Authentication" },
                    new SqlParameter("@Narration", SqlDbType.NVarChar, 1000) { Value = "Failed password confirmation during sensitive operation reauthentication." },
                    new SqlParameter("@UserId", SqlDbType.NVarChar, 100) { Value = loginId },
                    new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value },
                    new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255) { Value = (object?)userAgent ?? DBNull.Value }
                });

                return Unauthorized(new { success = false, message = "Invalid password." });
            }

            // Reset failed login attempt count
            await _dba.ExecuteCommandAsync("[dbo].[ResetFailedLoginAttempt]", new[]
            {
                new SqlParameter("@UserName", SqlDbType.NVarChar) { Value = loginId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar) { Value = (object?)ipAddress ?? DBNull.Value },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar) { Value = (object?)userAgent ?? DBNull.Value }
            });

            // Extract active session token and resolve server session metadata
            var rawToken = User.FindFirst("SessionToken")?.Value;
            var tokenHash = !string.IsNullOrWhiteSpace(rawToken)
                ? SessionSecurityHelper.ComputeSha256Hash(rawToken)
                : User.FindFirst("SessionTokenHash")?.Value;

            if (string.IsNullOrWhiteSpace(tokenHash))
                return Unauthorized(new { message = "Session token claim is missing." });

            var sessionMeta = await _sessionManager.GetSessionByTokenHashAsync(tokenHash);
            if (sessionMeta == null)
                return Unauthorized(new { message = "Server-side session is no longer active." });

            var remainingAbsolute = sessionMeta.AbsoluteExpiresDateUtc - DateTime.UtcNow;
            if (remainingAbsolute <= TimeSpan.Zero)
                return Unauthorized(new { message = "Session has reached its absolute lifetime. Please log in again." });

            // Create renewed claims list preserving absolute lifetime while updating AuthTimestamp
            var currentClaims = User.Claims.Where(c => c.Type != "AuthTimestamp").ToList();
            currentClaims.Add(new Claim("AuthTimestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString()));

            var renewedIdentity = new ClaimsIdentity(currentClaims, "CompanyCookie");
            var renewedPrincipal = new ClaimsPrincipal(renewedIdentity);

            var authProps = new AuthenticationProperties
            {
                IsPersistent = false,
                IssuedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.Add(remainingAbsolute)
            };

            await HttpContext.SignInAsync("CompanyCookie", renewedPrincipal, authProps);
            HttpContext.User = renewedPrincipal;

            // Renew session binding and rotate session generation
            var sessionGen = await SessionGuard.StartAsync(HttpContext, _sessionManager, tokenHash, authProps.ExpiresUtc);

            // Touch session and issue fresh CSRF token
            await _sessionManager.TouchSessionAsync(tokenHash);
            var freshCsrf = _antiforgery.GetAndStoreTokens(HttpContext);

            await _dba.ExecuteCommandAsync("[dbo].[usp_InsertAuditTrail]", new[]
            {
                new SqlParameter("@TableName", SqlDbType.NVarChar, 100) { Value = "GP_UserSessions" },
                new SqlParameter("@RecordId", SqlDbType.NVarChar, 100) { Value = loginId },
                new SqlParameter("@ActionType", SqlDbType.VarChar, 50) { Value = "REAUTHENTICATION_SUCCESS" },
                new SqlParameter("@Module", SqlDbType.NVarChar, 50) { Value = "Authentication" },
                new SqlParameter("@Narration", SqlDbType.NVarChar, 1000) { Value = "User successfully confirmed password for sensitive operations." },
                new SqlParameter("@UserId", SqlDbType.NVarChar, 100) { Value = loginId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255) { Value = (object?)userAgent ?? DBNull.Value }
            });

            return Ok(new
            {
                success = true,
                message = "Reauthentication successful.",
                csrfToken = freshCsrf.RequestToken,
                sessionGeneration = sessionGen
            });
        }
        catch (Exception ex)
        {
            var (statusCode, response) = APIHelper.SanitizeException(ex, _logger, "Auth.Reauthenticate");
            return StatusCode(statusCode, response);
        }
    }

    // ─────────────────────────────────────────────
    // GET api/Auth/WhoAmI
    // ─────────────────────────────────────────────
    [HttpGet("WhoAmI")]
    public async Task<IActionResult> WhoAmI()
    {
        try
        {
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            Response.Headers["Pragma"] = "no-cache";

            if (!APIHelper.TryGetAuthenticatedUserId(HttpContext, out var loginId))
                return Unauthorized(new { success = false, message = "User is not logged in." });

            const string sql = @"
                SELECT TOP 1
                    u.[UserName],
                    ISNULL(e.[DisplayName], ISNULL(u.[DisplayName], u.[FullName])) AS [DisplayName],
                    e.[EmployeeNumber],
                    ISNULL(ur.[RoleName], 'User') AS [RoleDisplayName],
                    d.[DepartmentName] AS [Department],
                    des.[DesignationName] AS [Designation],
                    ISNULL(u.[IsPwdChanged], 1) AS [IsPwdChanged]
                FROM [dbo].[GP_Users] u
                LEFT JOIN [dbo].[GP_Employees] e ON e.[LoginID] = u.[LoginID] AND e.[IsActive] = 1
                LEFT JOIN [dbo].[GP_RoleWiseUsers] ru ON ru.[UserID] = u.[LoginID] AND ru.[IsActive] = 1
                LEFT JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID] AND ur.[IsActive] = 1
                LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
                LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
                WHERE u.[LoginID] = @LoginID AND u.[IsActive] = 1
                ORDER BY
                    CASE
                        WHEN ur.[RoleName] = 'System Administrators' THEN 1
                        WHEN ur.[RoleName] IS NOT NULL AND ur.[RoleName] <> 'Standard User' THEN 2
                        ELSE 3
                    END,
                    ur.[RoleName] ASC;";

            var dt = _dba.GetDataByQuery(sql, new[]
            {
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId }
            });

            if (dt == null || dt.Rows.Count == 0)
            {
                return Unauthorized(new { success = false, message = "Authenticated user profile was not found or is inactive." });
            }

            var row = dt.Rows[0];
            var userName = row["UserName"] != DBNull.Value ? row["UserName"]?.ToString() ?? string.Empty : string.Empty;
            var displayName = row["DisplayName"] != DBNull.Value ? row["DisplayName"]?.ToString() ?? userName : userName;
            var employeeNumber = row["EmployeeNumber"] != DBNull.Value ? row["EmployeeNumber"]?.ToString() : null;
            var roleDisplayName = row["RoleDisplayName"] != DBNull.Value ? row["RoleDisplayName"]?.ToString() ?? "User" : "User";
            var department = row["Department"] != DBNull.Value ? row["Department"]?.ToString() : null;
            var designation = row["Designation"] != DBNull.Value ? row["Designation"]?.ToString() : null;
            var isPwdChanged = row["IsPwdChanged"] != DBNull.Value ? Convert.ToInt32(row["IsPwdChanged"]) : 1;
            var profileInitials = APIHelper.GetInitials(displayName);

            // Active roles collection
            var rolesList = new List<string>();
            const string rolesSql = @"
                SELECT DISTINCT ur.[RoleName]
                FROM [dbo].[GP_RoleWiseUsers] ru
                JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID] AND ur.[IsActive] = 1
                WHERE ru.[UserID] = @LoginID AND ru.[IsActive] = 1;";

            var dtRoles = _dba.GetDataByQuery(rolesSql, new[]
            {
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId }
            });

            if (dtRoles != null)
            {
                foreach (DataRow r in dtRoles.Rows)
                {
                    var rName = r["RoleName"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(rName) && !rolesList.Contains(rName))
                        rolesList.Add(rName);
                }
            }

            if (rolesList.Count == 0 && !string.IsNullOrWhiteSpace(roleDisplayName))
            {
                rolesList.Add(roleDisplayName);
            }

            // Approved access IDs
            var approvedAccessIds = new List<int>();
            const string accessSql = @"
                SELECT DISTINCT AccessID FROM (
                    SELECT usa.[AccessID]
                    FROM [dbo].[GP_UserSpecificAccess] usa
                    WHERE usa.[LoginID] = @LoginID AND usa.[IsActive] = 1
                    UNION
                    SELECT rma.[AccessID]
                    FROM [dbo].[GP_RoleWiseUsers] ru
                    JOIN [dbo].[RoleWiseMenuAccess] rma ON ru.[RoleID] = rma.[RoleID]
                    JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                    WHERE ru.[UserID] = @LoginID
                      AND ru.[IsActive] = 1
                      AND ur.[IsActive] = 1
                      AND rma.[IsActive] = 1
                      AND NOT EXISTS (
                          SELECT 1
                          FROM [dbo].[GP_UserSpecificAccess] usa2
                          WHERE usa2.[LoginID] = @LoginID
                            AND usa2.[AccessID] = rma.[AccessID]
                            AND usa2.[IsActive] = 0
                      )
                ) t
                WHERE AccessID IS NOT NULL;";

            try
            {
                var dtAccess = _dba.GetDataByQuery(accessSql, new[]
                {
                    new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId }
                });

                if (dtAccess != null)
                {
                    foreach (DataRow r in dtAccess.Rows)
                    {
                        if (r["AccessID"] != DBNull.Value && int.TryParse(r["AccessID"]?.ToString(), out var aid))
                        {
                            if (!approvedAccessIds.Contains(aid))
                                approvedAccessIds.Add(aid);
                        }
                    }
                }
            }
            catch
            {
                // Fallback to empty if schema variant in specific environment
            }

            // Resolve server session generation and authentication timestamp
            var rawToken = User.FindFirst("SessionToken")?.Value;
            var tokenHash = !string.IsNullOrWhiteSpace(rawToken)
                ? SessionSecurityHelper.ComputeSha256Hash(rawToken)
                : User.FindFirst("SessionTokenHash")?.Value;

            string sessionGeneration = string.Empty;
            long authTimestamp = 0;

            if (_sessionManager != null && !string.IsNullOrWhiteSpace(tokenHash))
            {
                var sessionMeta = await _sessionManager.GetSessionByTokenHashAsync(tokenHash);
                if (sessionMeta != null)
                {
                    sessionGeneration = sessionMeta.SessionGeneration ?? string.Empty;
                    authTimestamp = new DateTimeOffset(sessionMeta.CreatedDateUtc).ToUnixTimeSeconds();
                }
            }

            if (string.IsNullOrWhiteSpace(sessionGeneration))
            {
                sessionGeneration = User.FindFirst("SessionGeneration")?.Value ?? Guid.NewGuid().ToString("N");
            }

            if (authTimestamp == 0 && long.TryParse(User.FindFirst("AuthTimestamp")?.Value, out var claimTs))
            {
                authTimestamp = claimTs;
            }
            if (authTimestamp == 0)
            {
                authTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }

            return Ok(new
            {
                success = true,
                isAuthenticated = true,
                userId = userName,
                user = userName,
                userName,
                displayName,
                fullName = displayName,
                employeeNumber,
                roleDisplayName,
                roleName = roleDisplayName,
                roles = rolesList,
                approvedAccessIds,
                sessionGeneration,
                authenticationTimestamp = authTimestamp,
                department,
                designation,
                profileInitials,
                isPwdChanged
            });
        }
        catch (Exception ex)
        {
            var (statusCode, response) = APIHelper.SanitizeException(ex, _logger, "Auth.WhoAmI");
            return StatusCode(statusCode, response);
        }
    }

    // ─────────────────────────────────────────────
    // POST / GET api/Auth/GetMenuID
    // ─────────────────────────────────────────────
    [HttpPost("GetMenuID")]
    [HttpGet("GetMenuID")]
    public IActionResult GetMenuID([FromBody] GetMenuIDRequest? request = null, [FromQuery] string? menuId = null)
    {
        if (!APIHelper.TryGetAuthenticatedUserId(HttpContext, out var loginId))
            return Unauthorized(new { message = "User is not logged in." });

        try
        {
            var rawMenuId = request?.MenuID ?? menuId ?? "0";
            if (!int.TryParse(rawMenuId, out var targetMenuId))
                targetMenuId = 0;

            var sp = "[dbo].[GetMenuID]";
            var parameters = new[]
            {
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId },
                new SqlParameter("@MenuID",  SqlDbType.Int)           { Value = targetMenuId }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = new List<Dictionary<string, object?>>();

            if (dt != null)
            {
                foreach (DataRow row in dt.Rows)
                {
                    var item = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (DataColumn col in dt.Columns)
                    {
                        var colName = col.ColumnName.Replace(" ", "_");
                        item[colName] = row[col] == DBNull.Value ? null : row[col];
                    }
                    result.Add(item);
                }
            }

            return Ok(result);
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            var (statusCode, response) = APIHelper.SanitizeException(ex, _logger, "Auth.GetMenuID");
            return StatusCode(statusCode, response);
        }
    }

    // ─────────────────────────────────────────────
    // GET / POST api/Auth/isAuthenticated
    // ─────────────────────────────────────────────
    [HttpGet("isAuthenticated")]
    [HttpPost("isAuthenticated")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> IsAuthenticated()
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache";

        if (User?.Identity?.IsAuthenticated != true || !APIHelper.TryGetAuthenticatedUserId(HttpContext, out var loginId))
            return Unauthorized(new { message = "You are not authenticated." });

        var rawToken = User.FindFirst("SessionToken")?.Value;
        var tokenHash = !string.IsNullOrWhiteSpace(rawToken)
            ? SessionSecurityHelper.ComputeSha256Hash(rawToken)
            : User.FindFirst("SessionTokenHash")?.Value;

        if (string.IsNullOrWhiteSpace(tokenHash))
            return Unauthorized(new { message = "Session token claim is missing." });

        var validation = await _sessionManager.ValidateSessionAsync(tokenHash);
        if (!validation.IsValid)
            return Unauthorized(new { message = "Session is expired or invalid.", reason = validation.Reason });

        return Ok(new { message = "You are authenticated.", user = loginId });
    }

    // ─────────────────────────────────────────────
    // POST api/Auth/logout
    // ─────────────────────────────────────────────
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        try
        {
            var userCode = User.FindFirst(ClaimTypes.Name)?.Value;
            var rawToken = User.FindFirst("SessionToken")?.Value;
            var tokenHash = !string.IsNullOrWhiteSpace(rawToken)
                ? SessionSecurityHelper.ComputeSha256Hash(rawToken)
                : User.FindFirst("SessionTokenHash")?.Value;

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = Request.Headers.UserAgent.ToString();
            if (userAgent.Length > 255) userAgent = userAgent[..255];

            // 1. Revoke server-side session
            if (!string.IsNullOrWhiteSpace(tokenHash))
            {
                await _sessionManager.RevokeSessionAsync(tokenHash, userCode, "UserLogout");
            }

            // 2. Audit trail logout record
            if (!string.IsNullOrWhiteSpace(userCode))
            {
                var logoutSp = "[dbo].[RecordUserLogout]";
                SqlParameter[] logoutParams =
                {
                    new("@UserName", SqlDbType.NVarChar) { Value = userCode },
                    new("@IPAddress", SqlDbType.VarChar) { Value = (object?)ipAddress ?? DBNull.Value },
                    new("@UserAgent", SqlDbType.NVarChar) { Value = (object?)userAgent ?? DBNull.Value }
                };
                await _dba.ExecuteCommandAsync(logoutSp, logoutParams);
            }

            // 3. Clear session and cookie authentication
            await HttpContext.SignOutAsync("CompanyCookie");
            try
            {
                HttpContext.Session.Clear();
            }
            catch { }

            // 4. Delete client cookies
            SessionGuard.RevokeBinding(HttpContext);
            Response.Cookies.Delete("GroupProject.Auth", new CookieOptions { Path = "/" });
            Response.Cookies.Delete("__Host-GroupProject.Auth", new CookieOptions { Path = "/", Secure = true });
            Response.Cookies.Delete(".GroupProject.Session", new CookieOptions { Path = "/" });
            Response.Cookies.Delete("GroupProject.Antiforgery", new CookieOptions { Path = "/" });
            Response.Cookies.Delete("__Host-GroupProject.Antiforgery", new CookieOptions { Path = "/", Secure = true });

            Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            Response.Headers["Pragma"] = "no-cache";
            Response.Headers["Expires"] = "0";

            return Ok(new { message = "You have been signed out successfully." });
        }
        catch (Exception ex)
        {
            var (statusCode, response) = APIHelper.SanitizeException(ex, _logger, "Auth.Logout");
            return StatusCode(statusCode, response);
        }
    }

    // ─────────────────────────────────────────────
    // POST api/Auth/PasswordChange
    // ─────────────────────────────────────────────
    [HttpPost("PasswordChange")]
    public async Task<IActionResult> PasswordChange([FromBody] PasswordChangeRequest request)
    {
        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(HttpContext, out var actingId))
                return Unauthorized(new { message = "Authentication required." });

            var sessionUserCode = User.FindFirst(ClaimTypes.Name)?.Value
                               ?? HttpContext.Session.GetString("UserCode");

            if (string.IsNullOrWhiteSpace(sessionUserCode))
                return Unauthorized(new { message = "Session expired. Please login again." });

            if (request == null ||
                string.IsNullOrWhiteSpace(request.CurrentPassword) ||
                string.IsNullOrWhiteSpace(request.Password) ||
                string.IsNullOrWhiteSpace(request.ConfirmPassword))
                return BadRequest(new { message = "Current password, new password and confirmation are required." });

            var newPass = request.Password.Trim();
            var confirmPass = request.ConfirmPassword.Trim();

            if (!newPass.Equals(confirmPass))
                return BadRequest(new { message = "The new password and the confirmation password do not match." });

            if (!IsStrongPassword(newPass))
                return BadRequest(new { message = "Password must be 8+ characters with uppercase, lowercase, number, and special character." });

            // Get current user details
            var getUserSp = "[dbo].[getUserLoginDetails]";
            var dtUser = _dba.GetData(getUserSp, new[]
            {
                new SqlParameter("@UserName", SqlDbType.NVarChar) { Value = sessionUserCode }
            });

            if (dtUser == null || dtUser.Rows.Count == 0)
                return BadRequest(new { message = "User details not found." });

            var row = dtUser.Rows[0];
            var oldHash = row["PasswordHash"]?.ToString();

            if (string.IsNullOrWhiteSpace(oldHash))
                return BadRequest(new { message = "Existing password hash not found." });

            if (!CryptoHelper.PasswordVerify(request.CurrentPassword, oldHash, 3))
                return BadRequest(new { message = "Current password is incorrect." });

            if (CryptoHelper.PasswordVerify(newPass, oldHash, 3))
                return BadRequest(new { message = "New password should not equal the existing password." });

            var newHash = CryptoHelper.PasswordHash(newPass, 3);
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var userAgent = Request.Headers.UserAgent.ToString();
            if (userAgent.Length > 255) userAgent = userAgent[..255];

            var targetLoginId = row["LoginID"]?.ToString() ?? actingId;

            var changePasswordSp = "[dbo].[ChangeUserPassword]";
            SqlParameter[] changeParams =
            {
                new("@LoginID",         SqlDbType.NVarChar) { Value = targetLoginId },
                new("@NewPasswordHash", SqlDbType.NVarChar) { Value = newHash },
                new("@IsPwdChanged",   SqlDbType.SmallInt)  { Value = 1 },
                new("@ChangedByID",    SqlDbType.NVarChar)  { Value = actingId },
                new("@IPAddress",      SqlDbType.VarChar)   { Value = (object?)ipAddress ?? DBNull.Value },
                new("@UserAgent",      SqlDbType.NVarChar)  { Value = (object?)userAgent ?? DBNull.Value }
            };

            await _dba.ExecuteCommandAsync(changePasswordSp, changeParams);

            // Revoke all existing sessions and rotate security stamp!
            await _sessionManager.RevokeAllSessionsForUserAsync(targetLoginId, actingId, "PasswordChange", rotateSecurityStamp: true);

            // Issue brand-new session and authentication cookie for the current user session
            var (rawToken, tokenHash, sessionMeta) = await _sessionManager.CreateSessionAsync(
                targetLoginId,
                idleMinutes: 30,
                absoluteHours: 8,
                ipAddress: ipAddress,
                userAgent: userAgent,
                authMethod: "PasswordChange"
            );

            var userRole = row.Table.Columns.Contains("UserRole") && row["UserRole"] != DBNull.Value
                ? row["UserRole"]?.ToString() ?? "User"
                : "User";

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, targetLoginId),
                new(ClaimTypes.Name, sessionUserCode),
                new(ClaimTypes.Role, userRole),
                new("SessionToken", rawToken),
                new("SecurityStamp", sessionMeta.SecurityStamp),
                new("AuthTimestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString()),
                new("AuthMethod", "PasswordChange")
            };

            var claimsIdentity = new ClaimsIdentity(claims, "CompanyCookie");
            var principal = new ClaimsPrincipal(claimsIdentity);
            await HttpContext.SignInAsync("CompanyCookie", principal);
            HttpContext.User = principal;

            // Start cryptographically bound browser session (.GroupProject.Bind)
            var sessionGen = await SessionGuard.StartAsync(HttpContext, _sessionManager, tokenHash);

            var freshCsrf = _antiforgery.GetAndStoreTokens(HttpContext);

            if (_notificationService != null)
            {
                _ = _notificationService.QueueOutboxEventAsync(
                    "PASSWORD_CHANGED",
                    "Security",
                    targetLoginId,
                    new Dictionary<string, object?>
                    {
                        ["TargetLoginID"] = targetLoginId,
                        ["UserName"] = sessionUserCode
                    },
                    $"PASSWORD_CHANGED:{targetLoginId}:{DateTime.UtcNow:yyyyMMddHHmmss}");
            }

            try
            {
                HttpContext.Session.Remove("TempUserID");
                HttpContext.Session.Remove("TempLoginID");
                HttpContext.Session.Remove("TempBSPUserID");
                HttpContext.Session.SetString("UserID", sessionUserCode);
            }
            catch { }

            return Ok(new { message = "Password changed successfully.", csrfToken = freshCsrf.RequestToken, sessionGeneration = sessionGen });
        }
        catch (Exception ex)
        {
            var (statusCode, response) = APIHelper.SanitizeException(ex, _logger, "Auth.PasswordChange");
            return StatusCode(statusCode, response);
        }
    }

    // ─────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────
    private static bool IsStrongPassword(string password)
    {
        if (password.Length < 8) return false;
        if (!Regex.IsMatch(password, "[A-Z]")) return false;
        if (!Regex.IsMatch(password, "[a-z]")) return false;
        if (!Regex.IsMatch(password, "[0-9]")) return false;
        if (!Regex.IsMatch(password, "[!@#$%^&*()]")) return false;
        return true;
    }
}

public class ReauthenticateRequest
{
    public string? Password { get; set; }
}
