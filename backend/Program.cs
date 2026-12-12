using Microsoft.EntityFrameworkCore;
using backend.Data;
using backend.HelperClasses;

if (args.Contains("--test-holidays") || args.Contains("--test"))
{
    var exitCode = backend.Tests.HolidaySecurityAndSafetyTests.RunAllTests();
    Environment.Exit(exitCode);
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Load optional local configuration (untracked / gitignored)
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Configure centralized security parameters (Gateway Secret, Environment)
APIHelper.ConfigureSecurity(builder.Configuration, builder.Environment);

// Add Controllers & Services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());
});

// Validate and Register EF Core with SQL Server
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString) || connectionString.Contains("YOUR_DATABASE_PASSWORD_HERE", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Database connection string is not configured. Set 'ConnectionStrings:DefaultConnection' via environment variable or user secrets.");
}

// Security: Fail application startup if automated testing mode is attempted in Production
if (builder.Environment.IsProduction() && args.Any(a => a.StartsWith("--deploy-verify-")))
{
    throw new InvalidOperationException("Automated deployment verifiers cannot execute in a Production environment.");
}

// Enable test harness identity resolution if running in automated test/verifier mode
if (args.Any(a => a.StartsWith("--deploy-verify-")))
{
    backend.HelperClasses.APIHelper.SetTestingMode(true);
}

if (args.Contains("--deploy-verify-holidays"))
{
    var exitCode = await backend.Tests.HolidayDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-workshifts"))
{
    var exitCode = await backend.Tests.WorkShiftDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-shiftassignments"))
{
    var exitCode = await backend.Tests.EmployeeShiftAssignmentDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-attendance"))
{
    var exitCode = await backend.Tests.AttendanceProcessingDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-attendance-corrections"))
{
    var exitCode = await backend.Tests.AttendanceCorrectionDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-payrollperiods"))
{
    var exitCode = await backend.Tests.PayrollPeriodDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-salarycomponents"))
{
    var exitCode = await backend.Tests.SalaryComponentDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-employeesalaries"))
{
    var exitCode = await backend.Tests.EmployeeSalaryDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-hierarchy"))
{
    var exitCode = await backend.Tests.HierarchyDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-payrollsettings"))
{
    var exitCode = await backend.Tests.PayrollSettingsDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-payrollprocessing"))
{
    var exitCode = await backend.Tests.PayrollProcessingDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-payrollpolicy"))
{
    var exitCode = await backend.Tests.PayrollPolicyHardeningAndCalculationSafetyVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-payslips"))
{
    var exitCode = await backend.Tests.PayslipAndReportingDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-systemsettings"))
{
    var exitCode = await backend.Tests.SystemSettingsDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-reporting"))
{
    var exitCode = await backend.Tests.EnterpriseReportingDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-reports-nav"))
{
    var exitCode = await backend.Tests.ReportsNavigationAndCategoryVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-reports-auth"))
{
    var exitCode = await backend.Tests.ReportsAuthorizationVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-leave-reports"))
{
    var exitCode = await backend.Tests.EnterpriseLeaveReportsVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-security-stabilization"))
{
    var exitCode = await backend.Tests.SecurityAndReportingStabilizationVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-audittrail"))
{
    var exitCode = await backend.Tests.AuditTrailDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-notifications"))
{
    var exitCode = await backend.Tests.NotificationDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-leave-initialization"))
{
    var exitCode = await backend.Tests.LeaveTypeSelectionAndBalanceInitializationVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-leave-calendar"))
{
    var exitCode = await backend.Tests.LeaveCalendarDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-notification-settings"))
{
    var exitCode = await backend.Tests.NotificationSettingsDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-dashboard"))
{
    var exitCode = await backend.Tests.DashboardDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-session-security"))
{
    var exitCode = await backend.Tests.SessionSecurityDeploymentAndEndToEndVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-notification-isolation"))
{
    var exitCode = await backend.Tests.NotificationRecipientIsolationVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-payroll-notifications"))
{
    var exitCode = await backend.Tests.PayrollWorkflowNotificationVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

if (args.Contains("--deploy-verify-actor-names"))
{
    var exitCode = await backend.Tests.ActorDisplayResolutionVerifier.RunAsync(builder.Configuration, connectionString);
    Environment.Exit(exitCode);
    return;
}

// Configure QuestPDF license. Community license is used here for internal development and testing.
// NOTE: Before deploying to a production commercial environment with > $1M USD annual revenue,
// evaluate commercial license requirements under QuestPDF licensing terms.
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString));

// Register DBAccess (used by Auth + other controllers)
builder.Services.AddScoped<DBAccess>();
builder.Services.AddScoped<APIHelper>();

// Register Reporting & Payslip Services
builder.Services.AddScoped<backend.Services.Audit.IAuditTrailService, backend.Services.Audit.AuditTrailService>();
builder.Services.AddScoped<backend.Services.Reporting.IPayslipService, backend.Services.Reporting.PayslipService>();
builder.Services.AddScoped<backend.Services.Reporting.IPdfReportService, backend.Services.Reporting.QuestPdfReportService>();
builder.Services.AddScoped<backend.Services.Reporting.IExcelReportService, backend.Services.Reporting.ClosedXmlReportService>();
builder.Services.AddScoped<backend.Services.Reporting.IReportCatalogService, backend.Services.Reporting.ReportCatalogService>();
builder.Services.AddScoped<backend.Services.Reporting.IReportScopeService, backend.Services.Reporting.ReportScopeService>();
builder.Services.AddScoped<backend.Services.Reporting.IReportExecutionService, backend.Services.Reporting.ReportExecutionService>();
builder.Services.AddScoped<backend.Services.Reporting.IReportExportService, backend.Services.Reporting.ReportExportService>();

// Register Notification Services & SignalR
builder.Services.AddSignalR();
builder.Services.AddSingleton<backend.Services.Notification.INotificationTemplateRenderer, backend.Services.Notification.NotificationTemplateRenderer>();
builder.Services.AddScoped<backend.Services.Notification.INotificationRecipientResolver, backend.Services.Notification.NotificationRecipientResolver>();
builder.Services.AddScoped<backend.Services.Notification.INotificationPolicyService, backend.Services.Notification.NotificationPolicyService>();
builder.Services.AddScoped<backend.Services.Notification.INotificationService, backend.Services.Notification.NotificationService>();
builder.Services.AddSingleton<backend.Services.Notification.NotificationBackgroundWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<backend.Services.Notification.NotificationBackgroundWorker>());

// Register CBSL Holiday Import Service with HttpClient
builder.Services.AddHttpClient<backend.Services.CbslHolidayImportService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

// Register Induwara Gazetted Holiday Fallback Service with HttpClient
builder.Services.AddHttpClient<backend.Services.InduwaraHolidayService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

// Session & Cookie Authentication configuration
var isDevelopment = builder.Environment.IsDevelopment();
var authCookieName = isDevelopment ? "GroupProject.Auth" : "__Host-GroupProject.Auth";
var antiforgeryCookieName = isDevelopment ? "GroupProject.Antiforgery" : "__Host-GroupProject.Antiforgery";

// 1. Authoritative Cookie Authentication Scheme: CompanyCookie
builder.Services.AddAuthentication("CompanyCookie")
    .AddCookie("CompanyCookie", options =>
    {
        options.Cookie.Name = authCookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        options.Cookie.IsEssential = true;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;
        options.LoginPath = "/api/Auth/login";
        options.AccessDeniedPath = "/api/Auth/access-denied";
        options.EventsType = typeof(backend.Middleware.SessionSecurityCookieEvents);
    });

builder.Services.AddScoped<backend.Middleware.SessionSecurityCookieEvents>();
builder.Services.AddScoped<backend.Services.Session.ISessionManagerService, backend.Services.Session.SessionManagerService>();

// 2. CSRF / Antiforgery protection
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = antiforgeryCookieName;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.Cookie.IsEssential = true;
});

// 3. Register Session (30 min idle timeout matching security standard)
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Name = ".GroupProject.Session";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

// Register IHttpContextAccessor
builder.Services.AddHttpContextAccessor();

// Configure CORS for Next.js Frontend (Strict Configuration-Driven Allowlist)
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowNextJS", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
              {
                  if (string.IsNullOrEmpty(origin)) return false;
                  var normalized = origin.Trim().TrimEnd('/');
                  var currentConfigured = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                      ?? new[] { "http://localhost:3000", "http://127.0.0.1:3000"  };

                  return currentConfigured.Any(o => !string.IsNullOrWhiteSpace(o) &&
                      string.Equals(o.Trim().TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase));
              })
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// Configure Request Pipeline in canonical security order:
// 1. Forwarded Headers MUST run before HSTS, HTTPS redirection, authentication, session, and IP logging
var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
};
var configuredKnownProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
if (configuredKnownProxies != null && configuredKnownProxies.Length > 0)
{
    foreach (var kp in configuredKnownProxies)
    {
        if (System.Net.IPAddress.TryParse(kp, out var ip))
            forwardedOptions.KnownProxies.Add(ip);
    }
}
app.UseForwardedHeaders(forwardedOptions);

// 2. HTTPS Redirection & HSTS (Production only)
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<backend.Middleware.CorrelationIdMiddleware>();
app.UseCors("AllowNextJS");
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<backend.Middleware.AntiforgeryValidationMiddleware>();

app.MapControllers();
app.MapHub<backend.Hubs.NotificationHub>("/hubs/notifications").RequireCors("AllowNextJS");

// Minimal API fallback route
app.MapGet("/", () => Results.Redirect("/swagger"));

app.Run();
