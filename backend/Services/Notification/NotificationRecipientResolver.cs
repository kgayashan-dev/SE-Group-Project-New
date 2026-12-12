using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Services.Notification;

// Defines the recipient info behavior and data used by this feature.
public class RecipientInfo
{
    public string LoginID { get; set; } = string.Empty;
    public int? EmployeeID { get; set; }
    public string? Email { get; set; }
    public string DisplayName { get; set; } = string.Empty;
}

// Defines the operations that notification recipient resolver implementations must provide.
public interface INotificationRecipientResolver
{
    Task<List<RecipientInfo>> ResolveRecipientsAsync(
        string eventCode,
        string module,
        string? relatedRecordId,
        IReadOnlyDictionary<string, object?> payload);
}

// Defines the notification recipient resolver behavior and data used by this feature.
public class NotificationRecipientResolver : INotificationRecipientResolver
{
    private readonly string _connectionString;
    private readonly ILogger<NotificationRecipientResolver> _logger;

    public NotificationRecipientResolver(IConfiguration configuration, ILogger<NotificationRecipientResolver> logger)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _logger = logger;
    }

    // Converts data through resolve recipients into the expected format.
    public async Task<List<RecipientInfo>> ResolveRecipientsAsync(
        string eventCode,
        string module,
        string? relatedRecordId,
        IReadOnlyDictionary<string, object?> payload)
    {
        var recipients = new List<RecipientInfo>();

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            // 1. Direct Recipient in Payload (Server-verified)
            if (payload != null)
            {
                if (payload.TryGetValue("RecipientLoginID", out var directLoginObj) && directLoginObj != null)
                {
                    var directLogin = directLoginObj.ToString()?.Trim();
                    if (!string.IsNullOrEmpty(directLogin))
                    {
                        var info = await GetRecipientByExactLoginIdAsync(con, directLogin);
                        if (info != null)
                        {
                            recipients.Add(info);
                            return recipients;
                        }

                        _logger.LogWarning("RecipientLoginID '{RecipientLoginID}' could not be resolved to an active user.", directLogin);
                        return recipients; // Fail closed: do not fall back to another user for explicit recipient
                    }
                }

                if (payload.TryGetValue("RecipientEmployeeID", out var directEmpObj) && directEmpObj != null &&
                    int.TryParse(directEmpObj.ToString(), out var directEmpId) && directEmpId > 0)
                {
                    var info = await GetRecipientByEmployeeIdAsync(con, directEmpId);
                    if (info != null)
                    {
                        recipients.Add(info);
                        return recipients;
                    }

                    _logger.LogWarning("RecipientEmployeeID '{RecipientEmployeeID}' has no active linked user account.", directEmpId);
                    return recipients; // Fail closed
                }
            }

            // 2. Domain-Specific Resolution Rules
            switch (eventCode.ToUpperInvariant())
            {
                // A. Leave Submission -> Assigned Manager (or Approvers with AccessID 5006)
                case "LEAVE_SUBMITTED":
                {
                    int empId = GetIntFromPayload(payload, "EmployeeID");
                    if (empId > 0)
                    {
                        var manager = await GetManagerOfEmployeeAsync(con, empId);
                        if (manager != null)
                        {
                            recipients.Add(manager);
                            return recipients;
                        }
                    }

                    // Fallback to authorized leave approvers (AccessID 5006: Manager Leave Approvals)
                    recipients.AddRange(await GetUsersByAccessIdAsync(con, 5006));
                    break;
                }

                // A1. Attendance Correction Submitted -> Authorized HR Approvers (AccessID 6006)
                case "ATTENDANCE_CORRECTION_SUBMITTED":
                {
                    recipients.AddRange(await GetUsersByAccessIdAsync(con, 6006));
                    break;
                }

                // A2. Level 1 (Manager Approved) -> Applicant employee
                case "LEAVE_MANAGER_APPROVED":
                {
                    int empId = GetIntFromPayload(payload, "EmployeeID");
                    if (empId > 0)
                    {
                        var emp = await GetRecipientByEmployeeIdAsync(con, empId);
                        if (emp != null) recipients.Add(emp);
                    }
                    break;
                }

                // A3. Level 2 Pending HR Review -> Authorized HR Approvers (AccessID 5007)
                case "LEAVE_HR_PENDING":
                {
                    recipients.AddRange(await GetUsersByAccessIdAsync(con, 5007));
                    break;
                }

                // B. Leave Decisions -> Requesting Employee
                case "LEAVE_APPROVED":
                case "LEAVE_REJECTED":
                case "LEAVE_RETURNED":
                case "LEAVE_CANCELLED":
                case "LEAVE_BALANCE_ADJUSTED":
                case "ATTENDANCE_CORRECTION_APPROVED":
                case "ATTENDANCE_CORRECTION_REJECTED":
                case "ATTENDANCE_CORRECTION_RETURNED":
                case "SHIFT_ASSIGNED":
                case "SHIFT_CHANGED":
                case "SHIFT_CANCELLED":
                case "SHIFT_REMINDER":
                case "PAYSLIP_PUBLISHED":
                {
                    int empId = GetIntFromPayload(payload, "EmployeeID");
                    if (empId > 0)
                    {
                        var emp = await GetRecipientByEmployeeIdAsync(con, empId);
                        if (emp != null) recipients.Add(emp);
                    }
                    break;
                }

                // C. Leave Cancellation Request -> Approver (AccessID 5005) or Manager
                case "LEAVE_CANCEL_REQUESTED":
                {
                    int empId = GetIntFromPayload(payload, "EmployeeID");
                    if (empId > 0)
                    {
                        var manager = await GetManagerOfEmployeeAsync(con, empId);
                        if (manager != null)
                        {
                            recipients.Add(manager);
                            return recipients;
                        }
                    }
                    recipients.AddRange(await GetUsersByAccessIdAsync(con, 5005));
                    break;
                }

                // D. Payroll Events -> Authorized Payroll Users (AccessID 7001)
                case "PAYROLL_CALCULATED":
                case "PAYROLL_CALCULATION_FAILED":
                case "PAYROLL_RECORD_FINALIZED":
                case "PAYROLL_APPROVAL_REQUIRED":
                case "PAYROLL_FINALIZED":
                case "PAYROLL_REVERSED":
                {
                    recipients.AddRange(await GetUsersByAccessIdAsync(con, 7001));
                    break;
                }

                // E. Report Exports -> Requesting User
                case "REPORT_EXPORT_COMPLETED":
                case "REPORT_EXPORT_FAILED":
                {
                    var reqUser = GetStringFromPayload(payload, "RecipientLoginID")
                                  ?? GetStringFromPayload(payload, "RequestedBy")
                                  ?? GetStringFromPayload(payload, "LoginID");
                    if (!string.IsNullOrEmpty(reqUser))
                    {
                        var user = await GetRecipientByExactLoginIdAsync(con, reqUser);
                        if (user != null) recipients.Add(user);
                    }
                    break;
                }

                // F. Security Events -> Affected User (+ Security Admins with AccessID 2001 if alert)
                case "PASSWORD_CHANGED":
                case "ACCOUNT_LOCKED":
                case "ACCOUNT_UNLOCKED":
                case "ROLE_CHANGED":
                {
                    var targetUser = GetStringFromPayload(payload, "TargetLoginID")
                                     ?? GetStringFromPayload(payload, "LoginID");
                    if (!string.IsNullOrEmpty(targetUser))
                    {
                        var user = await GetRecipientByExactLoginIdAsync(con, targetUser);
                        if (user != null) recipients.Add(user);
                    }
                    break;
                }

                case "SECURITY_ALERT":
                {
                    var targetUser = GetStringFromPayload(payload, "TargetLoginID")
                                     ?? GetStringFromPayload(payload, "LoginID");
                    if (!string.IsNullOrEmpty(targetUser))
                    {
                        var user = await GetRecipientByExactLoginIdAsync(con, targetUser);
                        if (user != null) recipients.Add(user);
                    }
                    recipients.AddRange(await GetUsersByAccessIdAsync(con, 2001));
                    break;
                }

                default:
                {
                    var fallbackLogin = GetStringFromPayload(payload, "LoginID");
                    if (!string.IsNullOrEmpty(fallbackLogin))
                    {
                        var user = await GetRecipientByExactLoginIdAsync(con, fallbackLogin);
                        if (user != null) recipients.Add(user);
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resolving recipients for EventCode {EventCode}, Record {RelatedRecordID}",
                eventCode, relatedRecordId);
        }

        // Deduplicate recipients by LoginID
        var unique = new Dictionary<string, RecipientInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in recipients)
        {
            if (!string.IsNullOrWhiteSpace(r.LoginID) && !unique.ContainsKey(r.LoginID))
            {
                unique[r.LoginID] = r;
            }
        }

        return new List<RecipientInfo>(unique.Values);
    }

    // Returns the result produced by get int from payload.
    private static int GetIntFromPayload(IReadOnlyDictionary<string, object?>? payload, string key)
    {
        if (payload != null && payload.TryGetValue(key, out var val) && val != null &&
            int.TryParse(val.ToString(), out var res))
        {
            return res;
        }
        return 0;
    }

    // Returns the result produced by get string from payload.
    private static string? GetStringFromPayload(IReadOnlyDictionary<string, object?>? payload, string key)
    {
        if (payload != null && payload.TryGetValue(key, out var val) && val != null)
        {
            return val.ToString()?.Trim();
        }
        return null;
    }

    // Resolves recipient strictly and authoritatively by exact active LoginID.
    public static async Task<RecipientInfo?> GetRecipientByExactLoginIdAsync(SqlConnection con, string loginId)
    {
        const string sql = @"
            SELECT
                u.[LoginID],
                e.[EmployeeID],
                ISNULL(u.[Email], e.[Email]) AS [Email],
                ISNULL(e.[DisplayName], ISNULL(u.[DisplayName], u.[UserName])) AS [DisplayName]
            FROM [dbo].[GP_Users] u
            LEFT JOIN [dbo].[GP_Employees] e ON e.[LoginID] = u.[LoginID] AND e.[IsActive] = 1
            WHERE u.[LoginID] = @LID
              AND u.[IsActive] = 1;";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@LID", loginId.Trim());
        using var rdr = await cmd.ExecuteReaderAsync();
        if (await rdr.ReadAsync())
        {
            return new RecipientInfo
            {
                LoginID = rdr["LoginID"]?.ToString() ?? loginId,
                EmployeeID = rdr["EmployeeID"] != DBNull.Value ? Convert.ToInt32(rdr["EmployeeID"]) : null,
                Email = rdr["Email"] != DBNull.Value ? rdr["Email"]?.ToString() : null,
                DisplayName = rdr["DisplayName"]?.ToString() ?? loginId
            };
        }
        return null;
    }

    // Resolves recipient strictly from active employee linkage, rejecting unlinked or ambiguous records.
    public static async Task<RecipientInfo?> GetRecipientByEmployeeIdAsync(SqlConnection con, int employeeId)
    {
        const string sql = @"
            SELECT
                e.[EmployeeID],
                e.[LoginID] AS [EmpLoginID],
                u.[LoginID] AS [UserLoginID],
                ISNULL(e.[DisplayName], ISNULL(e.[FirstName] + ' ' + ISNULL(e.[LastName], ''), e.[EmployeeNumber])) AS [DisplayName],
                ISNULL(u.[Email], e.[Email]) AS [Email]
            FROM [dbo].[GP_Employees] e
            LEFT JOIN [dbo].[GP_Users] u ON u.[LoginID] = e.[LoginID] AND u.[IsActive] = 1
            WHERE e.[EmployeeID] = @EID
              AND e.[IsActive] = 1;";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@EID", employeeId);
        using var rdr = await cmd.ExecuteReaderAsync();
        if (await rdr.ReadAsync())
        {
            var login = rdr["UserLoginID"]?.ToString();
            if (string.IsNullOrWhiteSpace(login))
            {
                // Reject unlinked employee. Do NOT fall back to fabricated emp_123 or email-based guessing!
                return null;
            }

            return new RecipientInfo
            {
                LoginID = login,
                EmployeeID = employeeId,
                Email = rdr["Email"] != DBNull.Value ? rdr["Email"]?.ToString() : null,
                DisplayName = rdr["DisplayName"]?.ToString() ?? $"Employee {employeeId}"
            };
        }
        return null;
    }

    // Resolves the assigned reporting manager strictly via active employee hierarchy and user linkage.
    public static async Task<RecipientInfo?> GetManagerOfEmployeeAsync(SqlConnection con, int employeeId)
    {
        const string sql = @"
            SELECT
                mgr.[EmployeeID]                 AS [ManagerEmployeeID],
                u.[LoginID]                      AS [ManagerLoginID],
                ISNULL(mgr.[Email], u.[Email])   AS [ManagerEmail],
                ISNULL(mgr.[DisplayName], ISNULL(mgr.[FirstName] + ' ' + ISNULL(mgr.[LastName], ''), mgr.[EmployeeNumber])) AS [ManagerName]
            FROM [dbo].[GP_Employees] emp
            JOIN [dbo].[GP_Employees] mgr ON emp.[ManagerEmployeeID] = mgr.[EmployeeID] AND mgr.[IsActive] = 1
            JOIN [dbo].[GP_Users] u ON u.[LoginID] = mgr.[LoginID] AND u.[IsActive] = 1
            WHERE emp.[EmployeeID] = @EID
              AND emp.[IsActive] = 1;";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@EID", employeeId);
        using var rdr = await cmd.ExecuteReaderAsync();
        if (await rdr.ReadAsync())
        {
            var login = rdr["ManagerLoginID"]?.ToString();
            var mgrId = Convert.ToInt32(rdr["ManagerEmployeeID"]);
            if (string.IsNullOrWhiteSpace(login)) return null;

            return new RecipientInfo
            {
                LoginID = login,
                EmployeeID = mgrId,
                Email = rdr["ManagerEmail"] != DBNull.Value ? rdr["ManagerEmail"]?.ToString() : null,
                DisplayName = rdr["ManagerName"]?.ToString() ?? $"Manager {mgrId}"
            };
        }
        return null;
    }

    // Migration-only legacy identity resolver: used exclusively when migrating legacy data.
    public static async Task<RecipientInfo?> GetRecipientByLegacyIdentityAsync(SqlConnection con, string identityValue)
    {
        if (string.IsNullOrWhiteSpace(identityValue)) return null;
        var trimmed = identityValue.Trim();

        // 1. Try exact active UserName
        const string sqlUser = @"
            SELECT u.[LoginID], e.[EmployeeID], ISNULL(u.[Email], e.[Email]) AS [Email],
                   ISNULL(e.[DisplayName], u.[UserName]) AS [DisplayName]
            FROM [dbo].[GP_Users] u
            LEFT JOIN [dbo].[GP_Employees] e ON e.[LoginID] = u.[LoginID] AND e.[IsActive] = 1
            WHERE u.[UserName] = @Val AND u.[IsActive] = 1;";

        using (var cmd = new SqlCommand(sqlUser, con))
        {
            cmd.Parameters.AddWithValue("@Val", trimmed);
            using var rdr = await cmd.ExecuteReaderAsync();
            if (await rdr.ReadAsync())
            {
                return new RecipientInfo
                {
                    LoginID = rdr["LoginID"].ToString()!,
                    EmployeeID = rdr["EmployeeID"] != DBNull.Value ? Convert.ToInt32(rdr["EmployeeID"]) : null,
                    Email = rdr["Email"] != DBNull.Value ? rdr["Email"]?.ToString() : null,
                    DisplayName = rdr["DisplayName"]?.ToString() ?? trimmed
                };
            }
        }

        // 2. Try unique active Email ONLY if exactly ONE active user shares this email
        const string sqlEmail = @"
            SELECT u.[LoginID], e.[EmployeeID], ISNULL(u.[Email], e.[Email]) AS [Email],
                   ISNULL(e.[DisplayName], u.[UserName]) AS [DisplayName]
            FROM [dbo].[GP_Users] u
            LEFT JOIN [dbo].[GP_Employees] e ON e.[LoginID] = u.[LoginID] AND e.[IsActive] = 1
            WHERE u.[Email] = @Val AND u.[IsActive] = 1;";

        using (var cmd = new SqlCommand(sqlEmail, con))
        {
            cmd.Parameters.AddWithValue("@Val", trimmed);
            using var rdr = await cmd.ExecuteReaderAsync();
            var matches = new List<RecipientInfo>();
            while (await rdr.ReadAsync())
            {
                matches.Add(new RecipientInfo
                {
                    LoginID = rdr["LoginID"].ToString()!,
                    EmployeeID = rdr["EmployeeID"] != DBNull.Value ? Convert.ToInt32(rdr["EmployeeID"]) : null,
                    Email = rdr["Email"] != DBNull.Value ? rdr["Email"]?.ToString() : null,
                    DisplayName = rdr["DisplayName"]?.ToString() ?? trimmed
                });
            }
            if (matches.Count == 1)
            {
                return matches[0];
            }
            // Ambiguous match (>1) or 0 matches: REJECT!
        }

        return null;
    }

    // Returns the result produced by get users by access id.
    private static async Task<List<RecipientInfo>> GetUsersByAccessIdAsync(SqlConnection con, int accessId)
    {
        var list = new List<RecipientInfo>();

        const string sql = @"
            SELECT DISTINCT
                u.[LoginID],
                e.[EmployeeID],
                ISNULL(u.[Email], e.[Email])          AS [Email],
                ISNULL(e.[DisplayName], u.[UserName]) AS [DisplayName]
            FROM [dbo].[GP_Users] u
            LEFT JOIN [dbo].[GP_Employees] e ON e.[LoginID] = u.[LoginID] AND e.[IsActive] = 1
            WHERE u.[IsActive] = 1
              AND (
                  -- Explicit User Specific Access
                  EXISTS (
                      SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
                      WHERE usa.[LoginID] = u.[LoginID]
                        AND usa.[AccessID] = @AccessID AND usa.[IsActive] = 1
                  )
                  -- Role-based access without explicit revocation
                  OR (
                      EXISTS (
                          SELECT 1 FROM [dbo].[GP_RoleWiseUsers] ru
                          JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                          LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON rma1.[RoleID] = ru.[RoleID] AND rma1.[AccessID] = @AccessID AND rma1.[IsActive] = 1
                          LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON rma2.[RoleID] = ru.[RoleID] AND rma2.[AccessID] = @AccessID AND rma2.[IsActive] = 1
                          WHERE ru.[UserID] = u.[LoginID]
                            AND ru.[IsActive] = 1 AND ur.[IsActive] = 1
                            AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
                      )
                      AND NOT EXISTS (
                          SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usaDeny
                          WHERE usaDeny.[LoginID] = u.[LoginID]
                            AND usaDeny.[AccessID] = @AccessID AND usaDeny.[IsActive] = 0
                      )
                  )
              );";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@AccessID", accessId);
        using var rdr = await cmd.ExecuteReaderAsync();
        while (await rdr.ReadAsync())
        {
            var login = rdr["LoginID"]?.ToString();
            if (!string.IsNullOrWhiteSpace(login))
            {
                list.Add(new RecipientInfo
                {
                    LoginID = login,
                    EmployeeID = rdr["EmployeeID"] != DBNull.Value ? Convert.ToInt32(rdr["EmployeeID"]) : null,
                    Email = rdr["Email"] != DBNull.Value ? rdr["Email"]?.ToString() : null,
                    DisplayName = rdr["DisplayName"]?.ToString() ?? login
                });
            }
        }

        return list;
    }
}
