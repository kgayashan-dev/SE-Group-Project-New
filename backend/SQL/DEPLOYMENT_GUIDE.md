# SQL Deployment & Organization Guide

## 1. Script Groups
1. **Required Setup & Migrations** (`backend/SQL/*_Table_Setup.sql`, `*_Access_Setup.sql`, `*_Reconciliation.sql`, `GP_AccessList_Setup.sql`, `Master_Tables_Setup.sql`, `Master_RoleWise_Menu_Access_Setup.sql`, `Enterprise_22_Tables_Setup.sql`, `Reporting_Company_Setup.sql`, `Reports_Authorization_Correction.sql`, `Reports_Navigation_Architecture_Setup.sql`)
2. **Current Stored Procedures & Seeds** (`backend/SQL/*_StoredProcedures.sql`, `usp_InsertAuditTrail.sql`, `SystemSettings_Seed.sql`, `Notification_Seed_Data.sql`, `Reporting_Definition_Seed.sql`, `Leave_Reporting_Definition_Seed.sql`)
3. **Tests & Verification** (`backend/SQL/Diagnostics/*.sql` for ad-hoc troubleshooting; `backend/Tests/*Verifier.cs` invoked via `dotnet run -- --deploy-verify-*`)
4. **Historical / Superseded Scripts** (`backend/SQL/Archive/` — see `Archive/MANIFEST.md`)

> **Database Context Note:** Most `.sql` scripts begin with `USE [GroupProject];`. When deploying to a fresh or cloned test database with a different name, rewrite `USE [GroupProject]` to the target database name in the runner (as verified in the fresh-DB and upgrade-copy test runs).

---

## 2. Fresh Database Build Order (Dependency-Safe)
1. **Core Platform & RBAC**:
   `Master_Tables_Setup.sql` → `GP_AccessList_Setup.sql` → `Master_RoleWise_Menu_Access_Setup.sql` → `usp_InsertAuditTrail.sql` → `Session_Table_Setup.sql` → `AuditTrail_Table_Setup.sql` → `AuditTrail_Access_Setup.sql` → `SystemSettings_Table_Setup.sql` → `SystemSettings_Access_Setup.sql` → `SystemSettings_Seed.sql` → `Notification_Table_Setup.sql` → `Notification_Access_Setup.sql` → `Notification_Seed_Data.sql`
2. **HR & Organization**:
   `Department_Table_Setup.sql` → `Designation_Table_Setup.sql` → `JobLevel_Table_Setup.sql` → `Employee_Table_Setup.sql` → `WorkShift_Table_Setup.sql` → `EmployeeShiftAssignment_Table_Setup.sql` → `Holiday_Table_Setup.sql` → `Holiday_Import_Table_Setup.sql`
3. **Attendance & Leave**:
   `AttendanceProcessing_Table_Setup.sql` → `AttendanceCorrection_Table_Setup.sql` → `LeaveType_Table_Setup.sql` → `EmployeeLeaveBalance_Table_Setup.sql` → `LeaveRequest_Table_Setup.sql` → `LeaveApproval_Table_Setup.sql` → `LeaveCancellation_Table_Setup.sql`
4. **Payroll**:
   `SalaryComponent_Table_Setup.sql` → `EmployeeSalary_Table_Setup.sql` → `PayrollPeriod_Table_Setup.sql` → `PayrollSettings_Table_Setup.sql` → `PayrollProcessing_Table_Setup.sql`
5. **Compatibility Views & Reporting**:
   `Enterprise_22_Tables_Setup.sql` → `Reporting_Table_Setup.sql` → `Reporting_Access_Setup.sql` → `Reporting_Company_Setup.sql` → `Reports_Navigation_Architecture_Setup.sql` → `Reports_Authorization_Correction.sql` → `Reporting_Definition_Seed.sql` → `Leave_Reporting_Definition_Seed.sql` → `Dashboard_Birthdays_Access_Setup.sql`
6. **All Authoritative Stored Procedures** (`*_StoredProcedures.sql` in `backend/SQL/`)

---

## 3. Reviewed Live-Database Upgrade Plan (`GroupProject` — EPF/ETF & Pending Changes)
Do **not** run destructive drops. Apply these idempotent scripts in order on `GroupProject` (after taking a full backup):
1. `Employee_Table_Setup.sql` & `Employee_StoredProcedures.sql` (adds `EPFNumber`, `ETFNumber`, `IsEpfApplicable`, `IsEtfApplicable`)
2. `SalaryComponent_Table_Setup.sql` & `SalaryComponent_StoredProcedures.sql` (adds `IsEpfEligible`, `IsEtfEligible`, seeds `DED-EPF8`, `CONT-EPF12`, `CONT-ETF3`)
3. `PayrollSettings_Table_Setup.sql` & `PayrollSettings_StoredProcedures.sql` (adds EPF/ETF rate & component mapping columns)
4. `PayrollProcessing_Table_Setup.sql` & `PayrollProcessing_StoredProcedures.sql` (adds EPF/ETF snapshot columns, calculation logic, readiness checks, and `dbo.GetEpfEtfContributionReport`)
5. `Payslip_StoredProcedures.sql` (exposes EPF/ETF snapshot & membership fields on payslips)
6. Verify with `dotnet run -- --deploy-verify-salarycomponents`, `--deploy-verify-payrollsettings`, `--deploy-verify-payrollprocessing`, `--deploy-verify-payslips`.

---

## 4. Recent Changes To Apply On Every Machine (December 2026)
Run these idempotent scripts on each database (take a backup first):
1. `SystemSettings_Table_Setup.sql` → `SystemSettings_StoredProcedures.sql` → `SystemSettings_Seed.sql` (adds step-up re-authentication columns `RequireRecentAuthForSensitiveOps` / `RecentAuthWindowMinutes`; without them `/main/settings` shows "A database error occurred while processing system settings").
2. `Admin_Auth_Audit_StoredProcedures.sql`:
   - cleans up duplicate active roles in `GP_RoleWiseUsers` and creates `IX_GP_RoleWiseUsers_OneActiveRolePerUser` (one active role per user);
   - makes `InsertOrUpdateRoleWiseUsers` transactional;
   - points `GetUserRoles` / `GrantOrRevokeRoleWiseMenuAccess` at `dbo.RoleWiseMenuAccess`.
3. `Designation_Table_Setup.sql` (makes legacy `DesignationTitle` nullable).

## 5. RBAC Table Naming: `RoleWiseMenuAccess` vs `GP_RoleWiseMenuAccess`
- `dbo.RoleWiseMenuAccess` is the **only physical table**. `dbo.GP_RoleWiseMenuAccess` is a **view** over it, kept so older scripts still work.
- If a machine has `GP_RoleWiseMenuAccess` as a separate **table** (it will show up as an extra table in `sys.tables`), merge it once and replace it with the view:

```sql
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
   AND OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
    SELECT g.[RoleID], g.[AccessID], g.[IsActive], g.[AddedBy], g.[AddedDate]
    FROM [dbo].[GP_RoleWiseMenuAccess] g
    WHERE NOT EXISTS (SELECT 1 FROM [dbo].[RoleWiseMenuAccess] r
                      WHERE r.[RoleID] = g.[RoleID] AND r.[AccessID] = g.[AccessID]);
    DROP TABLE [dbo].[GP_RoleWiseMenuAccess];
END
GO
IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NULL
   AND OBJECT_ID(N'[dbo].[RoleWiseMenuAccess]', N'U') IS NOT NULL
    EXEC(N'CREATE OR ALTER VIEW [dbo].[GP_RoleWiseMenuAccess] AS SELECT * FROM [dbo].[RoleWiseMenuAccess];');
GO
```

To compare two machines, run `SELECT name, type_desc FROM sys.objects WHERE type IN ('U','V') ORDER BY name;` on both and diff the lists.
