using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using backend.HelperClasses;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Focused verification for actor display name resolution across DTOs and ConvertAnonymousType:
/// 1. Current user LoginID & UserName -> DisplayName / FullName
/// 2. Different user LoginID -> that user's DisplayName (never current user)
/// 3. System tokens -> "System"
/// 4. Unresolvable/deleted GUID -> "Unknown user" (never raw UUID)
/// 5. Live Payroll Settings, Payroll Periods, Salary Components, Holidays, Roles -> zero raw UUIDs
/// </summary>
public static class ActorDisplayResolutionVerifier
{
    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        int passed = 0;
        int failed = 0;
        var failures = new List<string>();

        void Pass(string name)
        {
            Console.WriteLine($"   [PASS] {name}");
            passed++;
        }

        void Fail(string name, string reason)
        {
            Console.WriteLine($"   [FAIL] {name} - {reason}");
            failed++;
            failures.Add($"{name}: {reason}");
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Actor Display Name Resolution Verification Suite");
        Console.WriteLine("==================================================================");

        var dba = new DBAccess(configuration);
        _ = new APIHelper(dba);

        const string currentUserGuid = "05DC726C-6DDD-4C80-A06E-05EDEDCC8CE3"; // N. Perera (admin)
        const string otherUserGuid = "7818314C-595E-4867-8D7A-DA3D4E5FE0C3";   // A. Perera (0088)
        const string unknownGuid = "11111111-2222-3333-4444-555555555555";

        // 1. Direct ResolveActorDisplayNames / ResolveActorDisplayName
        Console.WriteLine("-> Running: 1. Resolve current user, different user, system action, and unknown user...");
        try
        {
            var map = APIHelper.ResolveActorDisplayNames(new[]
            {
                currentUserGuid,
                "admin",
                otherUserGuid,
                "SYSTEM_FIX",
                "SeedScript",
                unknownGuid
            });

            if (map[currentUserGuid] != "N. Perera")
                throw new Exception($"Expected 'N. Perera' for {currentUserGuid}, got '{map[currentUserGuid]}'");
            if (map["admin"] != "N. Perera")
                throw new Exception($"Expected 'N. Perera' for 'admin', got '{map["admin"]}'");
            if (map[otherUserGuid] != "A. Perera")
                throw new Exception($"Expected 'A. Perera' for {otherUserGuid}, got '{map[otherUserGuid]}'");
            if (map["SYSTEM_FIX"] != "System" || map["SeedScript"] != "System")
                throw new Exception("Expected 'System' for system actor tokens.");
            if (map[unknownGuid] != "Unknown user")
                throw new Exception($"Expected 'Unknown user' for {unknownGuid}, got '{map[unknownGuid]}'");
            if (APIHelper.ResolveActorDisplayName(null) != null)
                throw new Exception("Expected null for null actor.");

            Pass("1. Resolve current user, different user, system action, and unknown user");
        }
        catch (Exception ex)
        {
            Fail("1. Resolve current user, different user, system action, and unknown user", ex.Message);
        }

        // 2. ConvertAnonymousType resolves all *By columns without leaking UUIDs
        Console.WriteLine("-> Running: 2. ConvertAnonymousType resolves CreatedBy/UpdatedBy/FinalizedBy/ReviewedBy/ReopenedBy...");
        try
        {
            var dt = new DataTable();
            dt.Columns.Add("CreatedBy", typeof(string));
            dt.Columns.Add("UpdatedBy", typeof(string));
            dt.Columns.Add("ApprovedBy", typeof(string));
            dt.Columns.Add("FinalizedBy", typeof(string));
            dt.Columns.Add("ReviewedBy", typeof(string));
            dt.Columns.Add("ReopenedBy", typeof(string));
            dt.Rows.Add(currentUserGuid, otherUserGuid, "SYSTEM_SEED", unknownGuid, "SeedScript", otherUserGuid);

            var rows = APIHelper.ConvertAnonymousType(dt);
            var dict = (IDictionary<string, object?>)rows[0];
            if (!Equals(dict["CreatedBy"], "N. Perera")) throw new Exception($"CreatedBy: {dict["CreatedBy"]}");
            if (!Equals(dict["UpdatedBy"], "A. Perera")) throw new Exception($"UpdatedBy: {dict["UpdatedBy"]}");
            if (!Equals(dict["ApprovedBy"], "System")) throw new Exception($"ApprovedBy: {dict["ApprovedBy"]}");
            if (!Equals(dict["FinalizedBy"], "Unknown user")) throw new Exception($"FinalizedBy: {dict["FinalizedBy"]}");
            if (!Equals(dict["ReviewedBy"], "System")) throw new Exception($"ReviewedBy: {dict["ReviewedBy"]}");
            if (!Equals(dict["ReopenedBy"], "A. Perera")) throw new Exception($"ReopenedBy: {dict["ReopenedBy"]}");

            Pass("2. ConvertAnonymousType resolves CreatedBy/UpdatedBy/FinalizedBy/ReviewedBy/ReopenedBy");
        }
        catch (Exception ex)
        {
            Fail("2. ConvertAnonymousType resolves CreatedBy/UpdatedBy/FinalizedBy/ReviewedBy/ReopenedBy", ex.Message);
        }

        // 3. Live database check: Payroll Settings, Payroll Periods, Salary Components, Holidays, Roles
        Console.WriteLine("-> Running: 3. Verify live Payroll Settings & related SP outputs contain zero raw UUIDs...");
        try
        {
            using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();

            // Check GP_PayrollSettings via ResolveActorDisplayNames (same path as PayrollSettingsController)
            var dtSettings = dba.GetData("dbo.GetPayrollSettingsList", Array.Empty<SqlParameter>());
            if (dtSettings != null && dtSettings.Rows.Count > 0)
            {
                var actorMap = APIHelper.ResolveActorDisplayNames(
                    dtSettings.Rows.Cast<DataRow>().SelectMany(r => new[]
                    {
                        r["CreatedBy"]?.ToString(),
                        r["UpdatedBy"]?.ToString()
                    }));
                foreach (DataRow r in dtSettings.Rows)
                {
                    var cb = APIHelper.ResolveActorDisplayName(r["CreatedBy"]?.ToString(), actorMap);
                    var ub = APIHelper.ResolveActorDisplayName(r["UpdatedBy"]?.ToString(), actorMap);
                    if (Guid.TryParse(cb, out _) || Guid.TryParse(ub, out _))
                        throw new Exception($"Raw UUID found in PayrollSettings: CreatedBy={cb}, UpdatedBy={ub}");
                }
            }

            // Check ConvertAnonymousType-backed lists (Periods, SalaryComponents, Holidays, Roles)
            string[] procs = { "dbo.GetPayrollPeriods", "dbo.GetSalaryComponents", "dbo.GetHolidayList", "dbo.GetUserRoles" };
            foreach (var proc in procs)
            {
                using var cmdCheck = new SqlCommand("SELECT OBJECT_ID(@P, 'P')", conn);
                cmdCheck.Parameters.AddWithValue("@P", proc);
                if (await cmdCheck.ExecuteScalarAsync() == DBNull.Value) continue;

                var dtProc = dba.GetData(proc, Array.Empty<SqlParameter>());
                if (dtProc == null) continue;
                var converted = APIHelper.ConvertAnonymousType(dtProc);
                foreach (IDictionary<string, object?> row in converted)
                {
                    foreach (var kv in row.Where(k => k.Key.EndsWith("By", StringComparison.OrdinalIgnoreCase)))
                    {
                        var val = kv.Value?.ToString();
                        if (!string.IsNullOrEmpty(val) && Guid.TryParse(val, out _))
                            throw new Exception($"Raw UUID leaked in {proc}.{kv.Key}: {val}");
                    }
                }
            }

            Pass("3. Verify live Payroll Settings & related SP outputs contain zero raw UUIDs");
        }
        catch (Exception ex)
        {
            Fail("3. Verify live Payroll Settings & related SP outputs contain zero raw UUIDs", ex.Message);
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Actor Display Name Resolution Suite Complete: {passed} Passed, {failed} Failed");
        Console.WriteLine("==================================================================");
        if (failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in failures) Console.WriteLine($"  - {f}");
        }

        return failed > 0 ? 1 : 0;
    }
}
