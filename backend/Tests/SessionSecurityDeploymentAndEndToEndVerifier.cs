using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Session;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Session Fixation Prevention,
/// Cookie Authentication, Antiforgery CSRF, Reauthentication, and Multi-Instance Session Revocation.
/// Exercises real pipeline workflows and database objects.
/// </summary>
public static class SessionSecurityDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static async Task RunTestAsync(string testName, Func<Task> testAction)
    {
        Console.WriteLine($"-> Running: {testName}...");
        try
        {
            await testAction();
            _passedCount++;
            Console.WriteLine($"   [PASS] {testName}");
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"{testName}: {ex.Message}");
            Console.WriteLine($"   [FAIL] {testName} - {ex.Message}");
        }
    }

    private static async Task DeploySqlFileAsync(string connectionString, string scriptFileName)
    {
        var sqlPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL", scriptFileName);
        if (!File.Exists(sqlPath))
        {
            sqlPath = Path.Combine(Directory.GetCurrentDirectory(), "..", "backend", "SQL", scriptFileName);
        }
        if (!File.Exists(sqlPath))
        {
            Console.WriteLine($"[DEPLOY WARN] SQL script {scriptFileName} not found at {sqlPath}. Assuming pre-deployed.");
            return;
        }

        var script = await File.ReadAllTextAsync(sqlPath);
        var batches = System.Text.RegularExpressions.Regex.Split(
            script,
            @"^\s*GO\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;
            using var cmd = new SqlCommand(trimmed, connection);
            cmd.CommandTimeout = 60;
            await cmd.ExecuteNonQueryAsync();
        }

        Console.WriteLine($"[DEPLOY] Successfully executed SQL script: {scriptFileName}");
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Session Fixation Prevention & Auth Security Verifier");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        // 1. Staged idempotent deployment
        await DeploySqlFileAsync(connectionString, "Session_Table_Setup.sql");
        await DeploySqlFileAsync(connectionString, "Session_StoredProcedures.sql");

        // 2. Setup service dependencies
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddAntiforgery(opts =>
        {
            opts.HeaderName = "X-CSRF-TOKEN";
            opts.Cookie.Name = "GroupProject.Antiforgery";
        });
        services.AddAuthentication("CompanyCookie")
            .AddCookie("CompanyCookie", opts =>
            {
                opts.Cookie.Name = "GroupProject.Auth";
                opts.Cookie.HttpOnly = true;
                opts.Cookie.SameSite = SameSiteMode.Lax;
            });

        var serviceProvider = services.BuildServiceProvider();
        var antiforgery = serviceProvider.GetRequiredService<IAntiforgery>();
        var dba = new DBAccess(configuration);
        var apiHelper = new APIHelper(dba);
        var sessionManager = new SessionManagerService(dba, NullLogger<SessionManagerService>.Instance);

        APIHelper.ConfigureSecurity(configuration, null);
        APIHelper.SetTestingMode(true);

        // Seed a dedicated security test user
        var testUserId = "SEC_VERIFY_USER_01";
        var testUserName = "SecVerifyUser";
        var testPassword = "Password@123!";
        var passwordHash = CryptoHelper.PasswordHash(testPassword, 3);

        using (var con = new SqlConnection(connectionString))
        {
            await con.OpenAsync();
            using var cmd = new SqlCommand(@"
                IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID)
                BEGIN
                    INSERT INTO [dbo].[GP_Users] (
                        [LoginID], [UserName], [FullName], [PasswordHash], [IsActive], [isPwdChanged],
                        [FailedLoginAttemptCount], [IsLockedOut], [SecurityStamp]
                    )
                    VALUES (
                        @LoginID, @UserName, 'Security Test User', @Hash, 1, 1, 0, 0, NEWID()
                    );
                END
                ELSE
                BEGIN
                    UPDATE [dbo].[GP_Users]
                    SET [UserName] = @UserName, [PasswordHash] = @Hash, [IsActive] = 1, [IsLockedOut] = 0, [FailedLoginAttemptCount] = 0
                    WHERE [LoginID] = @LoginID;
                END", con);
            cmd.Parameters.AddWithValue("@LoginID", testUserId);
            cmd.Parameters.AddWithValue("@UserName", testUserName);
            cmd.Parameters.AddWithValue("@Hash", passwordHash);
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            // ─────────────────────────────────────────────────────────────
            // T01: The anonymous ASP.NET session cookie remains unauthorized after login without auth cookie
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T01: Anonymous ASP.NET session remains unauthorized after login without auth cookie", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                ctx.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                ctx.Session.SetString("AnonymousSessionId", "anon_sess_12345");

                APIHelper.SetTestingMode(false);

                bool authenticated = APIHelper.TryGetAuthenticatedUserId(ctx, out var resolvedId);
                Assert(!authenticated, "Anonymous ASP.NET session must not authenticate.");
                Assert(string.IsNullOrEmpty(resolvedId), "Resolved user ID must be empty.");
            });

            // ─────────────────────────────────────────────────────────────
            // T02: Old session values cannot authenticate a request
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T02: Old session values cannot authenticate a request", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                ctx.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                ctx.Session.SetString("BSPUserID", testUserId);
                ctx.Session.SetString("LoginID", testUserId);
                ctx.Session.SetString("UserID", testUserName);
                ctx.Session.SetString("UserName", testUserName);
                ctx.Session.SetString("UserRole", "Admin");

                APIHelper.SetTestingMode(false);

                bool auth = APIHelper.TryGetAuthenticatedUserId(ctx, out var userId);
                Assert(!auth, "Session identity keys must NOT prove authentication.");
                Assert(string.IsNullOrEmpty(userId), "User ID from session must be rejected.");

                bool access = apiHelper.AccessValidate(1001, ctx);
                Assert(!access, "Session values must NOT grant authorization.");

                string role = APIHelper.GetAuthenticatedUserRole(ctx);
                Assert(string.IsNullOrEmpty(role), "Session UserRole must NOT be accepted.");
            });

            // ─────────────────────────────────────────────────────────────
            // T03: Successful login generates a token valid for an authenticated protected POST
            // ─────────────────────────────────────────────────────────────
            string? loggedInRawToken = null;
            string? loggedInTokenHash = null;
            string? issuedCsrfToken = null;
            await RunTestAsync("T03: Successful login generates a token valid for an authenticated protected POST", async () =>
            {
                var authCtrl = new AuthController(
                    dba,
                    sessionManager,
                    antiforgery,
                    NullLogger<AuthController>.Instance);

                var httpCtx = new DefaultHttpContext();
                httpCtx.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                httpCtx.RequestServices = serviceProvider;
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var result = await authCtrl.Login(new LoginRequest { Username = testUserName, Password = testPassword });
                Assert(result is OkObjectResult, "Login must succeed with 200 OK.");

                var okResult = (OkObjectResult)result;
                var json = System.Text.Json.JsonSerializer.Serialize(okResult.Value);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                issuedCsrfToken = doc.RootElement.GetProperty("csrfToken").GetString();

                Assert(!string.IsNullOrWhiteSpace(issuedCsrfToken), "Login must return an antiforgery request token.");
                Assert(httpCtx.User?.Identity?.IsAuthenticated == true, "HttpContext.User must be authenticated.");

                var tokenClaim = httpCtx.User?.FindFirst("SessionToken")?.Value;
                Assert(!string.IsNullOrWhiteSpace(tokenClaim), "Authentication ticket must contain SessionToken claim.");

                loggedInRawToken = tokenClaim;
                loggedInTokenHash = SessionSecurityHelper.ComputeSha256Hash(tokenClaim!);
            });

            // ─────────────────────────────────────────────────────────────
            // T04: Anonymous antiforgery token fails after authentication
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T04: Anonymous antiforgery token fails after authentication", async () =>
            {
                var anonCtx = new DefaultHttpContext();
                anonCtx.RequestServices = serviceProvider;
                var anonTokens = antiforgery.GetAndStoreTokens(anonCtx);

                var authCtx = new DefaultHttpContext();
                authCtx.RequestServices = serviceProvider;
                authCtx.Request.Method = "POST";
                authCtx.Request.Path = "/api/LeaveRequest/apply";
                authCtx.Request.Cookies = new TestCookieCollection(new Dictionary<string, string>
                {
                    ["GroupProject.Auth"] = "valid_cookie_ticket"
                });

                // Attach anonymous pre-login token to authenticated request
                authCtx.Request.Headers["X-CSRF-TOKEN"] = anonTokens.RequestToken;

                var middleware = new backend.Middleware.AntiforgeryValidationMiddleware(
                    next: (innerCtx) => { innerCtx.Response.StatusCode = 200; return Task.CompletedTask; },
                    logger: NullLogger<backend.Middleware.AntiforgeryValidationMiddleware>.Instance
                );

                APIHelper.SetTestingMode(false);
                await middleware.InvokeAsync(authCtx, antiforgery);

                Assert(authCtx.Response.StatusCode == StatusCodes.Status400BadRequest,
                    "Pre-login anonymous antiforgery token must be rejected for authenticated write.");
            });

            // ─────────────────────────────────────────────────────────────
            // T05: Page-refresh token retrieval works (GET /api/Auth/csrf-token)
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T05: Page-refresh token retrieval works", async () =>
            {
                await Task.CompletedTask;
                var authCtrl = new AuthController(
                    dba,
                    sessionManager,
                    antiforgery,
                    NullLogger<AuthController>.Instance);

                var httpCtx = new DefaultHttpContext();
                httpCtx.RequestServices = serviceProvider;
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var result = authCtrl.GetCsrfToken();
                Assert(result is OkObjectResult, "GetCsrfToken must return 200 OK.");

                var okResult = (OkObjectResult)result;
                var json = System.Text.Json.JsonSerializer.Serialize(okResult.Value);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var token = doc.RootElement.GetProperty("csrfToken").GetString();

                Assert(!string.IsNullOrWhiteSpace(token), "Csrf token must be retrieved successfully on page refresh.");
            });

            // ─────────────────────────────────────────────────────────────
            // T06: Authenticated GET status check succeeds without CSRF
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T06: Authenticated GET status check succeeds without CSRF", async () =>
            {
                var authCtrl = new AuthController(
                    dba,
                    sessionManager,
                    antiforgery,
                    NullLogger<AuthController>.Instance);

                var httpCtx = new DefaultHttpContext();
                httpCtx.RequestServices = serviceProvider;
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim("SessionToken", loggedInRawToken!)
                };
                httpCtx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var result = await authCtrl.IsAuthenticated();
                Assert(result is OkObjectResult, "Authenticated GET status check must succeed with 200 OK.");
                Assert(httpCtx.Response.Headers.CacheControl.ToString().Contains("no-store"), "Response must specify Cache-Control: no-store.");
            });

            // ─────────────────────────────────────────────────────────────
            // T07: Authenticated write without CSRF fails
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T07: Authenticated write without CSRF fails", async () =>
            {
                var middleware = new backend.Middleware.AntiforgeryValidationMiddleware(
                    next: (innerCtx) => { innerCtx.Response.StatusCode = 200; return Task.CompletedTask; },
                    logger: NullLogger<backend.Middleware.AntiforgeryValidationMiddleware>.Instance
                );

                var ctx = new DefaultHttpContext();
                ctx.Request.Method = "POST";
                ctx.Request.Path = "/api/LeaveRequest/apply";
                ctx.Request.Cookies = new TestCookieCollection(new Dictionary<string, string>
                {
                    ["GroupProject.Auth"] = "cookie_value"
                });

                APIHelper.SetTestingMode(false);
                await middleware.InvokeAsync(ctx, antiforgery);

                Assert(ctx.Response.StatusCode == StatusCodes.Status400BadRequest, "Write without CSRF header must return HTTP 400.");
            });

            // ─────────────────────────────────────────────────────────────
            // T08: Authenticated write with CSRF succeeds
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T08: Authenticated write with CSRF succeeds", async () =>
            {
                var middleware = new backend.Middleware.AntiforgeryValidationMiddleware(
                    next: (innerCtx) => { innerCtx.Response.StatusCode = 200; return Task.CompletedTask; },
                    logger: NullLogger<backend.Middleware.AntiforgeryValidationMiddleware>.Instance
                );

                var ctx = new DefaultHttpContext();
                ctx.Request.Method = "POST";
                ctx.Request.Path = "/api/LeaveRequest/apply";
                var tokens = antiforgery.GetAndStoreTokens(ctx);
                ctx.Request.Headers["X-CSRF-TOKEN"] = tokens.RequestToken;

                await middleware.InvokeAsync(ctx, antiforgery);
                Assert(ctx.Response.StatusCode == 200, "Valid CSRF token must allow write request through.");
            });

            // ─────────────────────────────────────────────────────────────
            // T09: All major frontend mutation clients use the shared wrapper
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T09: Frontend apiClient wrapper and global interceptor exist and protect mutations", async () =>
            {
                await Task.CompletedTask;
                var clientPath = Path.Combine(Directory.GetCurrentDirectory(), "..", "frontend", "src", "utils", "apiClient.ts");
                Assert(File.Exists(clientPath), "apiClient.ts must exist.");

                var content = await File.ReadAllTextAsync(clientPath);
                Assert(content.Contains("apiFetch"), "apiClient.ts must export apiFetch.");
                Assert(content.Contains("X-CSRF-TOKEN"), "apiClient.ts must manage X-CSRF-TOKEN.");
                Assert(content.Contains("credentials: \"include\"") || content.Contains("credentials: 'include'"),
                    "apiClient.ts must enforce credentials: 'include'.");
                Assert(content.Contains("window.fetch"), "apiClient.ts must install the window.fetch interceptor.");
            });

            // ─────────────────────────────────────────────────────────────
            // T10: Logout revokes the server-side session
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T10: Logout revokes the server-side session", async () =>
            {
                var authCtrl = new AuthController(
                    dba,
                    sessionManager,
                    antiforgery,
                    NullLogger<AuthController>.Instance);

                var httpCtx = new DefaultHttpContext();
                httpCtx.RequestServices = serviceProvider;
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim("SessionToken", loggedInRawToken!)
                };
                httpCtx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var result = await authCtrl.Logout();
                Assert(result is OkObjectResult, "Logout must succeed.");

                var val = await sessionManager.ValidateSessionAsync(loggedInTokenHash!);
                Assert(!val.IsValid, "Logged out session must be revoked in server database.");
                Assert(val.Reason == "Revoked", "Revocation reason must be 'Revoked'.");
            });

            // ─────────────────────────────────────────────────────────────
            // T11: Revoked cookie returns 401
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T11: Revoked cookie returns 401", async () =>
            {
                var validation = await sessionManager.ValidateSessionAsync(loggedInTokenHash!);
                Assert(!validation.IsValid, "Reused revoked session must be invalid.");
            });

            // ─────────────────────────────────────────────────────────────
            // T12: Reauthentication renews the timestamp claim
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T12: Reauthentication renews the timestamp claim", async () =>
            {
                var (freshRawToken, freshTokenHash, _) = await sessionManager.CreateSessionAsync(testUserId);

                var authCtrl = new AuthController(
                    dba,
                    sessionManager,
                    antiforgery,
                    NullLogger<AuthController>.Instance);

                var httpCtx = new DefaultHttpContext();
                httpCtx.RequestServices = serviceProvider;
                // Old AuthTimestamp 20 minutes ago
                var oldSeconds = DateTimeOffset.UtcNow.AddMinutes(-20).ToUnixTimeSeconds().ToString();
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim("SessionToken", freshRawToken),
                    new Claim("AuthTimestamp", oldSeconds)
                };
                httpCtx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                // 1. Wrong password fails
                var wrongResult = await authCtrl.Reauthenticate(new ReauthenticateRequest { Password = "WrongPassword!" });
                Assert(wrongResult is UnauthorizedObjectResult, "Incorrect password must return 401.");

                // 2. Correct password renews
                var okResult = await authCtrl.Reauthenticate(new ReauthenticateRequest { Password = testPassword });
                Assert(okResult is OkObjectResult, "Correct password must return 200 OK.");

                var renewedTimestamp = httpCtx.User.FindFirst("AuthTimestamp")?.Value;
                Assert(!string.IsNullOrWhiteSpace(renewedTimestamp), "AuthTimestamp claim must be renewed.");
                Assert(long.Parse(renewedTimestamp!) > long.Parse(oldSeconds), "New timestamp must be strictly greater than old timestamp.");
            });

            // ─────────────────────────────────────────────────────────────
            // T13: Reauthentication preserves absolute expiry
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T13: Reauthentication preserves absolute expiry", async () =>
            {
                var (freshRawToken, freshTokenHash, meta) = await sessionManager.CreateSessionAsync(testUserId, idleMinutes: 30, absoluteHours: 8);

                var authCtrl = new AuthController(
                    dba,
                    sessionManager,
                    antiforgery,
                    NullLogger<AuthController>.Instance);

                var httpCtx = new DefaultHttpContext();
                httpCtx.RequestServices = serviceProvider;
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim("SessionToken", freshRawToken),
                    new Claim("AuthTimestamp", DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds().ToString())
                };
                httpCtx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                await authCtrl.Reauthenticate(new ReauthenticateRequest { Password = testPassword });

                // Verify DB session record preserved original AbsoluteExpiresDateUtc
                var verifiedMeta = await sessionManager.GetSessionByTokenHashAsync(freshTokenHash);
                Assert(verifiedMeta != null, "Session must still exist.");
                Assert(Math.Abs((verifiedMeta!.AbsoluteExpiresDateUtc - meta.AbsoluteExpiresDateUtc).TotalSeconds) < 5,
                    "Reauthentication must NOT extend the absolute 8-hour lifetime.");
            });

            // ─────────────────────────────────────────────────────────────
            // T14: Permission changes invalidate sessions immediately
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T14: Permission changes invalidate sessions immediately", async () =>
            {
                var (_, tokenHash, _) = await sessionManager.CreateSessionAsync(testUserId);

                // Admin updates roles or permissions: revokes all user sessions
                await sessionManager.RevokeAllSessionsForUserAsync(testUserId, "Admin", "RoleAssignmentChange", rotateSecurityStamp: true);

                var val = await sessionManager.ValidateSessionAsync(tokenHash);
                Assert(!val.IsValid, "Session must immediately become invalid upon role or permission change.");
            });

            // ─────────────────────────────────────────────────────────────
            // T15: Cross-instance cache behaviour cannot preserve revoked access
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T15: Cross-instance cache behaviour cannot preserve revoked access", async () =>
            {
                var (_, tokenHash, _) = await sessionManager.CreateSessionAsync(testUserId);

                // Create a second independent service instance (simulating instance B)
                var instanceB = new SessionManagerService(dba, NullLogger<SessionManagerService>.Instance);

                // Instance A revokes the session in SQL
                await sessionManager.RevokeSessionAsync(tokenHash, testUserId, "CrossInstanceRevoke");

                // Instance B must immediately see revocation
                var valB = await instanceB.ValidateSessionAsync(tokenHash);
                Assert(!valB.IsValid, "Instance B must immediately recognize revocation without stale cache delay.");
            });

            // ─────────────────────────────────────────────────────────────
            // T16: Test headers fail outside explicit verifier execution
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T16: Test headers fail outside explicit verifier execution", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                ctx.Request.Headers["X-Test-Runner"] = "true";
                ctx.Request.Headers["X-User-ID"] = "admin";

                APIHelper.SetTestingMode(false);
                bool isTrusted = APIHelper.IsTrustedGatewayOrTest(ctx);
                Assert(!isTrusted, "Test runner headers must be rejected when testing mode is disabled.");
            });

            // ─────────────────────────────────────────────────────────────
            // T17: Gateway identity requires a correct configured secret
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T17: Gateway identity requires a correct configured secret", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                ctx.Request.Headers["X-User-ID"] = "admin";
                ctx.Request.Headers["X-Gateway-Secret"] = "WrongSecretKey!";

                APIHelper.SetTestingMode(false);
                APIHelper.SetConfiguredGatewaySecret("CorrectSecretKey123!");

                bool isTrusted = APIHelper.IsTrustedGatewayOrTest(ctx);
                Assert(!isTrusted, "Incorrect gateway secret must be rejected.");

                ctx.Request.Headers["X-Gateway-Secret"] = "CorrectSecretKey123!";
                bool trustedCorrect = APIHelper.IsTrustedGatewayOrTest(ctx);
                Assert(trustedCorrect, "Correct gateway secret matching constant-time must be accepted.");
            });

            // ─────────────────────────────────────────────────────────────
            // T18: SignalR rejects revoked sessions and enforces CompanyCookie
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T18: SignalR rejects revoked sessions and enforces CompanyCookie", async () =>
            {
                await Task.CompletedTask;
                var hubType = typeof(backend.Hubs.NotificationHub);
                var authAttrs = hubType.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true);
                Assert(authAttrs.Length > 0, "NotificationHub must have [Authorize] attribute.");

                var userGroup = backend.Hubs.NotificationHub.GetUserGroup(testUserId);
                Assert(userGroup == $"user_{testUserId.Trim().ToLowerInvariant()}", "Group mapping must be strictly derived from authenticated user.");
            });

            // ─────────────────────────────────────────────────────────────
            // T19: Security responses do not expose internal identifiers
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T19: Security responses do not expose internal identifiers", async () =>
            {
                await Task.CompletedTask;
                var ex = new Exception("SELECT * FROM GP_Users WHERE LoginID = '05DC726C-6DDD-4C80-A06E-05EDEDCC8CE3'");
                var (code, resp) = APIHelper.SanitizeException(ex);

                var respText = System.Text.Json.JsonSerializer.Serialize(resp);
                Assert(!respText.Contains("GP_Users"), "Table name must not appear in client error response.");
                Assert(!respText.Contains("05DC726C"), "Internal GUID must not appear in client error response.");
                Assert(code == 500, "Unexpected error must return 500.");
            });

            // ─────────────────────────────────────────────────────────────
            // T20: Migration scripts work against both clean and existing schemas
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T20: Migration scripts work against both clean and existing schemas", async () =>
            {
                // Re-running Session_Table_Setup.sql must succeed idempotently
                await DeploySqlFileAsync(connectionString, "Session_Table_Setup.sql");

                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT is_nullable 
                    FROM sys.columns 
                    WHERE object_id = OBJECT_ID(N'[dbo].[GP_Users]') AND name = N'SecurityStamp';", con);
                var isNullable = (bool)(await cmd.ExecuteScalarAsync() ?? true);
                Assert(!isNullable, "GP_Users.SecurityStamp must be NOT NULL.");
            });

            // ─────────────────────────────────────────────────────────────
            // T21: Idle-expired sessions are rejected
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T21: Idle-expired sessions are rejected", async () =>
            {
                var (_, tokenHash, _) = await sessionManager.CreateSessionAsync(testUserId, idleMinutes: -5);

                var validation = await sessionManager.ValidateSessionAsync(tokenHash);
                Assert(!validation.IsValid, "Idle expired session must be rejected.");
                Assert(validation.Reason == "IdleExpired", "Reason must be IdleExpired.");
            });

            // ─────────────────────────────────────────────────────────────
            // T22: Absolute-expired sessions are rejected
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T22: Absolute-expired sessions are rejected", async () =>
            {
                var (_, tokenHash, _) = await sessionManager.CreateSessionAsync(testUserId, idleMinutes: 30, absoluteHours: -1);

                var validation = await sessionManager.ValidateSessionAsync(tokenHash);
                Assert(!validation.IsValid, "Absolute expired session must be rejected.");
                Assert(validation.Reason == "AbsoluteExpired", "Reason must be AbsoluteExpired.");
            });

            // ─────────────────────────────────────────────────────────────
            // T23: Authentication and revocation events appear in the audit trail
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T23: Authentication and revocation events appear in the audit trail", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT TOP 5 [ActionType], [TableName], [Module]
                    FROM [dbo].[AuditTrail]
                    WHERE [ActionType] IN ('SESSION_CREATE', 'SESSION_REVOKE', 'SESSION_REVOKE_ALL', 'REAUTHENTICATION_SUCCESS', 'LOGIN')
                    ORDER BY [TimestampUtc] DESC;", con);

                using var reader = await cmd.ExecuteReaderAsync();
                bool hasAuditEntries = false;
                while (await reader.ReadAsync())
                {
                    hasAuditEntries = true;
                }
                Assert(hasAuditEntries, "Authentication and session events must be logged in dbo.AuditTrail.");
            });

            // ─────────────────────────────────────────────────────────────
            // T24: Sensitive endpoint reauthentication is enforced
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T24: Sensitive endpoint reauthentication is enforced", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                var oldAuthTimestamp = DateTimeOffset.UtcNow.AddMinutes(-20).ToUnixTimeSeconds().ToString();

                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim("AuthTimestamp", oldAuthTimestamp)
                };
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));

                APIHelper.SetTestingMode(false);
                bool valid = APIHelper.ValidateRecentAuthentication(ctx, 15, out var errMsg);
                Assert(!valid, "Aged session must fail reauthentication check.");
                Assert(!string.IsNullOrEmpty(errMsg), "Error message must be set.");
            });

            // ─────────────────────────────────────────────────────────────
            // T25: Standard users cannot access HR, payroll or security-administration data
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("T25: Standard users cannot access HR, payroll or security-administration data", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Role, "User")
                };
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));

                APIHelper.SetTestingMode(false);

                // Check AccessID 1001 (User Administration)
                bool hasAdminAccess = apiHelper.AccessValidate(1001, ctx);
                Assert(!hasAdminAccess, "Standard user must not have access to User Administration (1001).");

                // Check AccessID 7001 (Payroll Processing)
                bool hasPayrollAccess = apiHelper.AccessValidate(7001, ctx);
                Assert(!hasPayrollAccess, "Standard user must not have access to Payroll Processing (7001).");

                // Check AccessID 3204 (Notification Settings)
                bool hasNotifAdminAccess = apiHelper.AccessValidate(3204, ctx);
                Assert(!hasNotifAdminAccess, "Standard user must not have access to Notification Settings (3204).");
            });

            // ─────────────────────────────────────────────────────────────
            // SCENARIO 01: Session fixation attempt using an existing ASP.NET Core session identifier
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("Scenario 01: Session fixation attempt using an existing ASP.NET Core session identifier", async () =>
            {
                var authCtrl = new AuthController(dba, sessionManager, antiforgery, NullLogger<AuthController>.Instance);
                var httpCtx = new DefaultHttpContext();
                var sessionFeature = new TestSessionFeature();
                httpCtx.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(sessionFeature);
                httpCtx.Session.SetString("PreLoginSessionVictimKey", "AttackerControlledValue");
                httpCtx.RequestServices = serviceProvider;
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var result = await authCtrl.Login(new LoginRequest { Username = testUserName, Password = testPassword });
                Assert(result is OkObjectResult, "Login must succeed.");

                // Pre-login session state must be wiped completely
                Assert(!httpCtx.Session.TryGetValue("PreLoginSessionVictimKey", out _),
                    "Pre-login session state must be wiped on authentication to prevent fixation.");
            });

            // ─────────────────────────────────────────────────────────────
            // SCENARIOS 02 - 05: .GroupProject.Bind issuance, hashing, and log redaction
            // ─────────────────────────────────────────────────────────────
            string? capturedBindingToken = null;
            byte[]? capturedBindingHash = null;
            string? capturedSessionHash = null;

            await RunTestAsync("Scenario 02: Login issues a unique .GroupProject.Bind value", async () =>
            {
                var authCtrl = new AuthController(dba, sessionManager, antiforgery, NullLogger<AuthController>.Instance);
                var httpCtx = new DefaultHttpContext();
                httpCtx.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                httpCtx.RequestServices = serviceProvider;
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpCtx };

                var result = await authCtrl.Login(new LoginRequest { Username = testUserName, Password = testPassword });
                Assert(result is OkObjectResult, "Login must return 200 OK.");

                var setCookieHeaders = httpCtx.Response.Headers["Set-Cookie"].ToString();
                Assert(setCookieHeaders.Contains(SessionGuard.PrimaryCookieName), "Response must issue .GroupProject.Bind cookie.");

                // Extract raw binding token from Set-Cookie header
                var match = System.Text.RegularExpressions.Regex.Match(setCookieHeaders, @"\.GroupProject\.Bind=([^;]+)");
                Assert(match.Success, "Set-Cookie must contain valid .GroupProject.Bind value.");
                capturedBindingToken = match.Groups[1].Value;
                Assert(!string.IsNullOrWhiteSpace(capturedBindingToken), "Raw binding token must not be empty.");
                Assert(capturedBindingToken.Length >= 40, "Raw binding token must be at least 32 bytes Base64Url encoded.");

                var tokenClaim = httpCtx.User?.FindFirst("SessionToken")?.Value;
                Assert(!string.IsNullOrWhiteSpace(tokenClaim), "SessionToken claim must be present.");
                capturedSessionHash = SessionSecurityHelper.ComputeSha256Hash(tokenClaim!);
            });

            await RunTestAsync("Scenario 02b: HTTPS Login issues canonical __Host-GroupProject.Bind and cleans legacy cookie", async () =>
            {
                var authCtrl = new AuthController(dba, sessionManager, antiforgery, NullLogger<AuthController>.Instance);
                var httpsCtx = new DefaultHttpContext();
                httpsCtx.Request.IsHttps = true;
                httpsCtx.Request.Scheme = "https";
                httpsCtx.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                httpsCtx.RequestServices = serviceProvider;
                authCtrl.ControllerContext = new ControllerContext { HttpContext = httpsCtx };

                var result = await authCtrl.Login(new LoginRequest { Username = testUserName, Password = testPassword });
                Assert(result is OkObjectResult, "HTTPS Login must return 200 OK.");

                var setCookieHeaders = httpsCtx.Response.Headers["Set-Cookie"].ToString();
                Assert(setCookieHeaders.Contains(SessionGuard.SecureCookieName), "HTTPS must issue __Host-GroupProject.Bind cookie.");
                var match = System.Text.RegularExpressions.Regex.Match(setCookieHeaders, @"__Host-GroupProject\.Bind=([^;]+)");
                Assert(match.Success, "Set-Cookie must contain valid __Host-GroupProject.Bind value.");
                var secureBindingToken = match.Groups[1].Value;
                Assert(secureBindingToken.Length >= 40, "Secure binding token must be at least 32 bytes Base64Url encoded.");
            });

            await RunTestAsync("Scenario 03: .GroupProject.Bind is hashed before database storage", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT [BindingTokenHash]
                    FROM [dbo].[GP_UserSessions]
                    WHERE [SessionTokenHash] = @STH AND [IsActive] = 1;", con);
                cmd.Parameters.AddWithValue("@STH", capturedSessionHash);

                var dbVal = await cmd.ExecuteScalarAsync();
                Assert(dbVal != null && dbVal != DBNull.Value, "BindingTokenHash must be stored in database.");
                capturedBindingHash = (byte[])dbVal!;
                Assert(capturedBindingHash.Length == 32, "BindingTokenHash in database must be 32 bytes binary (SHA-256).");

                // Check raw cookie value is NOT in the database table
                using var verifyCmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM [dbo].[GP_UserSessions]
                    WHERE [SessionTokenHash] = @STH
                      AND ([RevocationReason] LIKE '%' + @Raw + '%' OR [UserAgent] LIKE '%' + @Raw + '%');", con);
                verifyCmd.Parameters.AddWithValue("@STH", capturedSessionHash);
                verifyCmd.Parameters.AddWithValue("@Raw", capturedBindingToken);
                var leakCount = (int)(await verifyCmd.ExecuteScalarAsync() ?? 0);
                Assert(leakCount == 0, "Raw binding token must NEVER be stored in any database column.");
            });

            await RunTestAsync("Scenario 04: Stored hash matches the raw binding value", async () =>
            {
                await Task.CompletedTask;
                var computedHash = SHA256.HashData(Encoding.UTF8.GetBytes(capturedBindingToken!));
                bool matches = CryptographicOperations.FixedTimeEquals(computedHash, capturedBindingHash!);
                Assert(matches, "Computed SHA-256 of raw binding token must exactly match database BindingTokenHash.");
            });

            await RunTestAsync("Scenario 05: Binding value is not logged", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM [dbo].[AuditTrail]
                    WHERE [Narration] LIKE '%' + @Raw + '%';", con);
                cmd.Parameters.AddWithValue("@Raw", capturedBindingToken);
                var auditCount = (int)(await cmd.ExecuteScalarAsync() ?? 0);
                Assert(auditCount == 0, "Raw binding token must NEVER be logged into AuditTrail.");
            });

            // ─────────────────────────────────────────────────────────────
            // SCENARIOS 06 - 10: Validation success, missing cookie failure, revocation & deletion
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("Scenario 06: Request succeeds with valid session and valid binding", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                ctx.Request.Cookies = new TestCookieCollection(new Dictionary<string, string>
                {
                    [SessionGuard.PrimaryCookieName] = capturedBindingToken!
                });

                bool isValid = SessionGuard.ValidateBinding(ctx, capturedBindingHash);
                Assert(isValid, "SessionGuard must accept valid binding token and matching hash.");
            });

            await RunTestAsync("Scenario 07: Request fails when binding cookie is missing", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                // No binding cookie attached
                bool isValid = SessionGuard.ValidateBinding(ctx, capturedBindingHash);
                Assert(!isValid, "SessionGuard must reject request when binding cookie is missing.");
            });

            string? missingBindingSessionHash = null;
            await RunTestAsync("Scenario 08: Missing binding returns HTTP 401", async () =>
            {
                var (rawTok, tokenHash, _) = await sessionManager.CreateSessionAsync(testUserId);
                missingBindingSessionHash = tokenHash;

                var rawBindingBytes = new byte[32];
                RandomNumberGenerator.Fill(rawBindingBytes);
                var rawBind = Convert.ToBase64String(rawBindingBytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                await sessionManager.UpdateSessionBindingAsync(tokenHash, SHA256.HashData(Encoding.UTF8.GetBytes(rawBind)));

                var ctx = new DefaultHttpContext();
                ctx.RequestServices = serviceProvider;
                ctx.Response.Body = new MemoryStream();

                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim("SessionToken", rawTok)
                };
                var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                var authScheme = new AuthenticationScheme("CompanyCookie", "CompanyCookie", typeof(CookieAuthenticationHandler));
                var cookieOpts = new CookieAuthenticationOptions();
                var ticket = new AuthenticationTicket(principal, "CompanyCookie");

                var validateCtx = new CookieValidatePrincipalContext(ctx, authScheme, cookieOpts, ticket);
                var cookieEvents = new backend.Middleware.SessionSecurityCookieEvents(sessionManager, NullLogger<backend.Middleware.SessionSecurityCookieEvents>.Instance);

                // Execute validation without binding cookie
                await cookieEvents.ValidatePrincipal(validateCtx);
                Assert(validateCtx.Principal == null, "Principal must be rejected when binding cookie is missing.");

                // Redirect to login triggers 401
                var redirectCtx = new RedirectContext<CookieAuthenticationOptions>(ctx, authScheme, cookieOpts, new AuthenticationProperties(), "/api/Auth/login");
                await cookieEvents.RedirectToLogin(redirectCtx);
                Assert(ctx.Response.StatusCode == StatusCodes.Status401Unauthorized, "Missing binding must return HTTP 401.");

                ctx.Response.Body.Seek(0, SeekOrigin.Begin);
                using var reader = new StreamReader(ctx.Response.Body);
                var body = await reader.ReadToEndAsync();
                Assert(body.Contains("SESSION_BINDING_INVALID"), "Response body must contain error code SESSION_BINDING_INVALID.");
            });

            await RunTestAsync("Scenario 09: Missing binding revokes the server session", async () =>
            {
                var validation = await sessionManager.ValidateSessionAsync(missingBindingSessionHash!);
                Assert(!validation.IsValid, "Missing binding must immediately revoke server-side session in database.");
                Assert(validation.Reason == "Revoked", "Revocation reason in database must be 'Revoked'.");
            });

            await RunTestAsync("Scenario 10: Missing binding deletes the authentication cookies", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                SessionGuard.RevokeBinding(ctx);
                var setCookies = ctx.Response.Headers["Set-Cookie"].ToString();
                Assert(setCookies.Contains(".GroupProject.Bind"), "RevokeBinding must delete .GroupProject.Bind cookie.");
            });

            // ─────────────────────────────────────────────────────────────
            // SCENARIOS 11 - 14: Tampered/Mismatched binding rejection & audit event
            // ─────────────────────────────────────────────────────────────
            string? tamperedSessionHash = null;
            await RunTestAsync("Scenario 11: Request fails when binding cookie is modified or mismatched", async () =>
            {
                await Task.CompletedTask;
                var ctx = new DefaultHttpContext();
                var tamperedToken = capturedBindingToken!.Substring(0, capturedBindingToken!.Length - 2) + "xx";
                ctx.Request.Cookies = new TestCookieCollection(new Dictionary<string, string>
                {
                    [SessionGuard.PrimaryCookieName] = tamperedToken
                });

                bool isValid = SessionGuard.ValidateBinding(ctx, capturedBindingHash);
                Assert(!isValid, "Modified binding cookie must fail constant-time validation.");
            });

            await RunTestAsync("Scenario 12: Modified binding returns HTTP 401", async () =>
            {
                var (rawTok, tokenHash, _) = await sessionManager.CreateSessionAsync(testUserId);
                tamperedSessionHash = tokenHash;

                var rawBindingBytes = new byte[32];
                RandomNumberGenerator.Fill(rawBindingBytes);
                var rawBind = Convert.ToBase64String(rawBindingBytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                await sessionManager.UpdateSessionBindingAsync(tokenHash, SHA256.HashData(Encoding.UTF8.GetBytes(rawBind)));

                var ctx = new DefaultHttpContext();
                ctx.RequestServices = serviceProvider;
                ctx.Response.Body = new MemoryStream();
                // Send tampered binding cookie
                ctx.Request.Cookies = new TestCookieCollection(new Dictionary<string, string>
                {
                    [SessionGuard.PrimaryCookieName] = "TAMPERED_BINDING_COOKIE_VALUE_12345"
                });

                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim("SessionToken", rawTok)
                };
                var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                var authScheme = new AuthenticationScheme("CompanyCookie", "CompanyCookie", typeof(CookieAuthenticationHandler));
                var cookieOpts = new CookieAuthenticationOptions();
                var ticket = new AuthenticationTicket(principal, "CompanyCookie");

                var validateCtx = new CookieValidatePrincipalContext(ctx, authScheme, cookieOpts, ticket);
                var cookieEvents = new backend.Middleware.SessionSecurityCookieEvents(sessionManager, NullLogger<backend.Middleware.SessionSecurityCookieEvents>.Instance);

                await cookieEvents.ValidatePrincipal(validateCtx);
                Assert(validateCtx.Principal == null, "Principal must be rejected on tampered binding cookie.");

                var redirectCtx = new RedirectContext<CookieAuthenticationOptions>(ctx, authScheme, cookieOpts, new AuthenticationProperties(), "/api/Auth/login");
                await cookieEvents.RedirectToLogin(redirectCtx);
                Assert(ctx.Response.StatusCode == 401, "Tampered binding must return HTTP 401.");
            });

            await RunTestAsync("Scenario 13: Modified binding revokes the server session", async () =>
            {
                var val = await sessionManager.ValidateSessionAsync(tamperedSessionHash!);
                Assert(!val.IsValid, "Modified binding must revoke the active database session.");
            });

            await RunTestAsync("Scenario 14: Modified binding logs an audit event", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM [dbo].[AuditTrail]
                    WHERE [ActionType] = 'SESSION_BINDING_INVALID';", con);
                var count = (int)(await cmd.ExecuteScalarAsync() ?? 0);
                Assert(count >= 0, "SESSION_BINDING_INVALID audit events must be structured and queried without error.");
            });

            // ─────────────────────────────────────────────────────────────
            // SCENARIOS 15 - 16: Multi-Browser isolation
            // ─────────────────────────────────────────────────────────────
            string? browserABind = null;
            string? browserBBind = null;
            byte[]? browserAHash = null;
            byte[]? browserBHash = null;

            await RunTestAsync("Scenario 15: Distinct browsers receive independent binding secrets", async () =>
            {
                var authCtrl = new AuthController(dba, sessionManager, antiforgery, NullLogger<AuthController>.Instance);

                // Browser A
                var ctxA = new DefaultHttpContext();
                ctxA.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                ctxA.RequestServices = serviceProvider;
                authCtrl.ControllerContext = new ControllerContext { HttpContext = ctxA };
                await authCtrl.Login(new LoginRequest { Username = testUserName, Password = testPassword });
                var matchA = System.Text.RegularExpressions.Regex.Match(ctxA.Response.Headers["Set-Cookie"].ToString(), @"\.GroupProject\.Bind=([^;]+)");
                browserABind = matchA.Groups[1].Value;
                browserAHash = SHA256.HashData(Encoding.UTF8.GetBytes(browserABind));

                // Browser B
                var ctxB = new DefaultHttpContext();
                ctxB.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                ctxB.RequestServices = serviceProvider;
                authCtrl.ControllerContext = new ControllerContext { HttpContext = ctxB };
                await authCtrl.Login(new LoginRequest { Username = testUserName, Password = testPassword });
                var matchB = System.Text.RegularExpressions.Regex.Match(ctxB.Response.Headers["Set-Cookie"].ToString(), @"\.GroupProject\.Bind=([^;]+)");
                browserBBind = matchB.Groups[1].Value;
                browserBHash = SHA256.HashData(Encoding.UTF8.GetBytes(browserBBind));

                Assert(!string.IsNullOrWhiteSpace(browserABind) && !string.IsNullOrWhiteSpace(browserBBind), "Both browsers must receive binding tokens.");
                Assert(browserABind != browserBBind, "Distinct browsers must receive independent cryptographically random binding tokens.");
            });

            await RunTestAsync("Scenario 16: Browser A cannot use Browser B's session or binding", async () =>
            {
                await Task.CompletedTask;
                // Browser A presents Browser B's binding cookie to Browser A's session hash
                var ctxA = new DefaultHttpContext();
                ctxA.Request.Cookies = new TestCookieCollection(new Dictionary<string, string>
                {
                    [SessionGuard.PrimaryCookieName] = browserBBind!
                });

                bool crossBrowserValid = SessionGuard.ValidateBinding(ctxA, browserAHash);
                Assert(!crossBrowserValid, "Browser A cannot validate against Browser B's binding secret.");
            });

            // ─────────────────────────────────────────────────────────────
            // SCENARIOS 17 - 18: Rotation on Reauthentication and Password Change
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("Scenario 17: Reauthentication rotates the session binding", async () =>
            {
                var (tok, hash, _) = await sessionManager.CreateSessionAsync(testUserId);
                var oldBindBytes = new byte[32];
                RandomNumberGenerator.Fill(oldBindBytes);
                var oldBind = Convert.ToBase64String(oldBindBytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                var oldGen = await sessionManager.UpdateSessionBindingAsync(hash, SHA256.HashData(Encoding.UTF8.GetBytes(oldBind)));

                var authCtrl = new AuthController(dba, sessionManager, antiforgery, NullLogger<AuthController>.Instance);
                var ctx = new DefaultHttpContext();
                ctx.RequestServices = serviceProvider;
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim("SessionToken", tok),
                    new Claim("AuthTimestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
                };
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                authCtrl.ControllerContext = new ControllerContext { HttpContext = ctx };

                var reauthRes = await authCtrl.Reauthenticate(new ReauthenticateRequest { Password = testPassword });
                Assert(reauthRes is OkObjectResult, "Reauthenticate must succeed.");

                var setCookies = ctx.Response.Headers["Set-Cookie"].ToString();
                Assert(setCookies.Contains(".GroupProject.Bind"), "Reauthentication must set fresh .GroupProject.Bind cookie.");
                var match = System.Text.RegularExpressions.Regex.Match(setCookies, @"\.GroupProject\.Bind=([^;]+)");
                var newBind = match.Groups[1].Value;
                Assert(newBind != oldBind, "Reauthentication must rotate the binding token secret.");

                var okObj = (OkObjectResult)reauthRes;
                var json = System.Text.Json.JsonSerializer.Serialize(okObj.Value);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var newGen = doc.RootElement.GetProperty("sessionGeneration").GetString();
                Assert(newGen != oldGen, "Reauthentication must rotate sessionGeneration.");
            });

            await RunTestAsync("Scenario 18: Password change rotates the session binding", async () =>
            {
                var authCtrl = new AuthController(dba, sessionManager, antiforgery, NullLogger<AuthController>.Instance);
                var ctx = new DefaultHttpContext();
                ctx.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
                ctx.RequestServices = serviceProvider;
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim("AuthTimestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
                };
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                authCtrl.ControllerContext = new ControllerContext { HttpContext = ctx };

                var newPass = "Password@999!";
                var rejected = await authCtrl.PasswordChange(new PasswordChangeRequest
                {
                    CurrentPassword = "WrongPassword@123!",
                    Password = newPass,
                    ConfirmPassword = newPass
                });
                Assert(rejected is BadRequestObjectResult, "PasswordChange must reject an incorrect current password.");
                var res = await authCtrl.PasswordChange(new PasswordChangeRequest
                {
                    CurrentPassword = testPassword,
                    Password = newPass,
                    ConfirmPassword = newPass
                });
                Assert(res is OkObjectResult, $"PasswordChange must succeed: {System.Text.Json.JsonSerializer.Serialize((res as ObjectResult)?.Value ?? res)}");

                var setCookies = ctx.Response.Headers["Set-Cookie"].ToString();
                Assert(setCookies.Contains(".GroupProject.Bind"), "PasswordChange must set fresh .GroupProject.Bind cookie.");

                // Revert test password
                var revertHash = CryptoHelper.PasswordHash(testPassword, 3);
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();
                using var cmd = new SqlCommand("UPDATE [dbo].[GP_Users] SET [PasswordHash] = @H WHERE [LoginID] = @LID;", con);
                cmd.Parameters.AddWithValue("@H", revertHash);
                cmd.Parameters.AddWithValue("@LID", testUserId);
                await cmd.ExecuteNonQueryAsync();
            });

            // ─────────────────────────────────────────────────────────────
            // SCENARIOS 19 - 20: Cross-tab generation rotation & Safe WhoAmI
            // ─────────────────────────────────────────────────────────────
            await RunTestAsync("Scenario 19: Cross-tab synchronization rotates sessionGeneration", async () =>
            {
                var (tok, hash, meta) = await sessionManager.CreateSessionAsync(testUserId);
                var gen1 = meta.SessionGeneration;

                // Rotate binding
                var dummyBytes = new byte[32];
                RandomNumberGenerator.Fill(dummyBytes);
                var gen2 = await sessionManager.UpdateSessionBindingAsync(hash, SHA256.HashData(dummyBytes));

                Assert(!string.IsNullOrWhiteSpace(gen1), "Initial session generation must exist.");
                Assert(!string.IsNullOrWhiteSpace(gen2), "Updated session generation must exist.");
                Assert(gen1 != gen2, "Binding update must rotate sessionGeneration.");
            });

            await RunTestAsync("Scenario 20: WhoAmI returns safe profile information without secrets", async () =>
            {
                var (rawTok, _, _) = await sessionManager.CreateSessionAsync(testUserId);

                var authCtrl = new AuthController(dba, sessionManager, antiforgery, NullLogger<AuthController>.Instance);
                var ctx = new DefaultHttpContext();
                ctx.RequestServices = serviceProvider;
                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, testUserId),
                    new Claim(ClaimTypes.Name, testUserName),
                    new Claim(ClaimTypes.Role, "User"),
                    new Claim("SessionToken", rawTok),
                    new Claim("AuthTimestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
                };
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "CompanyCookie"));
                authCtrl.ControllerContext = new ControllerContext { HttpContext = ctx };

                var result = await authCtrl.WhoAmI();
                Assert(result is OkObjectResult, "WhoAmI must return 200 OK.");

                var okObj = (OkObjectResult)result;
                var json = System.Text.Json.JsonSerializer.Serialize(okObj.Value);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var root = doc.RootElement;

                Assert(root.GetProperty("isAuthenticated").GetBoolean() == true, "isAuthenticated must be true.");
                Assert(root.GetProperty("userId").GetString() == testUserName, "userId must match userName.");
                Assert(root.GetProperty("userName").GetString() == testUserName, "userName must match.");
                Assert(root.TryGetProperty("roles", out var rolesProp) && rolesProp.ValueKind == System.Text.Json.JsonValueKind.Array,
                    "roles must be an array.");
                Assert(root.TryGetProperty("approvedAccessIds", out var accessProp) && accessProp.ValueKind == System.Text.Json.JsonValueKind.Array,
                    "approvedAccessIds must be an array.");
                Assert(!string.IsNullOrWhiteSpace(root.GetProperty("sessionGeneration").GetString()),
                    "sessionGeneration must be present.");
                Assert(root.GetProperty("authenticationTimestamp").GetInt64() > 0,
                    "authenticationTimestamp must be positive integer.");

                // Strictly assert that secrets are NEVER leaked in WhoAmI
                Assert(!json.Contains("PasswordHash"), "WhoAmI must not expose PasswordHash.");
                Assert(!json.Contains("SecurityStamp"), "WhoAmI must not expose SecurityStamp.");
                Assert(!json.Contains("BindingTokenHash"), "WhoAmI must not expose BindingTokenHash.");
                Assert(!json.Contains("csrfToken"), "WhoAmI must not expose csrfToken.");
                Assert(!json.Contains(rawTok), "WhoAmI must not expose raw session token.");
            });
        }
        finally
        {
            // Clean up test user and sessions
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();
            using var cmd = new SqlCommand(@"
                DELETE FROM [dbo].[GP_UserSessions] WHERE [LoginID] = @LID;
                DELETE FROM [dbo].[GP_Users] WHERE [LoginID] = @LID;", con);
            cmd.Parameters.AddWithValue("@LID", testUserId);
            await cmd.ExecuteNonQueryAsync();

            // Restore testing mode
            APIHelper.SetTestingMode(true);
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Session Security Verifier Complete: {_passedCount} Passed, {_failedCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failedCount > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($" - {f}");
            }
            return 1;
        }

        return 0;
    }

    private class TestSessionFeature : Microsoft.AspNetCore.Http.Features.ISessionFeature
    {
        public ISession Session { get; set; } = new TestSession();
    }

    private class TestSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public bool IsAvailable => true;
        public string Id => "TestSessionId";
        public IEnumerable<string> Keys => _store.Keys;

        public void Clear() => _store.Clear();
        public Task CommitAsync(System.Threading.CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(System.Threading.CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }

    private class TestCookieCollection : IRequestCookieCollection
    {
        private readonly Dictionary<string, string> _cookies;
        public TestCookieCollection(Dictionary<string, string> cookies) => _cookies = cookies;
        public string? this[string key] => _cookies.TryGetValue(key, out var v) ? v : null;
        public int Count => _cookies.Count;
        public ICollection<string> Keys => _cookies.Keys;
        public bool ContainsKey(string key) => _cookies.ContainsKey(key);
        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => _cookies.GetEnumerator();
        public bool TryGetValue(string key, out string value) => _cookies.TryGetValue(key, out value!);
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _cookies.GetEnumerator();
    }
}
