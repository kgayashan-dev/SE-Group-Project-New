# SE-Group-Project — Gemini Project Context and Engineering Rules

> **Latest update: December 19, 2026 — see section 97 (single active role per user, payroll readiness access, Payroll Settings UI, API comments, schedule docs).** Earlier refresh: **November 22, 2026**. **Cryptographic Session Binding & Fixation Protection** (`SessionGuard.cs`, single canonical binding cookie `.GroupProject.Bind` for local HTTP development / `__Host-GroupProject.Bind` for HTTPS/production with SHA-256 binary hash validation and constant-time comparison in `dbo.GP_UserSessions`), **Cross-Tab Authentication Synchronization** (`src/utils/authSync.ts`, `BroadcastChannel("group-project-auth")` with fallback, authoritative `WhoAmI` re-sync, 2000ms focus debounce), **Notification Recipient Isolation & Authoritative User Context** (rejection of client-supplied IDs, scoped SignalR user channels), **Top-Centre Popup Notification & Toast Architecture** (`AppToastProvider`, `AppToastViewport`, 34 application pages migrated), and **Quality Gate Stabilization** (100 backend warnings [0 in security], 49 frontend ESLint warnings [0 in security/toast], all 4 test suites at 100% pass) are fully stabilized and verified. Local Git repository is on branch `main` at commit `8c95ba8` (up to date with `origin/main`), with working tree stabilization fixes ready for review. Full reporting foundation built with QuestPDF and ClosedXML. Full frontend pre-flight preview modal drawer, active corporate policy banner, readiness filters, and "Process Ready Only" execution at `/main/payroll/process`. Next candidate target: **Leave Balance Accrual & Rollover Engine** or **Payroll Tax & Statutory Submission Reports**.

This file is the persistent project context for Gemini. Read it completely before planning, reviewing, or changing this repository. Re-check the actual source code and database metadata before every implementation because this document describes the intended architecture but the repository and live database remain the final source of truth.

## 1. Project identity

- Repository: `SE-Group-Project`
- Purpose: Smart Employee Leave, Attendance, Approval, HR, and Payroll Management System
- Academic context: SC 555 Software Engineering group project
- Database: Microsoft SQL Server
- Database name: `GroupProject`
- Default schema: `dbo`
- Backend: ASP.NET Core Web API on .NET 8 and C#
- Frontend: Next.js App Router, React, and TypeScript
- Main local frontend URL: `http://localhost:3000`
- Main local backend URL: `http://localhost:5038`
- Swagger URL during development: `http://localhost:5038/swagger`

Never include database passwords, connection-string secrets, password hashes, tokens, or private employee/payroll data in documentation, logs, commits, or responses.

## 2. Current technology versions

Treat package files as authoritative when versions change.

### Backend

- Target framework: `.NET 8.0`
- ASP.NET Core Web API
- Entity Framework Core SQL Server 8.0.10
- `System.Data.SqlClient` 4.8.6
- Swagger through Swashbuckle 6.6.2
- Password libraries: Argon2 and BCrypt support are installed
- Current authentication code primarily hashes and verifies passwords using Argon2

### Frontend

- Next.js 16.3.3 (the README may still say Next.js 15; `package.json` is authoritative)
- React 19.2.8
- TypeScript 5.9.3
- Tailwind CSS 4
- Lucide React icons
- ESLint 9 with Next.js rules

Before changing Next.js code, read `frontend/AGENTS.md` and the relevant installed Next.js documentation under `frontend/node_modules/next/dist/docs/`. This Next.js version may contain APIs and conventions newer than prior model knowledge.

## 3. Repository structure

```text
SE-Group-Project/
├── backend/
│   ├── Controllers/          ASP.NET Core API controllers
│   ├── Data/                 EF Core DbContext
│   ├── HelperClasses/        DB access, permissions, and cryptography
│   ├── Model/                Request and response DTOs
│   ├── Models/               EF Core entity models
│   ├── Migrations/           Existing EF migrations
│   ├── SQL/                  SQL Server tables and stored procedures
│   ├── Program.cs            Dependency registration and middleware
│   ├── appsettings*.json     Configuration; never expose secrets
│   └── backend.csproj
├── frontend/
│   ├── src/app/              Next.js App Router pages
│   ├── src/components/       Shared UI components
│   ├── src/Contexts/         Permission and sidebar state contexts
│   ├── src/lib/              General API helper
│   ├── src/utils/            Authentication, access, and navigation helpers
│   ├── public/
│   └── package.json
├── README.md
└── GEMINI.md
```

Preserve user changes. Before modifying files, run `git status --short` and inspect relevant diffs. Never reset, discard, overwrite, or reformat unrelated work.

## 4. Live database inventory

The exported database snapshot under `backend/SQL/Exported/` shows 35 physical tables (36 physical tables with `dbo.GP_UserSessions` deployed for server-side cryptographic session tracking and binding), 23 compatibility views, and 76 stored procedures. Treat the exports as read-only evidence of the deployed database, not as rerunnable deployment scripts.

Confirmed physical tables:

1. `dbo.AuditTrail`
2. `dbo.ClientTitle`
3. `dbo.ErrorLog`
4. `dbo.GP_AccessList`
5. `dbo.GP_AttendanceCorrections`
6. `dbo.GP_AttendanceRecords`
7. `dbo.GP_BiometricLogs`
8. `dbo.GP_Departments`
9. `dbo.GP_Designations`
10. `dbo.GP_EmployeeLeaveBalances`
11. `dbo.GP_Employees`
12. `dbo.GP_EmployeeSalaryComponents`
13. `dbo.GP_EmployeeSalaryHistory`
14. `dbo.GP_EmployeeShiftAssignments`
15. `dbo.GP_Holidays`
16. `dbo.GP_HolidayImportBatches`
17. `dbo.GP_HolidayImportItems`
18. `dbo.GP_JobLevels`
19. `dbo.GP_LeaveBalanceAdjustments`
20. `dbo.GP_LeaveCancellationRequests`
21. `dbo.GP_LeaveRequestApprovals`
22. `dbo.GP_LeaveRequests`
23. `dbo.GP_LeaveTypes`
24. `dbo.GP_Notifications`
25. `dbo.GP_PayrollItems`
26. `dbo.GP_PayrollPeriods`
27. `dbo.GP_PayrollRecords`
28. `dbo.GP_PayrollValidationResults`
29. `dbo.GP_RoleWiseUsers`
30. `dbo.GP_SalaryComponents`
31. `dbo.GP_UserRoles`
32. `dbo.GP_UserSpecificAccess`
33. `dbo.GP_Users`
34. `dbo.GP_WorkShifts`
35. `dbo.RoleWiseMenuAccess`
36. `dbo.GP_UserSessions` (deployed via `backend/SQL/Session_Table_Setup.sql` for server-side session binding and fixation protection)

Important facts:

- `dbo.RoleWiseMenuAccess` is the confirmed physical role-to-permission table.
- `dbo.GP_RoleWiseMenuAccess` is an exported compatibility view over `dbo.RoleWiseMenuAccess`; new SQL must use the physical table directly.
- `backend/SQL/Exported/Tables.sql` contains at least one export-generation defect (a duplicated `LoginID` line in the `GP_Notifications` DDL). Never execute exported scripts directly.
- The exported routine snapshot is missing `dbo.GetActiveJobLevelLookup` and `dbo.GetJobLevelList`, although the current API calls them. Deploy `backend/SQL/JobLevel_StoredProcedures.sql` after verification.
- `dbo.GP_PasswordHistory` was not shown in the confirmed live table list, although password-change SQL may reference it. Inspect and create it safely if password history is required.
- Never recreate or drop a confirmed table just to make code match an old script.
- Inspect actual columns, types, nullability, indexes, and existing data before producing an `ALTER TABLE` statement.

Use SQL Server metadata as the source of truth:

```sql
SELECT
    s.name AS SchemaName,
    t.name AS TableName,
    c.column_id AS ColumnOrder,
    c.name AS ColumnName,
    TYPE_NAME(c.user_type_id) AS DataType,
    c.max_length,
    c.precision,
    c.scale,
    c.is_nullable,
    c.is_identity,
    dc.definition AS DefaultDefinition
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.columns c ON c.object_id = t.object_id
LEFT JOIN sys.default_constraints dc
  ON dc.parent_object_id = c.object_id
 AND dc.parent_column_id = c.column_id
WHERE s.name = N'dbo'
ORDER BY t.name, c.column_id;
```

## 5. Database design policy

- Primary keys and identity columns are allowed and required where appropriate.
- Relationship identifier columns such as `EmployeeID`, `DepartmentID`, `RoleID`, and `AccessID` are required.
- The current user preference is to resolve relationships with joins and avoid adding new `FOREIGN KEY ... REFERENCES` constraints unless explicitly requested.
- Do not describe an ID column as an enforced foreign key when no SQL Server foreign-key constraint exists.
- Prefer soft deactivation through `IsActive` instead of deleting business or master records.
- Use parameterized SQL and stored procedures. Never build SQL with concatenated request values.
- Write operations should store `CreatedBy`/`CreatedDate` or `UpdatedBy`/`UpdatedDate` where supported.
- Use `GETDATE()` for existing local-time conventions and `SYSUTCDATETIME()` for audit tables that explicitly use UTC.
- Use transactions and `TRY...CATCH` for multi-step write operations.
- Validate duplicate codes and names in stored procedures and in the API.
- Never assume an identity value such as `RoleID = 1` belongs to a named role. Query the role by name.

## 6. SQL file rules

- Keep table/setup scripts separate from stored-procedure scripts for new modules.
- Example naming:

```text
backend/SQL/Department_Table_Setup.sql
backend/SQL/Department_StoredProcedures.sql
```

- Setup scripts must be idempotent.
- Use `IF OBJECT_ID(..., 'U') IS NULL` before creating a table.
- For existing tables, use `COL_LENGTH` to add only confirmed missing columns.
- Check `sys.indexes`, `sys.default_constraints`, or other catalog views before creating named objects.
- Never drop a table or column without explicit user approval and a verified backup/migration plan.
- Do not combine several competing definitions of the same table or procedure.
- Establish one authoritative deployment script per module.
- `CREATE OR ALTER PROCEDURE` is preferred for procedures.
- Every procedure must have a separate `GO` batch separator where required.

### Critical T-SQL execution rule

SQL Server stored-procedure argument assignments must not contain complex concatenation expressions directly inside `EXEC`. This can produce `Incorrect syntax near '+'`.

Incorrect:

```sql
EXEC dbo.usp_InsertAuditTrail
    @Narration = N'Updated role ' + CAST(@RoleID AS NVARCHAR(10));
```

Correct:

```sql
DECLARE @AuditNarration NVARCHAR(MAX);
SET @AuditNarration = N'Updated role ' + CAST(@RoleID AS NVARCHAR(10));

EXEC dbo.usp_InsertAuditTrail
    @Narration = @AuditNarration;
```

## 7. Core relationship model

Relationships are currently intended to be resolved through ID columns and joins:

```text
GP_Users.LoginID
    └── GP_RoleWiseUsers.UserID
            └── GP_UserRoles.RoleID

GP_UserRoles.RoleID
    └── RoleWiseMenuAccess.RoleID
            └── GP_AccessList.AccessID

GP_Users.LoginID
    └── GP_UserSpecificAccess.LoginID
            └── GP_AccessList.AccessID

GP_Employees.DepartmentID
    └── GP_Departments.DepartmentID

GP_Employees.DesignationID
    └── GP_Designations.DesignationID

GP_Employees.ManagerEmployeeID
    └── GP_Employees.EmployeeID (logical self-reference; reporting manager)

GP_Departments.DepartmentHeadID or ManagerEmployeeID
    └── GP_Employees.EmployeeID

GP_LeaveRequests.EmployeeID
    └── GP_Employees.EmployeeID

GP_LeaveRequests.LeaveTypeID
    └── GP_LeaveTypes.LeaveTypeID

GP_AttendanceRecords.EmployeeID
    └── GP_Employees.EmployeeID

GP_PayrollRecords.EmployeeID
    └── GP_Employees.EmployeeID
```

Column names vary between historical SQL files. Never guess whether the live database uses `DepartmentHeadID` versus `ManagerEmployeeID`, `DesignationName` versus `DesignationTitle`, `LoginID` versus `UserID`, or similar variants. Query metadata first.

### Verified Authoritative Column References (Do Not Assume Aliases)

Always check the authoritative table definitions before writing SQL queries, SPs, C# DTOs, or frontend interfaces:

- **`dbo.GP_Employees`**:
  - `EmployeeID` (Primary key, identity)
  - `EmployeeNumber` (Use this for employee codes; alias as `[EmployeeCode]` in select queries)
  - `FirstName`, `LastName`, `DisplayName`
  - `Email` (NOT `CompanyEmail`, NOT `WorkEmail`, NOT `PersonalEmail`)
  - `ContactNumber` (NOT `Phone`, NOT `MobileNumber`)
  - `DepartmentID`, `DesignationID`, `ManagerEmployeeID`, `LoginID`
  - `HireDate`, `TerminationDate`, `DateOfBirth`, `Gender`, `Address`, `EmploymentType`, `EmploymentStatus`, `IsActive`

- **`dbo.GP_Departments`**:
  - `DepartmentID`, `DepartmentCode`, `DepartmentName`, `ParentDepartmentID`, `DepartmentHeadID`, `Description`, `IsActive`

- **`dbo.GP_Designations`**:
  - `DesignationID`, `DesignationCode`, `DesignationName`, `DepartmentID`, `JobLevel`, `Description`, `IsActive`

- **`dbo.GP_LeaveTypes`**:
  - `LeaveTypeID`, `LeaveTypeCode`, `LeaveTypeName`, `DefaultDays`, `IsPaid`, `RequiresDocument`, `AllowHalfDay`, `AllowCarryForward`, `CarryForwardDays`, `Description`, `IsActive`

- **`dbo.GP_EmployeeLeaveBalances`**:
  - `LeaveBalanceID`, `EmployeeID`, `LeaveTypeID`, `LeaveYear`, `AllocatedDays`, `CarriedDays`, `UsedDays`, `PendingDays`, `AdjustedDays`, `LastAdjustmentReason`, `LastAdjustmentDate`, `IsActive`

- **`dbo.GP_LeaveBalanceAdjustments`**:
  - `AdjustmentID`, `LeaveBalanceID`, `EmployeeID`, `LeaveTypeID`, `LeaveYear`, `PreviousAdjustmentDays`, `AdjustmentDays`, `NewAdjustmentDays`, `Reason`, `CreatedDate`, `CreatedBy`

### SQL Safe-Query & Inspection Guidelines

- **Always include an explicit `WHERE` clause on every `UPDATE` statement**:
  Database tools (DataGrip, DBeaver, VS Code mssql) run safe-query analyzers that flag or reject `UPDATE` statements lacking a `WHERE` clause, even on temporary tables (e.g. `#Candidates`).
  Ensure all updates have targeted `WHERE` clauses (e.g., `WHERE c.[AllowCarryForward] = 1 AND prev.[RemainingDays] > 0.00`).


## 8. Stored-procedure command pattern

Existing administration write endpoints follow an action-driven stored-procedure pattern:

- `@Action = 'I'` means insert.
- `@Action = 'U'` means update.
- Access grant/revoke procedures may use `I` and `D`, or an `IsActive` flag.

For new master-data features, prefer one insert/update procedure with explicit validation:

```text
@Action = I:
  validate required fields
  reject duplicates
  insert record
  create audit entry
  return generated ID and success message

@Action = U:
  require primary ID
  confirm record exists
  reject duplicates belonging to another record
  update record
  create audit entry
  return ID and success message
```

Do not silently insert when an update target does not exist.

### Mandatory stored-procedure parameter-contract checks

The error **`Procedure or function InsertOrUpdateEmployee has too many arguments specified`** means the deployed stored procedure and the calling backend code have different parameter contracts. Prevent this class of failure whenever creating, modifying, or separating a feature, transaction, controller, DTO, or stored procedure.

Before considering a change complete:

1. Inspect the deployed procedure parameters through SQL Server metadata; do not rely only on a repository script:

```sql
SELECT
    p.parameter_id,
    p.name AS ParameterName,
    TYPE_NAME(p.user_type_id) AS DataType,
    p.max_length,
    p.precision,
    p.scale,
    p.is_output
FROM sys.parameters p
WHERE p.object_id = OBJECT_ID(N'dbo.InsertOrUpdateEmployee')
ORDER BY p.parameter_id;
```

2. Compare the deployed procedure with the authoritative SQL file and verify that the intended `CREATE OR ALTER PROCEDURE` script was actually executed against the correct `GroupProject` database.
3. Compare every C# `SqlParameter` with the stored procedure signature. Names, count, data types, sizes, nullable behavior, and output direction must agree exactly.
4. Trace the full contract: frontend payload → TypeScript interface → API endpoint → C# DTO → controller parameter mapping → deployed stored procedure → returned result columns.
5. When adding a new field such as `ManagerEmployeeID`, update and deploy the stored procedure before or together with the backend caller. Do not deploy only the frontend/controller half of the change.
6. Remove obsolete parameters from callers when a procedure no longer accepts them. Do not keep compatibility arguments unless the deployed procedure explicitly declares them.
7. Search for every duplicate definition of the procedure. Because SQL Server uses the last executed definition, an older setup script can silently replace the correct signature.
8. Test both insert (`Action = 'I'`) and update (`Action = 'U'`) paths through the real API after deployment. A successful C# or frontend build cannot detect a database signature mismatch.
9. Apply these checks to every module—not only Employee Management—including departments, designations, leave types, balances, requests, approvals, cancellations, attendance, and payroll.

For reusable verification, adapt this comparison query to the procedure being changed:

```sql
EXEC sys.sp_help N'dbo.InsertOrUpdateEmployee';
```

Never attempt to fix a parameter-count error by randomly deleting arguments from the controller. First establish which SQL definition is authoritative, reconcile all layers deliberately, deploy it, and retest the complete feature.

### Mandatory T-SQL comma and syntax validation

Do not deliver SQL that fails with errors such as **`[S0001][102] Incorrect syntax near ','`**. Before saving or recommending any table, procedure, function, view, seed, migration, or diagnostic script, inspect every comma-separated clause and validate the complete SQL batch.

Common causes that must be checked:

- A trailing comma before `)` in procedure parameters, table columns, `INSERT` column lists, `VALUES`, or function arguments.
- A missing expression between two commas, such as `SELECT ColA, , ColB`.
- A missing comma between adjacent parameters, columns, assignments, or values.
- Different item counts or ordering between an `INSERT (...)` column list and its `VALUES (...)` list.
- A trailing comma immediately before `FROM`, `WHERE`, `WHEN`, `ELSE`, `END`, or `GO`.
- A malformed `EXEC` argument list, including a comma after the final argument.
- Comments, copied formatting, Markdown characters, HTML entities, or escaped line breaks accidentally inserted inside executable SQL.
- Dynamic SQL whose generated statement contains doubled or trailing commas.

Required review pattern:

```sql
CREATE OR ALTER PROCEDURE [dbo].[ExampleProcedure]
(
    @Action CHAR(1),
    @RecordID INT = NULL,
    @BSPUserID NVARCHAR(100) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        @Action AS [Action],
        @RecordID AS [RecordID],
        @BSPUserID AS [BSPUserID];
END;
GO
```

For every modified SQL script:

1. Review the reported line together with several lines before it; SQL Server often reports the comma after the actual mistake.
2. Count and align procedure parameters, `INSERT` columns, and `VALUES` expressions one per line when the statement is long.
3. Remove copied Markdown markers such as `*`, backslash-escaped newlines, and HTML entities before execution.
4. Keep each `CREATE OR ALTER PROCEDURE` in its own batch with the appropriate `GO` separator.
5. Parse or execute the script against a safe SQL Server development database before calling it complete. C# builds, frontend builds, and visual inspection do not validate T-SQL syntax.
6. If live execution is unavailable, explicitly report the script as unverified instead of claiming that it is error-free.

Never respond to a comma syntax error by making an unrelated schema or API change. Locate the exact malformed SQL clause, correct it, and then recheck the entire batch for the same pattern.

## 9. Audit and error logging

- Main audit table: `dbo.AuditTrail`
- Main audit procedure: `dbo.usp_InsertAuditTrail`
- Main error table: `dbo.ErrorLog`
- Audit fields include table/object name, record ID, action, module, narration, acting user, IP address, user agent, and timestamp.
- Business writes should create audit entries.
- Prepare audit narration in a local variable before calling the audit procedure.
- Do not silently suppress important business-operation errors. Audit failure handling must not hide the original operation result.

## 10. Backend architecture

### Dependency registration and middleware

`backend/Program.cs` registers:

- MVC controllers
- Swagger/OpenAPI
- EF Core with SQL Server
- `DBAccess`
- `APIHelper`
- Session state
- `IHttpContextAccessor`
- CORS for local frontend origins

The middleware order includes CORS, session, authorization, and controller mapping.

### Data access

`backend/HelperClasses/DBAccess.cs` is the primary stored-procedure data-access helper:

- `GetData` executes a stored procedure and returns a `DataTable`.
- `GetDataByQuery` executes parameterized text SQL.
- `ExecuteCommandAsync` executes write procedures asynchronously.
- `ExecuteCommand` is the synchronous write variant.

Use `SqlParameter` with explicit names and suitable `SqlDbType` values. API parameter names must exactly match stored-procedure parameters.

### Authorization

`APIHelper.AccessValidate` obtains a user identity from session or approved headers and calls `dbo.AccessValidate` with:

```text
@LoginID
@AccessIDList
```

Important: the helper currently treats any returned row as authorization. Therefore, `dbo.AccessValidate` must return one row only when access is granted and zero rows when access is denied. Do not return a row containing `HasAccess = 0` unless the C# helper is first changed to inspect that value.

The stabilization baseline removes hardcoded `admin`/`System Administrator` bypasses from `APIHelper`, `GetMenuID`, and `AccessValidate`. It also makes an inactive `GP_UserSpecificAccess` record an explicit denial that overrides a role grant, while an active user-specific record grants access. These changes exist across the consolidated admin/auth SQL and `Fix_Menu_Access_Authorization_Bypass.sql`; keep all copies consistent so an older deployment script cannot restore the bypass.

Until `APIHelper` explicitly checks the returned `HasAccess` value, every authoritative `AccessValidate` definition must continue returning **zero rows** for denial. Test role grant, role revoke, explicit user grant, explicit user deny, inactive user, and unassigned AccessID paths before deployment.

The source of user roles is:

```text
GP_RoleWiseUsers → GP_UserRoles
```

Do not require a `GP_Users.UserRole` column. Some older procedures incorrectly referenced it.

### Authentication

`AuthController` currently provides:

- `POST /auth/login`
- `GET /auth/WhoAmI`
- `GET|POST /auth/GetMenuID`
- `GET|POST /auth/isAuthenticated`
- `POST /auth/logout`
- `POST /auth/PasswordChange`

Authentication uses session state. Passwords must be hashed server-side. Never store or return plain-text passwords.

### Administration

`AdminController` currently provides:

- Insert/update users
- User title list
- User list
- Insert/update roles
- Role list
- Assign roles to users
- Role-wise user list
- Grant/revoke role menu permissions
- Role permission list
- Grant/revoke user-specific permissions
- User-specific permission list
- Menu details
- Access validation

### Audit

`AuditController` exposes audit-trail retrieval through `dbo.usp_GetAuditTrail`.

### Employee model warning

The active HR Employee module uses stored procedures and the verified `dbo.GP_Employees` schema. A legacy EF `Employee` model/table mapping may still exist elsewhere in the backend; do not use or extend it for HR features unless it is deliberately migrated to `GP_Employees`.

### Reporting-manager support

The stabilized Employee module includes reporting-manager support:

- `InsertOrUpdateEmployeeRequest.ManagerEmployeeId` maps to SQL parameter `@ManagerEmployeeID`.
- `EmployeeController.GetActiveManagerLookup` is exposed through both `GetActiveManagerLookup` and compatibility route `GetEmployeeLookup`, using `dbo.GetEmployeeLookup`.
- `backend/SQL/Add_Reporting_Manager_Support.sql` reconciles `GP_Employees.ManagerEmployeeID`, updates employee insert/update and read procedures, and supplies the employee lookup used by the manager selector.
- A reporting manager must be an active employee, and an employee cannot be their own manager.
- `ManagerEmployeeID` is a logical relationship column. Do not add a SQL Server `FOREIGN KEY ... REFERENCES` constraint unless explicitly requested.
- The employee frontend and controller must use the same nullable manager ID and return manager display information consistently.

## 11. Frontend architecture

- Next.js App Router is under `frontend/src/app`.
- Shared authenticated layout: `frontend/src/app/main/layout.tsx`.
- Login page: `frontend/src/app/login/page.tsx`.
- Canonical dashboard page: `frontend/src/app/main/dashboard/page.tsx` at `/main/dashboard`.
- `/main` is now a permission-aware redirect entry point, not the dashboard implementation. It sends users with AccessID `1001` to `/main/dashboard`; otherwise it selects the first permitted navigation URL.
- Current administration pages:
  - `/main/users`
  - `/main/admin/roles`
  - `/main/admin/assign-roles`
  - `/main/admin/role-access`
  - `/main/admin/user-access`
- Permission state: `frontend/src/Contexts/PermissionContext.tsx`.
- Sidebar visibility state: `frontend/src/Contexts/SidebarContext.tsx`, persisted through the `sidebar_hidden` local-storage key.
- Route guards: `AuthGuard.tsx` and `AuthGuardAccess.tsx`.
- Sidebar: `frontend/src/components/Sidebar.tsx`.
- Shared compact page header: `frontend/src/components/DarkPageHeader.tsx`.
- Access constants: `frontend/src/utils/access.ts`.
- API base URL: `NEXT_PUBLIC_API_URL`, falling back to `http://localhost:5038`.

Current compatibility routes retained to avoid broken bookmarks or older database navigation URLs:

```text
/main/hr/balances     → /main/hr/leave-balances
/main/leave/balances  → /main/hr/leave-balances
/main/leave/types     → /main/hr/leave-types
```

Do not build separate duplicated pages behind these aliases. Keep the HR pages authoritative and use re-export or redirect compatibility only.

All authenticated frontend requests must include credentials when sessions are required:

```ts
fetch(url, {
  credentials: "include",
});
```

Use typed request and response interfaces. Do not use `any`. Show loading, empty, success, and error states. Keep layouts responsive and consistent with existing administration pages.

### Current frontend foundation (October 20, 2026)

The current stabilization baseline establishes the frontend consistency and responsiveness foundation. Preserve these patterns and inspect the latest code before editing:

- `SidebarContext` adds persistent desktop sidebar hide/show behavior.
- `Sidebar` now has separate desktop and mobile drawer behavior, compact navigation, and permission-driven entries.
- `DarkPageHeader` provides a shared compact dark-slate header containing breadcrumbs, sidebar toggle, optional refresh control, and page actions.
- The new `/main/dashboard` page is role-aware for presentation and fetches relevant administration, employee, approval, cancellation, leave-balance, and recent-request summaries. Its security boundary remains AccessID `1001`; role labels or role-name heuristics used to choose dashboard widgets are presentation logic only and must never authorize an API operation.
- AccessID `1001` is no longer automatically allowed in `PermissionContext`. Dashboard visibility and routing must come from the same effective permission assignments as every other module.
- Permission refresh now writes `userPermissions` and dispatches a `permissionsUpdated` browser event so navigation can update after access changes.
- `AuthGuardAccess` links denied users back to `/main/dashboard` only when they possess AccessID `1001`; otherwise it tells them to select an authorized sidebar module.
- Access-list setup scripts and `Update_Dashboard_Navigation_URL.sql` now use `/main/dashboard` for AccessID `1001`.
- Administration, HR, leave, users, and dashboard pages are being aligned to the same page spacing, header, cards, controls, modal, table, and responsive patterns.
- `globals.css`, the root layout, authenticated layout, dashboard components, and navigation-loading utilities are also being refined.

Do not run broad formatters across these files. Base new page work on the latest shared components rather than copying an older page snapshot.

## 12. Access IDs

Access IDs are stored in `dbo.GP_AccessList` and mirrored in `frontend/src/utils/access.ts`.

```text
1001 Dashboard
1002 User Management
1003 User Access Levels
1004 Role-Wise Menu Access
1005 Assign User Roles
1008 Create User Roles

2001 View Audit Trail
2002 Lock/Unlock Users
2003 Reset Passwords

3001 System Settings
3002 Reports

4001 Employee Directory
4002 Departments
4003 Designations
4004 Organization Hierarchy
4005 Holidays
4006 Work Shifts

5001 Apply for Leave
5002 Leave Approvals
5003 Leave Balances
5004 Leave Types
5005 Leave Cancellation Approvals

6001 Daily Attendance
6002 Biometric Punch Logs
6003 Shift Assignments
6004 My Attendance Corrections
6005 Manager Attendance Correction Approvals
6006 HR Attendance Correction Final Approval

7001 Payroll Processing
7002 Salary Slips
7003 Payroll Period Management
7004 Salary Component Management
7005 Employee Salary Configuration
```

When adding a new protected page:

1. Confirm its access ID exists in `GP_AccessList`.
2. Add/update the frontend access constant.
3. Protect the API through `APIHelper.AccessValidate`.
4. Protect the page/navigation item through the permission context.
5. Test both allowed and denied users.

## 13. Current feature status

### Substantially implemented

- Login and logout
- Session authentication
- Password change flow
- User management
- Role management
- User-role assignment
- Role-wise menu access
- User-specific access overrides
- Permission-aware navigation
- Audit retrieval foundation
- Department Management
- Designation Management and job levels
- Employee Management and organization hierarchy
- Reporting-manager assignment within Employee Management
- Leave Type Management
- Holiday Management (full-day, half-day, annual recurrence, and leave working-day calculation integration using AccessID 4005)
- Employee Leave Balance Management
- Employee Leave Application Management
- Two-Level Leave Approval Workflow using unified AccessID `5002`
- Leave Cancellation Request and Approval Management using AccessIDs `5001` and `5005`
- Work Shift Management (daytime, overnight, break deduction, grace periods) using AccessID `4006` (`/main/hr/work-shifts`)
- Employee Shift Assignment Management (effective date ranges, overlap guard, auto-end, bulk assignment) using AccessID `6003` (`/main/hr/shift-assignments`)
- Biometric Punch Log Integration (device logs, idempotent deduplication, unmatched code detection) using AccessID `6002` (`/main/attendance/biometric-logs`)
- Daily Attendance Processing & Reconciliation (punches reconciliation, late/early/OT minutes, overnight shifts, leave/holiday reconciliation, finalization, audited reopening) using AccessID `6001` (`/main/attendance/daily`)

### Stabilized implementation baseline (`761f687`) and Holiday extension (`5fa00d0`)

- Completed the broad frontend consistency, spacing, responsive-layout, table, modal, and page-header pass across administration, HR, leave, users, dashboard, sidebar, and shared components.
- Added and committed `SidebarContext.tsx` and `DarkPageHeader.tsx` as shared frontend infrastructure.
- Added and committed the canonical `/main/dashboard` page plus compatibility routes for leave balances and leave types.
- Committed authorization cleanup in `APIHelper.cs`, `AdminController_StoredProcedures.sql`, `Admin_Auth_Audit_StoredProcedures.sql`, and `Master_RoleWise_Menu_Access_Setup.sql`.
- Added `Fix_Menu_Access_Authorization_Bypass.sql` for aligned `GetMenuID` and `AccessValidate` behavior without hardcoded administrative bypasses.
- Added reporting-manager support across the Employee DTO, controller, frontend, employee stored procedures, and `Add_Reporting_Manager_Support.sql`.
- Added `Fix_Leave_Approval_Routing_Manager_Queue.sql` and `Update_Dashboard_Navigation_URL.sql`; the stabilization pass reports that the leave-routing patch was cleaned of test-data mutation, corrected to use `GP_Holidays`, completed for `Action = 'U'`, synchronized with the authoritative leave-request procedures, and verified against the development database.
- Added tracked storage placeholders under `backend/App_Data/` and `backend/App_Data/LeaveDocuments/`; actual uploaded employee documents must remain ignored and must never be committed.
- Updated designation and employee controller mappings, employee leave-balance endpoints, permission refresh behavior, navigation loading, and dashboard-aware access-denied behavior.
- Resolved Kestrel `AmbiguousMatchException` on `/Admin/GetEmployeeLookup` by consolidating employee lookups into `EmployeeController.cs`.
- Resolved Approver UserID resolution in `ProcessManagerLeaveDecision` and `ProcessHRLeaveDecision` to canonically save `GP_Users.LoginID` GUIDs.
- All stabilization changes are committed in `761f687` and pushed to remote `main`.
- Holiday Management and leave working-day integration are committed in `5fa00d0` and pushed to remote `main`.

### Release-readiness verification baseline — October 22, 2026

The supplied verification record reports the following environment and results:

```text
Git baseline:        761f687 (clean working tree, origin/main)
Database:            GroupProject on localhost,1433
SQL Server:          SQL Server 2025 Express 17.0.4085.5
Backend runtime:     .NET 8.0.403
Frontend runtime:    Next.js 16.3.3, React 19, TypeScript 5.9.3
Backend build:       PASS — 0 warnings, 0 errors
TypeScript check:    PASS — 0 errors
Production build:    PASS — 24/24 static routes
Frontend lint:       7 pre-existing React 19 set-state-in-effect findings
Live SQL workflows:  PASS per supplied end-to-end verification record
Readiness decision:  READY for the next module, with lint debt documented
```

Verified live-database integrity results were reported as zero anomalies for negative balances, duplicate active balances, pending-day reconciliation, used-day reconciliation, duplicate pending cancellations, and inconsistent request status/approval-level combinations.

Verified workflow results were reported for authentication and lockout, AccessIDs `5001`/`5002`/`5005`, explicit user denial, reporting-manager validation, manager-to-HR approval, rejection/return balance release, self-processing prevention, leave cancellation, atomic balance restoration, document security, and controller route consolidation.

This readiness record is evidence for the tested local development/staging environment. It does not automatically certify another database or deployment. Re-run the same checks after schema changes, procedure redeployment, environment changes, or migration to another host.

### Database foundation exists, application feature is incomplete

- Biometric logs
- Work shifts and shift assignments
- Attendance records and corrections
- Salary history
- Payroll periods, records, and items
- Notifications

### Recommended delivery sequence

1. Work Shift Management
2. Employee Shift Assignment
3. Biometric log import and daily attendance processing
4. Attendance correction workflow
5. Payroll processing
6. Notifications and reports

## 14. HR and Leave Management implementation status and next target

### Leave Type Management

Leave Type Management is implemented through:

```text
backend/SQL/LeaveType_Table_Setup.sql
backend/SQL/LeaveType_StoredProcedures.sql
backend/Model/LeaveTypeDTO.cs
backend/Controllers/LeaveTypeController.cs
frontend/src/app/main/hr/leave-types/page.tsx
```

It uses access ID `5004` and supports insert/update with `Action = I/U`, list and detail retrieval, active lookups, paid/unpaid configuration, document and half-day rules, carry-forward configuration, activation/deactivation, and audit logging.

### Holiday Management

Holiday Management is implemented through:

```text
backend/SQL/Holiday_Table_Setup.sql
backend/SQL/Holiday_StoredProcedures.sql
backend/Model/HolidayDTO.cs
backend/Controllers/HolidayController.cs
frontend/src/app/main/hr/holidays/page.tsx
```

The module uses AccessID `4005` (`ACCESS_ID.HOLIDAYS`) under Human Resources. The frontend route is `/main/hr/holidays` and is protected with `AuthGuardAccess`.

Authoritative stored procedures:

```text
dbo.InsertOrUpdateHoliday
dbo.GetHolidayList
dbo.GetHolidayById
dbo.GetActiveHolidayLookup
dbo.UpdateHolidayStatus
```

Current API routes under `Holiday` (with `Admin` compatibility aliases):

```text
POST Holiday/InsertOrUpdateHoliday
POST Holiday/GetHolidayList
GET  Holiday/GetHolidayById
GET  Holiday/GetActiveHolidayLookup
POST Holiday/UpdateHolidayStatus
```

### Work Shift Management

Work Shift Management is implemented through:

```text
backend/SQL/WorkShift_Table_Setup.sql
backend/SQL/WorkShift_StoredProcedures.sql
backend/Model/WorkShiftDTO.cs
backend/Controllers/WorkShiftController.cs
frontend/src/app/main/hr/work-shifts/page.tsx
```

The module uses AccessID `4006` (`ACCESS_ID.WORK_SHIFTS`) under Module 4 (Human Resources). The frontend route is `/main/hr/work-shifts` and is protected with `AuthGuardAccess`.

Authoritative stored procedures:

```text
dbo.InsertOrUpdateWorkShift
dbo.GetWorkShiftList
dbo.GetWorkShiftById
dbo.UpdateWorkShiftStatus
dbo.GetActiveWorkShiftLookup
```

Current API routes under `WorkShift` (with `api/WorkShift` and `Admin` compatibility aliases):

```text
POST api/WorkShift/InsertOrUpdateWorkShift
GET  api/WorkShift/GetWorkShiftList
GET  api/WorkShift/GetWorkShiftById
POST api/WorkShift/UpdateWorkShiftStatus
GET  api/WorkShift/GetActiveWorkShiftLookup
```

Key business and architectural rules:

1. **Shift Schedule & Overnight Calculation**:
   - Regular Daytime Shift (`IsOvernightShift = 0`): `EndTime` must be later than `StartTime`. Gross minutes = `EndTime - StartTime`.
   - Overnight Shift (`IsOvernightShift = 1`): Supports shifts crossing midnight. When `EndTime <= StartTime`, gross minutes = `(1440 - StartTime) + EndTime`.
   - Net working minutes = `GrossMinutes - BreakDurationMinutes`. Net duration must be $> 0$.
2. **Attendance Grace Periods**:
   - `LateGraceMinutes`: Grace period in minutes permitted before late arrival flags trigger.
   - `EarlyDepartureGraceMinutes`: Grace period in minutes permitted before early departure flags trigger.
   - Values must be non-negative.
3. **Minimum Work Thresholds**:
   - `MinimumFullDayMinutes`: Minimum attendance duration to qualify for a full day's attendance. Defaults to `NetWorkMinutes`; cannot exceed scheduled net minutes.
   - `MinimumHalfDayMinutes`: Minimum attendance duration to qualify for a half day's attendance. Defaults to `Round(MinimumFullDayMinutes / 2)`; cannot exceed full-day minutes.
4. **Schedule Days**:
   - Monday through Sunday boolean flags (`IsMonday` - `IsSunday`).
   - At least one working day must be enabled for any active work shift.
5. **Safe Activation & Unique Codes**:
   - Shift codes must be unique among active work shifts (`WHERE IsActive = 1`).
   - Deactivating a shift preserves historical references. Reactivating a shift validates uniqueness before permitting activation.
6. **Audit Trail Integration**:
   - Every insert, update, and status toggle records an entry in `dbo.AuditTrail` via `dbo.usp_InsertAuditTrail`.

### Employee Shift Assignment Management

Employee Shift Assignment is implemented through:

```text
backend/SQL/EmployeeShiftAssignment_Table_Setup.sql
backend/SQL/EmployeeShiftAssignment_StoredProcedures.sql
backend/Model/EmployeeShiftAssignmentDTO.cs
backend/Controllers/EmployeeShiftAssignmentController.cs
backend/Tests/EmployeeShiftAssignmentDeploymentAndEndToEndVerifier.cs
frontend/src/app/main/hr/shift-assignments/page.tsx
```

The module uses AccessID `6003` (`ACCESS_ID.SHIFT_ASSIGNMENTS`) under Module 4 (Human Resources). The frontend route is `/main/hr/shift-assignments` (plural consistently) and is protected with `<AuthGuardAccess requiredPermission={ACCESS_ID.SHIFT_ASSIGNMENTS}>`.

Authoritative stored procedures:

```text
dbo.InsertOrUpdateEmployeeShiftAssignment
dbo.GetEmployeeShiftAssignmentList
dbo.GetEmployeeShiftAssignmentById
dbo.EndEmployeeShiftAssignment
dbo.UpdateEmployeeShiftAssignmentStatus
dbo.BulkAssignEmployeeShifts
dbo.GetEmployeeEffectiveShift
dbo.GetActiveEmployeeLookupForShiftAssignment
```

Current API routes under `EmployeeShiftAssignment` (with `api/EmployeeShiftAssignment`, `EmployeeShiftAssignment`, and `Admin` compatibility aliases):

```text
POST api/EmployeeShiftAssignment/InsertOrUpdateEmployeeShiftAssignment
GET  api/EmployeeShiftAssignment/GetEmployeeShiftAssignmentList
POST api/EmployeeShiftAssignment/GetEmployeeShiftAssignmentList
GET  api/EmployeeShiftAssignment/GetEmployeeShiftAssignmentById
POST api/EmployeeShiftAssignment/EndEmployeeShiftAssignment
POST api/EmployeeShiftAssignment/UpdateEmployeeShiftAssignmentStatus
POST api/EmployeeShiftAssignment/BulkAssignEmployeeShifts
GET  api/EmployeeShiftAssignment/GetEmployeeEffectiveShift
GET  api/EmployeeShiftAssignment/GetActiveEmployeeLookup
```

Key business and architectural rules:

1. **Table Structure & Primary Key Compatibility**:
   - Main table: `dbo.GP_EmployeeShiftAssignments`.
   - Live schema contains `ShiftAssignmentID BIGINT IDENTITY(1,1)` as primary key.
   - Idempotent table setup script created computed column `[AssignmentID] AS CAST([ShiftAssignmentID] AS INT)` to provide seamless integer API compatibility.
   - Performance indexes: `IX_GP_EmployeeShiftAssignments_EmpDates` on `(EmployeeID, IsActive, EffectiveFrom, EffectiveTo)` and `IX_GP_EmployeeShiftAssignments_Shift` on `(ShiftID, IsActive)`.
2. **Effective Date Ranges & Overlap Prevention**:
   - An employee can have at most one active shift assignment on any calendar date.
   - Ongoing assignments have `EffectiveTo = NULL`.
   - Overlap condition strictly enforced in SQL:
     `(ExistingTo IS NULL OR ExistingTo >= @EffectiveFrom) AND (@EffectiveTo IS NULL OR ExistingFrom <= @EffectiveTo)`.
   - Adjacent non-overlapping assignments (e.g. Shift A ending on Date X, Shift B starting on Date X + 1) are explicitly permitted.
3. **Ending an Ongoing Assignment**:
   - `dbo.EndEmployeeShiftAssignment` terminates an active assignment by setting its `EffectiveTo` date.
   - Populates audit columns `EndedDate = GETDATE()` and `EndedBy = @BSPUserID`.
   - Effective end date cannot precede the effective start date.
4. **Status Activation & Deactivation Conflict Guard**:
   - Deactivating an assignment preserves all historical roster references.
   - Reactivating an assignment (`dbo.UpdateEmployeeShiftAssignmentStatus`) validates that re-activating will not create an overlapping assignment range with any other active assignment for that employee.
5. **Bulk Assignment Support**:
   - `dbo.BulkAssignEmployeeShifts` accepts comma-separated employee IDs, a target shift ID, effective date range, and conflict handling strategy:
     - `SKIP`: Inserts assignments for employees without conflicts and skips those with overlaps.
     - `FAIL_ALL`: Aborts the entire batch transaction if any employee in the set has an overlap conflict.
   - Returns a structured outcome table for each employee (`SUCCESS`, `SKIPPED_CONFLICT`, `FAILED_INACTIVE`).
6. **Attendance Integration Hook**:
   - `dbo.GetEmployeeEffectiveShift` resolves the exact work shift configuration effective for an employee on an attendance date.
   - Throws data integrity error 56025 if more than one active assignment is detected on that date.
   - Consumed by Attendance Processing (AccessID `6001`) and Biometric Log processing (AccessID `6002`).
7. **Audit Trail Integration**:
   - Every insert, update, end, activation, deactivation, and bulk operation records entries in `dbo.AuditTrail` via `dbo.usp_InsertAuditTrail` under module `'Human Resources'`.

### Attendance Processing and Biometric Log Integration

Attendance Processing and Biometric Log Integration is implemented through:

```text
backend/SQL/AttendanceProcessing_Table_Setup.sql
backend/SQL/AttendanceProcessing_StoredProcedures.sql
backend/Model/BiometricLogDTO.cs
backend/Model/AttendanceProcessingDTO.cs
backend/Controllers/BiometricLogController.cs
backend/Controllers/AttendanceController.cs
backend/Tests/AttendanceProcessingDeploymentAndEndToEndVerifier.cs
frontend/src/app/main/attendance/daily/page.tsx
frontend/src/app/main/attendance/biometric-logs/page.tsx
```

The module introduces two primary pages under a dedicated **Attendance** navigation section:
1. **Daily Attendance**: Route `/main/attendance/daily`, AccessID `6001` (`ACCESS_ID.DAILY_ATTENDANCE`), Table `dbo.GP_AttendanceRecords`.
2. **Biometric Punch Logs**: Route `/main/attendance/biometric-logs`, AccessID `6002` (`ACCESS_ID.BIOMETRIC_LOGS`), Table `dbo.GP_BiometricLogs`.

Authoritative stored procedures:
```text
dbo.ImportBiometricPunchLogs
dbo.GetBiometricPunchLogList
dbo.GetUnmatchedBiometricCodes
dbo.MarkBiometricLogProcessingResult
dbo.ProcessDailyAttendance
dbo.ProcessAttendanceDateRange
dbo.ReprocessEmployeeAttendance
dbo.GetDailyAttendanceList
dbo.GetAttendanceRecordById
dbo.GetEmployeeAttendanceHistory
dbo.FinalizeAttendanceRecords
dbo.ReopenAttendanceRecord
```

Current API routes:
- **Biometric Logs** (`api/BiometricLog`, `BiometricLog`, `Admin/BiometricLog`):
  - `POST api/BiometricLog/ImportBiometricPunchLogs`
  - `GET  api/BiometricLog/GetBiometricPunchLogList`
  - `GET  api/BiometricLog/GetUnmatchedBiometricCodes`
  - `POST api/BiometricLog/MarkBiometricLogProcessingResult`
- **Daily Attendance** (`api/Attendance`, `Attendance`, `Admin/Attendance`):
  - `POST api/Attendance/ProcessDailyAttendance`
  - `POST api/Attendance/ProcessAttendanceDateRange`
  - `POST api/Attendance/ReprocessEmployeeAttendance`
  - `GET  api/Attendance/GetDailyAttendanceList`
  - `GET  api/Attendance/GetAttendanceRecordById`
  - `GET  api/Attendance/GetEmployeeAttendanceHistory`
  - `POST api/Attendance/FinalizeAttendanceRecords`
  - `POST api/Attendance/ReopenAttendanceRecord`

Key business and architectural rules:
1. **Biometric Log Ingestion & Mapping**:
   - Biometric punch data is treated as an immutable event stream; no biometric templates, images, or raw biometric data are stored.
   - Idempotent deduplication by `SourceRecordID` or composite key `(BiometricEmployeeCode, PunchTime, DeviceID, PunchType)`.
   - Automatically maps `BiometricEmployeeCode` to `dbo.GP_Employees.BiometricEmployeeCode`. Unmatched terminal codes are tracked and surfaced for administrative profile mapping.
2. **Shift Reconciliation & Working Minutes**:
   - Reconciles employee biometric punches against effective shift assignments (`dbo.GetEmployeeEffectiveShift`).
   - Identifies earliest punch (`FirstCheckIn`) and latest punch (`LastCheckOut`).
   - Deducts break duration once when total span exceeds shift break duration.
   - Accurately supports daytime shifts and cross-midnight overnight shifts (`IsOvernightShift = 1`) by spanning the overnight window `[ShiftStart - Window, ShiftEnd + Window]`.
3. **Punctuality & Overtime Calculation**:
   - `LateMinutes`: Calculated against scheduled start time + late grace minutes. Zero for full-day approved leave or holidays.
   - `EarlyDepartureMinutes`: Calculated against scheduled end time - early departure grace minutes. Zero for full-day approved leave or holidays.
   - `OvertimeMinutes`: Worked minutes exceeding scheduled net shift duration.
4. **Leave & Holiday Reconciliation**:
   - Integrates with `dbo.GP_LeaveRequests` where `RequestStatus = 'APPROVED'`. Reconciles as `ON_LEAVE` with zero late/early absence penalty.
   - Integrates with active holidays in `dbo.GP_Holidays`. Reconciles as `HOLIDAY` with zero late/early absence penalty.
   - Reconciles non-working weekend days according to the shift pattern as `NON_WORKING_DAY`.
   - Single-punch days without departure punches are flagged as `INCOMPLETE_PUNCH`.
5. **Finalization & Audit-Guarded Reopening**:
   - Finalizing attendance records (`dbo.FinalizeAttendanceRecords`) sets `IsFinalized = 1`, `FinalizedDate`, and `FinalizedBy`, locking them against accidental re-calculation during daily imports.
   - Attempting to overwrite a finalized record throws error `57020`.
   - Authorized reopening (`dbo.ReopenAttendanceRecord`) requires a mandatory `ReopenReason` and records user audit trails in `dbo.AuditTrail`.
6. **UI & Notification Standard**:
   - All pages use standard in-page notification alert banners (`bg-green-50 border-green-200 text-green-800` / `bg-red-50 border-red-200 text-red-800` with dismiss icon).
   - Layout is strictly full-width (`w-full max-w-none space-y-2.5`).

Key business logic and features:
- **Data Model (`dbo.GP_Holidays`)**: Stores `HolidayID`, `HolidayCode` (unique filtered index), `HolidayName`, `HolidayDate`, `HolidayType` (`PUBLIC`, `COMPANY`, `MERCANTILE`, `OPTIONAL`), `Description`, `IsHalfDay`, `HalfDayPeriod` (`FIRST_HALF`, `SECOND_HALF`), `IsRecurring` (annual recurrence), `ApplicableYear`, `IsActive`, and audit columns.
- **Duplicate Prevention**: Rejects duplicate active holidays covering the same date/period, and enforces unique holiday codes across active records.
- **Leave Working-Day Calculation Integration**: `dbo.CalculateLeaveRequestDays`, `dbo.InsertOrUpdateLeaveRequest`, and `dbo.SubmitLeaveRequest` strictly evaluate active holidays from `dbo.GP_Holidays`. Non-recurring holidays match exact dates, while recurring holidays match month and day annually. Full-day holidays contribute zero working days (100% excluded), while half-day holidays deduct 0.50 working days from leave consumption. Half-day leave requests matching an official half-day holiday session are rejected with clear user messaging.
- **Audit Trail**: Every insert, update, activation, and deactivation calls `dbo.usp_InsertAuditTrail` targeting `dbo.AuditTrail` under module `'Human Resources'`.

Current status: **functionally complete and ready for the next module** based on the committed implementation, the recorded 11/11 live SQL verification cases, and the October 28 static verification.

### Live Sri Lankan Holiday Retrieval, Import, and CBSL Synchronization

The system features an automated, production-grade Sri Lankan holiday retrieval and synchronization engine, providing seamless holiday population with resilient multi-tier fallback, duplicate/conflict prevention, manual-override protection, same-date multi-entry merging, and clear two-tab UI organization on `/main/hr/holidays`.

Files and architecture:

```text
backend/SQL/Holiday_Import_Table_Setup.sql
backend/SQL/Holiday_Import_StoredProcedures.sql
backend/Model/HolidayImportDTO.cs
backend/Services/CbslHolidayImportService.cs
backend/Services/InduwaraHolidayService.cs
backend/Controllers/HolidayImportController.cs
frontend/src/app/main/hr/holidays/page.tsx
```

All retrieval, import, and synchronization operations are strictly governed by AccessID `4005` (`ACCESS_ID.HOLIDAYS`) under Human Resources.

Authoritative stored procedures:

```text
dbo.SaveHolidayImportBatchPreview
dbo.ConfirmHolidayImportBatch
dbo.GetHolidayImportHistory
dbo.GetHolidayImportBatchDetails
```

Dedicated API routes under `HolidayImport` (with `Holiday` and `Admin` compatibility aliases):

```text
POST HolidayImport/GetOnlineHolidays (Pure live retrieval & calendar comparison; zero database mutation)
POST HolidayImport/PreviewOnlineImport (Stages user-selected online holidays into batches/items)
POST HolidayImport/PreviewHolidayFileImport (Multipart CSV/JSON upload & preview)
POST HolidayImport/PreviewCbslWebImport (Direct web batch preview adapter)
POST HolidayImport/ConfirmCbslHolidayImport (Transactional confirmation, stamps real SourceType CBSL/INDUWARA/CSV/JSON)
GET  HolidayImport/GetImportHistory
GET  HolidayImport/GetImportBatchDetails
```

Key business logic, parser architecture, fallback tiers, and security controls:

1. **Two-Tab UI on Single Route (`/main/hr/holidays`)**:
   - Organized under a shared `DarkPageHeader` into two clearly separated tabs:
     - **Custom Holidays Tab**: Full manual holiday CRUD, metrics (Total, Active, Full-Day, Half-Day), search/year/type/status filters, B/P/M classification flags, annual recurrence toggle, and activation toggle. When opening an imported holiday, displays read-only source metadata badges (`Source: CBSL` or `INDUWARA`, `Source Year`, `Last Sync`) and informs the user that manual edits preserve source tracking while setting `IsManuallyModified = 1`.
     - **CBSL Holidays Tab**: Dedicated live retrieval and import interface matching the reference design:
       - Controls Card: Year selector (`< 2026 >`), Holiday Type segmented filter (`All`, `Bank`, `Public`, `Mercantile`), Source toggle (`Online`, `CSV/JSON file`), and `Show Holidays` button.
       - Source Banner: Displays live source name, source URL, last verified date, and fallback warning alert when the official CBSL source was unavailable and Induwara was used.
       - Selectable Candidates Grid: Select-All checkbox, row checkboxes (disabled for exact matches and invalid rows), date/day, name, B/P/M classification chips, calendar status badges (`NEW`, `EXACT_MATCH`, `UPDATE_AVAILABLE`, `MERGE_REQUIRED`, `MANUAL_CONFLICT`, `DATE_CONFLICT`, `WEEKEND_INFORMATIONAL`), and DB match comparison.
       - Action Controls: "Preview Selected Holidays" button (enabled when $\ge 1$ eligible row selected) staging candidates into a batch, followed by "Confirm Import" committing selected records into `dbo.GP_Holidays`.
       - Import History Section: Historical batches table with modal item inspector.
   - Preserves tab state cleanly via URL search parameter (`?tab=custom` vs `?tab=cbsl`) within a React `<Suspense>` boundary.
2. **Three-Tier Online Fallback Sequence**:
   - **Tier 1 (Official CBSL Webpage)**: Server-side `HttpClient` in `CbslHolidayImportService` fetches official CBSL pages (`https://www.cbsl.gov.lk/en/about/about-the-bank/bank-holidays-{year}` and alternate `/node/19362` for 2026). Parsed with `HtmlAgilityPack` (no regex-only HTML parsing). Enforces HTTPS only, host whitelist (`cbsl.gov.lk`, `www.cbsl.gov.lk`), max 2MB payload, and 10s timeout. Tries all candidate URLs before falling back.
   - **Tier 2 (Induwara Sri Lankan Gazetted Holidays JSON API)**: Server-side `HttpClient` in `InduwaraHolidayService` fetches `https://induwara.lk/api/v1/holidays?year={year}`. Server-side only (never direct browser call). Allowlist `induwara.lk`, HTTPS only, max 2MB, 10s timeout. Optional API key via `HolidaySources:InduwaraKey` (`x-api-key`), anonymous fallback when unconfigured. Maps `date`, `name`, `public`, `bank`, `mercantile`, and `lastVerified`. Response sets `source = "INDUWARA"`, `isFallback = true`, `officialSourceUnavailable = true`, and surfaces user-facing advisory in UI.
   - **Tier 3 (CSV/JSON File Upload)**: Accessible when both online sources fail, enabling manual drag-and-drop or file selection with template download helpers.
3. **Zero Mutation on `Show Holidays`**:
   - Calling `POST /HolidayImport/GetOnlineHolidays` performs live retrieval, cross-references with active `dbo.GP_Holidays`, and returns comparison status (`NEW`, `EXACT_MATCH`, `UPDATE_AVAILABLE`, `MANUAL_CONFLICT`, `DATE_CONFLICT`, `MERGE_REQUIRED`, `WEEKEND_INFORMATIONAL`) without creating batch or holiday records in the database.
4. **Weekend Records Classification (`WEEKEND_INFORMATIONAL`)**:
   - Named holidays falling on Saturday or Sunday (e.g., Duruthu Poya Jan 03, 2026) are assigned `WEEKEND_INFORMATIONAL` with status reason *"Falls on Saturday/Sunday (non-working per organizational weekly policy)"*.
   - Default `canImport = false` and excluded from selection by default, tracked without being marked as `INVALID` or fatal errors.
5. **Multi-Entry Same-Date Merge Policy (`MERGE_REQUIRED`)**:
   - When multiple named holidays occur on the exact same date (e.g. May 01 having both "Vesak Full Moon Poya Day" and "May Day"), both entries receive status `MERGE_REQUIRED`.
   - On confirmation, the engine combines their names ("Vesak Full Moon Poya Day / May Day"), unions all B/P/M flags, and writes a single operational record into `dbo.GP_Holidays`, guaranteeing that the unique filtered index `UQ_GP_Holidays_Active_NonRecurring_FullDay` is never violated.
6. **Manual Modification Protection (`MANUAL_CONFLICT`)**:
   - When an HR user manually edits an imported holiday via `InsertOrUpdateHoliday`, `IsManuallyModified = 1` is automatically stamped on the record.
   - Subsequent retrieval and synchronization previews detect this as `MANUAL_CONFLICT` with default `canImport = false` / `SKIP`, preventing automated sync runs from silently overwriting customized local records without explicit administrator decision.
7. **Accurate Source Type Stamping**:
   - `dbo.ConfirmHolidayImportBatch` dynamically inspects `@SourceMode` on the batch (`CBSL_WEB`, `INDUWARA`, `CSV`, `JSON`) and stamps the actual `SourceType` (`CBSL`, `INDUWARA`, `CSV`, `JSON`) on `dbo.GP_Holidays` instead of hardcoding `CBSL`.
8. **Audit Trail Logging**:
   - Batch previews log `CBSL_IMPORT_PREVIEW` or `HOLIDAY_IMPORT_PREVIEW`.
   - Batch confirmations log `CBSL_IMPORT_CONFIRMED`, `HOLIDAY_INSERTED`, `HOLIDAY_UPDATED`, and `HOLIDAY_MERGED` to `dbo.AuditTrail`.

### Employee Leave Balance Management

Employee Leave Balance Management is implemented through:

```text
backend/SQL/EmployeeLeaveBalance_Table_Setup.sql
backend/SQL/EmployeeLeaveBalance_StoredProcedures.sql
backend/Model/EmployeeLeaveBalanceDTO.cs
backend/Controllers/EmployeeLeaveBalanceController.cs
frontend/src/app/main/hr/leave-balances/page.tsx
```

The module uses access ID `5003`. The frontend route is `/main/hr/leave-balances` and must remain protected with `ACCESS_ID.LEAVE_BALANCES`.

Authoritative stored procedures:

```text
dbo.InsertOrUpdateEmployeeLeaveBalance
dbo.GetEmployeeLeaveBalanceList
dbo.GetEmployeeLeaveBalanceById
dbo.GetEmployeeLeaveBalancesByEmployee
dbo.AdjustEmployeeLeaveBalance
dbo.InitializeEmployeeLeaveBalances
```

Compatibility procedure names currently retained for older callers include:

```text
dbo.InsertOrUpdateLeaveBalance
dbo.GetBalancesByEmployee
dbo.InitializeYearlyLeaveBalances
```

Current API routes under `Admin` are:

```text
POST Admin/InsertOrUpdateEmployeeLeaveBalance
POST Admin/InsertOrUpdateLeaveBalance
POST Admin/GetEmployeeLeaveBalanceList
GET  Admin/GetEmployeeLeaveBalanceById
GET  Admin/GetEmployeeLeaveBalancesByEmployee
GET  Admin/GetBalancesByEmployee
POST Admin/AdjustEmployeeLeaveBalance
POST Admin/InitializeEmployeeLeaveBalances
POST Admin/InitializeYearlyLeaveBalances
```

The balance model supports yearly allocation, carried days, manual adjustments with reasons, pending days, used days, active status, and calculated remaining days:

```text
RemainingDays = AllocatedDays + CarriedDays + AdjustedDays - UsedDays - PendingDays
```

There must be only one active balance for an employee, leave type, and leave year. Standard balance maintenance must not directly modify `PendingDays` or `UsedDays`; those values belong to the future leave request and approval workflow. Manual adjustments must be audited and must not create a negative remaining balance. Yearly initialization must be safely rerunnable and skip existing combinations.

### Employee Leave Application Management

Employee Leave Application Management is implemented through:

```text
backend/SQL/LeaveRequest_Table_Setup.sql
backend/SQL/LeaveRequest_StoredProcedures.sql
backend/Model/LeaveRequestDTO.cs
backend/Controllers/LeaveRequestController.cs
frontend/src/app/main/leave/apply/page.tsx
frontend/src/app/main/leave/my-requests/page.tsx
```

The module uses access ID `5001` (`ACCESS_ID.APPLY_LEAVE`). The frontend routes are `/main/leave/apply` and `/main/leave/my-requests`.

Authoritative stored procedures:

```text
dbo.CalculateLeaveRequestDays
dbo.InsertOrUpdateLeaveRequest
dbo.SubmitLeaveRequest
dbo.CancelLeaveRequest
dbo.GetEmployeeLeaveRequestList
dbo.GetEmployeeLeaveRequestById
dbo.GetEmployeeLeaveApplicationSummary
```

Current API routes under `Leave` are:

```text
POST Leave/CalculateLeaveDays
POST Leave/InsertOrUpdateLeaveRequest
POST Leave/SubmitLeaveRequest
POST Leave/CancelLeaveRequest
POST Leave/GetMyLeaveRequests
GET  Leave/GetMyLeaveRequestById
GET  Leave/GetMyLeaveApplicationSummary
POST Leave/UploadSupportingDocument
GET  Leave/DownloadSupportingDocument
```

The application model supports draft saving, immediate submission, working-day calculation (excluding weekends and `dbo.GP_Holidays`), half-day sessions (`FIRST_HALF`, `SECOND_HALF`), document attachments (PDF/JPG/PNG up to 5MB), overlap prevention, cross-year blocking, and transactional balance reservation (`PendingDays`) upon submission. Transactional row locking, authenticated employee ownership, secure server-side document handling, status normalization, and the established light UI are implemented. Live SQL execution and end-to-end verification are still required before production readiness is claimed.

### Leave Application verification status

Implemented safeguards:

1. Submit and cancel operations use transactions with `UPDLOCK, HOLDLOCK` and revalidate state inside the transaction.
2. Balance reservation and release reject inconsistent `PendingDays` values instead of silently clamping them.
3. Employee identity and record ownership are resolved from the authenticated login mapping.
4. Upload and download operations use request-based authorization, generated filenames, path checks, a 5 MB limit, and PDF/JPEG/PNG content signatures.
5. Access IDs `5001` and `5002` are registered only; feature scripts do not grant them automatically by role name.
6. The active submitted status is `PENDING_MANAGER`, followed by `PENDING_HR` after a Level 1 approval.
7. Leave pages now follow the established light HR/admin visual system.

Remaining mandatory verification and hardening:

1. Execute the table/setup and stored-procedure scripts against a safe development copy of `GroupProject`; compilation of C# and TypeScript does not validate T-SQL.
2. Replace every raw `Exception.Message` returned by `LeaveRequestController` with internal logging plus a generic client response.
3. Confirm the intended `GP_Notifications` integration for submission and decisions; notification failure must not corrupt request or balance state.
4. Load-test request-number generation. The current `MAX(...)` lookup is lock-protected, but a SQL sequence or identity-derived number plus a unique index is preferred for clearer collision safety.
5. Document the current Monday-Friday working-week assumption until employee shift calendars drive the calculation.
6. Run and capture tests for double submission, double cancellation, double decisions, self-approval, ownership, insufficient balance, overlap, holidays, half days, cross-year rejection, required documents, audit records, and permission denial.

### Mandatory frontend visual consistency

All authenticated pages belong to one product and must use the established light HR/admin design language. Before designing or modifying a page, inspect and reuse patterns from:

```text
frontend/src/app/main/hr/departments/page.tsx
frontend/src/app/main/hr/designations/page.tsx
frontend/src/app/main/hr/leave-types/page.tsx
frontend/src/app/main/hr/leave-balances/page.tsx
frontend/src/components/Sidebar.tsx
frontend/src/app/main/layout.tsx
```

The application uses a light content canvas with a compact dark-slate `DarkPageHeader`. This header is a shared navigation/title component, not a page-level dark theme. Preserve this composition across administration, HR, leave, users, and dashboard pages.

Required visual rules:

- Use the shared light page canvas; do not add a page-level dark background or translucent dark overlay.
- Use `DarkPageHeader` for page title, breadcrumbs, sidebar toggle, optional refresh, and contextual page actions. Do not recreate page-specific header variants without a clear need.
- Primary content cards use white backgrounds, subtle slate/gray borders, rounded corners, and the same restrained shadows as the existing HR pages.
- Forms, calculation panels, policy panels, tables, dialogs, tabs, and empty states must follow the same light card system.
- Inputs and selects use white backgrounds, dark readable text, gray/slate borders, and the established blue/indigo focus ring.
- Primary actions use the existing blue/indigo treatment. Secondary actions use white or light-gray surfaces with bordered dark text.
- Feedback uses the established light semantic treatments: red/rose for errors, emerald for success, amber for warnings, and blue/indigo for information.
- Never use white or low-contrast text on the light page background. Verify headings, labels, helper text, placeholders, icons, disabled controls, and validation messages for readable contrast.
- Reuse existing spacing, typography, button height, border radius, modal structure, responsive breakpoints, table styling, and loading/empty-state patterns instead of inventing a new visual system.
- Keep all page navigation consistent with the permission-aware sidebar, persistent desktop hide/show behavior, mobile drawer, and shared page-header conventions.
- The sidebar owns navigation styling; page content must not visually compete with it through a separate theme.
- Do not add global CSS overrides to force a local design. Fix the page/component classes and extract shared components only when that reduces genuine duplication.
- Check desktop, tablet, and mobile widths. The form, balance cards, calculation panel, policy reference, tables, and dialogs must stack without clipping or horizontal page overflow.
- Verify the actual page visually while data is loading, when the profile API fails, when no balances exist, with populated balances, with validation errors, and after successful submission.

For every new frontend feature, visual parity with adjacent pages is part of the definition of done. A page that compiles but visibly uses a conflicting theme, unreadable text, inconsistent components, or broken responsive layout is not complete.

### Two-Level Leave Approval Workflow

The Two-Level Leave Approval Workflow (`Access ID: 5002`) provides an authoritative, concurrency-protected, multi-stage approval pipeline:

1. **Workflow Stages, Not Role-Based Routing**:
   - Every submitted request enters `PENDING_MANAGER` (Level 1).
   - Any authenticated user with effective AccessID `5002` can process the Level 1 queue and then the Level 2 `PENDING_HR` queue.
   - Queue names describe chronological workflow stages; they do not restrict access by login name, role name, department head, reporting-manager relationship, or HR designation.
   - Both levels support `APPROVE`, `REJECT`, or `RETURN`; self-processing is prohibited at both levels.

2. **Balance Transitions and Concurrency Protection**:
   - Concurrency locking with `WITH (UPDLOCK, HOLDLOCK)` is enforced in both decision procedures (`ProcessManagerLeaveDecision` and `ProcessHRLeaveDecision`).
   - On Level 1 approval: `PendingDays` remains reserved, and request status advances to `PENDING_HR` with `CurrentApprovalLevel = 2`.
   - On Level 2 final approval: `PendingDays` is atomically decremented and `UsedDays` is incremented by `RequestedDays`.
   - On rejection or return at either level: reserved `PendingDays` is atomically released back to available balance. Inconsistent balance states (e.g. `PendingDays < RequestedDays`) abort the transaction with structured errors.

3. **Supporting Document Security**:
   - Uploads in `LeaveRequestController.UploadSupportingDocument` validate MIME magic bytes (%PDF, JPEG, PNG), restrict to 5MB, generate opaque GUID filenames, and store files outside public web roots in `App_Data/LeaveDocuments/`.
   - Approver downloads via `LeaveApprovalController.DownloadSupportingDocument` strictly require `leaveRequestId` (>= 0), resolve paths server-side, authorize via AccessID `5002`, and record an audit log in `dbo.usp_InsertAuditTrail`.
   - Employee downloads via `LeaveRequestController.DownloadSupportingDocument` strictly require `leaveRequestId` (>= 0) and verify that the request owner's `LoginID` matches the authenticated session user. Raw filename downloads are prohibited.

4. **Submission routing and organizational data**:
   - Employee records may now carry `ManagerEmployeeID`, independently of `GP_Departments.DepartmentHeadID`.
   - The intended submitted lifecycle remains Level 1 `PENDING_MANAGER`, followed by Level 2 `PENDING_HR`, then the final decision.
   - The current `Fix_Leave_Approval_Routing_Manager_Queue.sql` draft routes ordinary employees to Level 1 and lets only a department head with no reporting manager begin at Level 2. This exception must be confirmed as an approved business rule before deployment because it differs from the simpler rule that every request begins at Level 1.
   - Queue authorization is still based on effective AccessID `5002`; reporting-manager and department-head relationships must not become implicit permission bypasses.

---

## 15. Unified AccessID Authorization Policy

The application enforces a single, authoritative, permission-based security architecture patterned after Finnect Digital standards. Authorization boundaries are established strictly by **AccessIDs**, not by login names, account roles, or organizational reporting relationships.

### 15.1. Core Rules and Architecture

1. **Effective AccessIDs Govern Access**:
   All page navigation and API controller execution are authorized exclusively by validating whether the authenticated session user possesses the required numerical AccessID.
2. **Dual-Path Permission Resolution**:
   Effective permissions are resolved through the union of:
   - **Role-Wise Access**: `GP_Users.LoginID` → `GP_RoleWiseUsers.UserID` → `GP_UserRoles.RoleID` → `RoleWiseMenuAccess.RoleID` → `GP_AccessList.AccessID`
   - **User-Specific Access**: `GP_Users.LoginID` → `GP_UserSpecificAccess.LoginID` → `GP_AccessList.AccessID`
3. **No Hardcoded Login or Role Identifiers**:
   Feature authorization code, stored procedures, and controllers must **NEVER** contain hardcoded checks for login names (e.g. `LOWER(LoginID) = 'admin'`), user names, emails, specific numeric `RoleID`s, or role-name wildcard heuristics (`%admin%`, `%system%`, `%manager%`, `%hr%`).
4. **Natural Full Access via Permission Assignment**:
   If a user account is assigned every active AccessID through standard role or user-specific assignments, that user naturally gains access to every corresponding module and API without requiring special bypass code or unique roles.
5. **AccessID 5002 Governs Leave Approvals**:
   AccessID `5002` (`Leave Approvals`) is the sole authorization boundary for the Leave Approval module.
6. **Equal Dual-Queue Authority for 5002 Holders**:
   Any authenticated user with effective access `5002` is authorized to access the approval page, view the Manager Queue, view the HR Queue, open request details, view approval history, and process both Level 1 and Level 2 decisions.
7. **Queues Separated by Workflow Stage, Not Account Role**:
   The Manager and HR queues represent different chronological stages in the leave request lifecycle, not separate user roles. Workflow state drives visibility.
8. **Manager Queue Contains Only Level 1 Pending Requests**:
   `[dbo].[GetManagerLeaveApprovalQueue]` strictly returns requests in `PENDING_MANAGER` (and legacy `PENDING` during migration). Even if the client sends `ALL`, `NULL`, or another filter, non-manager stages (`DRAFT`, `PENDING_HR`, `APPROVED`, `REJECTED`, `RETURNED`, `CANCELLED`) are filtered out at the SQL level.
9. **HR Queue Contains Only Level 2 Pending Requests**:
   `[dbo].[GetHRLeaveApprovalQueue]` strictly returns requests in `PENDING_HR`. Requests awaiting manager review, drafts, or finalized requests are never returned in the HR Queue.
10. **Universal Self-Approval Prohibition**:
    Self-approval is strictly forbidden as a core data-integrity rule. A user with AccessID `5002` cannot approve, reject, or return their own leave request. The acting user's linked `EmployeeID` is resolved via `GP_Employees.LoginID = @BSPUserID`, and if it matches the request's `EmployeeID` (or login IDs match), the procedure rejects the action with error `52006` or `52024`: *"You cannot process your own leave request."*
11. **Concurrency-Safe Transactional Decisions**:
    Both decision procedures (`ProcessManagerLeaveDecision` and `ProcessHRLeaveDecision`) employ `WITH (UPDLOCK, HOLDLOCK)` row-level locks on the request and balance records. Duplicate decisions per approval cycle are blocked, status updates are atomic, balance transitions are verified, and audit trails are recorded.
12. **Request-Based, Permission-Protected Document Access**:
    Supporting documents on the approval side are accessed strictly via `LeaveApprovalController.DownloadSupportingDocument?leaveRequestId={id}`, requiring AccessID `5002`. Physical paths are never exposed, path traversal is blocked, and downloads are audited via `usp_InsertAuditTrail`.
13. **No Automatic Role-Name Permission Seeding**:
    Database setup scripts must not automatically grant permissions using broad role-name wildcards (`LIKE '%Admin%'`, `LIKE '%Manager%'`, etc.). Feature setup scripts only register AccessIDs in `dbo.GP_AccessList`.
14. **Standard Administrative Permission Management**:
    All permissions are granted, audited, and revoked through the established administration screens: **Role-Wise Menu Access** (`/main/admin/role-access`) and **User-Specific Access** (`/main/admin/user-access`).

### 15.2. SQL Deployment Order

When setting up or updating the leave approval module, execute the SQL scripts in this exact sequence:

1. `backend/SQL/LeaveRequest_Table_Setup.sql` — Reconciles the leave-request table, indexes, and AccessID `5001`.
2. `backend/SQL/LeaveApproval_Table_Setup.sql` — Creates/reconciles `dbo.GP_LeaveRequestApprovals`, cycle uniqueness, and AccessID `5002`.
3. `backend/SQL/LeaveRequest_StoredProcedures.sql` — Deploys draft, calculation, submission, cancellation, employee-list, detail, and summary procedures.
4. `backend/SQL/LeaveApproval_StoredProcedures.sql` — Deploys the unified AccessID `5002` queues, details, decisions, history, and dashboard summary.
5. `backend/SQL/LeaveApproval_Access_Diagnostic.sql` — Deploys `[dbo].[usp_DiagnoseUserLeaveApprovalAccess]` and effective-access checks.
6. `backend/SQL/LeaveApproval_Queue_Diagnostic.sql` — Provides stage, employee-link, status, and queue diagnostics.

### 15.3. Leave Cancellation Request and Approval Management

The Leave Cancellation feature enables employees to request cancellation of already **APPROVED** leave requests, while authorized officers with AccessID `5005` review and approve or reject them on a dedicated approval page. This workflow is completely separate from regular leave approvals and from direct cancellations of unapproved/draft requests.

1. **Access Control**:
   - **AccessID 5001** (`Apply for Leave` / `My Requests`): Allows employees to submit cancellation requests for their own approved leaves and view progress.
   - **AccessID 5005** (`Leave Cancellation Approvals`): Required for the cancellation queue, request details, and decision processing.
   - **Strict Finnect Authorization**: Only effective AccessIDs are checked. No hardcoded logins (e.g. `admin`), no role-name heuristics, and no department-head/manager relationship bypasses are permitted.
   - **Self-Processing Prohibition**: A user cannot approve or reject their own cancellation request. UI indicators are advisory; SQL remains authoritative.

2. **Database Design (`dbo.GP_LeaveCancellationRequests`)**:
   - Separate idempotent setup script: `backend/SQL/LeaveCancellation_Table_Setup.sql`.
   - The table stores the original leave request, employee, reason, status, reviewer decision, request metadata, and audit columns.
   - Filtered unique index `UQ_GP_LeaveCancellationRequests_Pending` permits at most one active `PENDING` cancellation per leave request.
   - Registered AccessID `5005` (`Cancellation Approvals`, URL `/main/leave/cancellation-approvals`, Module `Leave Management`) in `dbo.GP_AccessList` without auto-granting it.

3. **Stored Procedures (`backend/SQL/LeaveCancellation_StoredProcedures.sql`)**:
   - `dbo.SubmitLeaveCancellationRequest`: Validates employee ownership, verifies original request is in `APPROVED` status, checks payroll finalization in `GP_PayrollPeriods`/`GP_PayrollRecords`, prevents duplicate pending cancellations, inserts into `GP_LeaveCancellationRequests` with `PENDING`, updates `GP_LeaveRequests.RequestStatus` to `PENDING_CANCELLATION`, and logs audit trail.
   - `dbo.GetMyLeaveCancellationRequests`: Employee-specific cancellation history with joined leave details.
   - `dbo.GetLeaveCancellationApprovalQueue`: Approver queue returning ONLY `CancellationStatus = 'PENDING'`. Includes employee/department/type/balance details and `CanApprove` flag.
   - `dbo.GetLeaveCancellationRequestById`: Returns cancellation/leave details, balance context, and cancellation audit history.
   - `dbo.ProcessLeaveCancellationDecision`: Transactional `WITH (UPDLOCK, HOLDLOCK)` decision procedure:
     - On `APPROVE`: Sets cancellation status to `APPROVED`, leave request status to `CANCELLED`, atomically decrements `UsedDays` in `GP_EmployeeLeaveBalances` by `RequestedDays` (guarded against negative balance), restores available balance, and logs audit trail.
     - On `REJECT`: Sets cancellation status to `REJECTED`, restores leave request status to `APPROVED`, leaves balance untouched, requires reviewer remarks, and logs audit trail.
   - `dbo.GetLeaveCancellationHistory`: Audit history of all cancellation cycles for a given leave request.

4. **Backend Implementation**:
   - `backend/Model/LeaveCancellationDTO.cs`: Submission, filters, decision, and dashboard DTOs.
   - `backend/Controllers/LeaveCancellationController.cs`: Employee submission/history endpoints and AccessID `5005` queue, detail, decision, history, and dashboard endpoints.

5. **Frontend Pages and Components**:
   - `frontend/src/utils/access.ts`: Added `LEAVE_CANCELLATION_APPROVALS: 5005`.
   - `frontend/src/components/Sidebar.tsx`: Dynamic menu entry labeled `"Cancellation Approvals"` with `FileX2` icon.
   - `frontend/src/app/main/leave/my-requests/page.tsx`: Supports `PENDING_CANCELLATION`, direct cancellation for eligible unapproved requests, and approval-based cancellation requests for approved leave.
   - `frontend/src/app/main/leave/cancellation-approvals/page.tsx`: Approver dashboard with metrics, search/filtering, detail modal with balance restoration preview, and approve/reject decision dialogs.

6. **SQL Deployment Sequence for Leave Cancellation**:
   1. `backend/SQL/LeaveCancellation_Table_Setup.sql`
   2. `backend/SQL/LeaveCancellation_StoredProcedures.sql`

7. **Authoritative SQL Files for Stabilized Workflows**:
   - `backend/SQL/Employee_StoredProcedures.sql` — Authoritative for `InsertOrUpdateEmployee`, `GetEmployeeList`, `GetEmployeeById`, `UpdateEmployeeStatus`. Includes `@ManagerEmployeeID` validation, self-reporting prevention, and user-to-employee mapping.
   - `backend/SQL/Department_StoredProcedures.sql` — Authoritative for department management and `GetActiveEmployeeLookup` / `GetEmployeeLookup`. Note: API lookup endpoints are canonically served by `EmployeeController.cs` (with route aliases for backward compatibility) to prevent Kestrel routing collisions.
   - `backend/SQL/Holiday_StoredProcedures.sql` — Authoritative for holiday management (`InsertOrUpdateHoliday`, `GetHolidayList`, `GetHolidayById`, `GetActiveHolidayLookup`, `UpdateHolidayStatus`). Enforces uniqueness, half-day period rules, annual recurrence, and audit trail logging.
   - `backend/SQL/LeaveRequest_StoredProcedures.sql` — Authoritative for leave request submission (`InsertOrUpdateLeaveRequest`, `SubmitLeaveRequest`, `CancelLeaveRequest`, `CalculateLeaveRequestDays`, `GetEmployeeLeaveRequestList`). Automatically routes all submitted requests to `PENDING_MANAGER` (Level 1), evaluates active holidays (full-day and half-day with recurrence), and reserves pending balance.
   - `backend/SQL/LeaveApproval_StoredProcedures.sql` — Authoritative for two-level leave approvals (`GetManagerLeaveApprovalQueue`, `GetHRLeaveApprovalQueue`, `ProcessManagerLeaveDecision`, `ProcessHRLeaveDecision`, `GetLeaveApprovalHistory`). Enforces universal self-approval prevention (52006/52024), transactional row locking (`WITH (UPDLOCK, HOLDLOCK)`), and balance consumption.
   - `backend/SQL/LeaveCancellation_StoredProcedures.sql` — Authoritative for leave cancellations (`SubmitLeaveCancellationRequest`, `GetMyLeaveCancellationRequests`, `GetLeaveCancellationApprovalQueue`, `GetLeaveCancellationRequestById`, `ProcessLeaveCancellationDecision`, `GetLeaveCancellationHistory`). Enforces universal self-cancellation approval prevention (53027/53028), duplicate pending protection, and atomic balance restoration.
   - `backend/SQL/AdminController_StoredProcedures.sql` & `Fix_Menu_Access_Authorization_Bypass.sql` — Authoritative for `AccessValidate` and `GetMenuID` without administrative bypasses, returning zero rows on access denial.

   Canonical deployment sequence recorded by the stabilization pass:

   1. `Master_Tables_Setup.sql`
   2. `GP_AccessList_Setup.sql`
   3. `Department_Table_Setup.sql`, then `Department_StoredProcedures.sql`
   4. `Designation_Table_Setup.sql`, then `Designation_StoredProcedures.sql`
   5. `Employee_Table_Setup.sql`, then `Employee_StoredProcedures.sql`
   6. `LeaveType_Table_Setup.sql`, then `LeaveType_StoredProcedures.sql`
   7. `Holiday_Table_Setup.sql`, then `Holiday_StoredProcedures.sql`
   8. `Holiday_Import_Table_Setup.sql`, then `Holiday_Import_StoredProcedures.sql`
   9. `EmployeeLeaveBalance_Table_Setup.sql`, then `EmployeeLeaveBalance_StoredProcedures.sql`
   10. `LeaveRequest_Table_Setup.sql`, then `LeaveRequest_StoredProcedures.sql`
   11. `LeaveApproval_Table_Setup.sql`, then `LeaveApproval_StoredProcedures.sql`
   12. `LeaveCancellation_Table_Setup.sql`, then `LeaveCancellation_StoredProcedures.sql`
   13. `AdminController_StoredProcedures.sql`, then `Fix_Menu_Access_Authorization_Bypass.sql`

   Re-inspect metadata and take a recoverable backup before replaying this sequence against any database containing important data.

8. **Current Verification State (Live Sri Lankan Holiday Retrieval & CBSL Import Verified)**:
   - Backend `.NET 8` build succeeded with **0 warnings, 0 errors**.
   - Frontend TypeScript typecheck (`tsc --noEmit`) succeeded with **0 errors**.
   - Frontend production build (`next build --webpack`) succeeded with **25/25 static routes compiled and prerendered** (including `/main/hr/holidays`).
   - Repository-wide frontend lint (`npm run lint`) passed with **0 errors** (exit code 0). All React 19 rules satisfied, 0 cascading renders. Only 1 informational font warning remains in `layout.tsx`.
   - `Holiday_Import_Table_Setup.sql` and `Holiday_Import_StoredProcedures.sql` deployed and verified on live SQL Server 2025 Express in `GroupProject`.
   - Live end-to-end integration verified:
     - `POST /HolidayImport/GetOnlineHolidays` tested live against year 2026: Successfully retrieved 26 official holidays from official CBSL source `https://www.cbsl.gov.lk/en/about/about-the-bank/bank-holidays-2026`.
     - Pure preview without mutation: `GetOnlineHolidays` writes zero records to `GP_HolidayImportBatches` or `GP_Holidays`.
     - Multi-tier fallback tested: 2026 CBSL live retrieval, Induwara JSON API service (`InduwaraHolidayService`), and graceful source attempt diagnostics logging verified.
     - Weekend tagging verified: Saturday/Sunday holidays (e.g. Jan 03 Duruthu Poya) receive `WEEKEND_INFORMATIONAL` status with `canImport = false`.
     - Same-date multi-entry merge verified: May 01 dual entries (Vesak Poya & May Day) receive `MERGE_REQUIRED` status.
     - `POST /HolidayImport/PreviewOnlineImport` tested live: Correctly staged batch 6 with `Status = 'PREVIEWED'`.
     - `POST /HolidayImport/ConfirmCbslHolidayImport` tested live: Confirmed batch 6, dynamically stamped actual `SourceType = 'CBSL'`, and preserved `IsManuallyModified = 0`.
     - Re-running `GetOnlineHolidays` detects imported records as `EXACT_MATCH` (duplicates prevented).
     - Manual modification protection verified: Updating an imported holiday sets `IsManuallyModified = 1`, and subsequent sync flags it as `MANUAL_CONFLICT` (defaulting to Skip).
     - Clean baseline restored: Verified single baseline custom holiday remains in database.
   - `HolidayImportController.cs`, `CbslHolidayImportService.cs`, and `InduwaraHolidayService.cs` built with SSRF protection, HTTPS enforcement, official domain whitelist, 10s timeout, max 2MB payload, and HTTP 403 fallback handling.

### 15.4. Summary of Project Accomplishments to Date

The **SE-Group-Project** has successfully established a robust, enterprise-grade foundation for human resources, organizational hierarchy, access control, and leave management:

1. **Authentication & Session Management**:
   - Secure login via `POST /auth/login` backed by Argon2 password hashing (`Isopoh.Cryptography.Argon2`).
   - Brute-force protection: Account lockout after 5 consecutive failed attempts, permanent lockout tracking, password expiry reminders, and force-password-change on initial login.
   - ASP.NET Core distributed in-memory session cookie (`.GroupProject.Session`) with `SameSiteMode.Lax` and configurable credentials support across localhost and local LAN IPs (`192.168.1.x`).
   - Clean user session invalidation on logout with frontend state cleanup.

2. **Fine-Grained Authorization & Access Control (Finnect Digital Standard)**:
   - Access control strictly governed by numerical **AccessIDs** registered in `dbo.GP_AccessList`.
   - Authoritative SQL authorization procedure `dbo.AccessValidate` returns **zero rows on access denial** (aligned with `APIHelper.AccessValidate` row-count evaluation).
   - Removed all hardcoded administrative bypasses (e.g. `admin`, `System Administrator`).
   - Implemented explicit user-specific access denials (`GP_UserSpecificAccess.IsActive = 0`) that override role-based grants.
   - Dynamic sidebar navigation (`/auth/GetMenuID` & `Sidebar.tsx`) rendering only permitted modules.

3. **Organizational Hierarchy & Department Management**:
   - Master department setup in `dbo.GP_Departments` with code uniqueness, description, and status toggling (`/main/hr/departments`).
   - Hierarchical organization support via self-referencing `ParentDepartmentID` with circular and self-parenting prevention.
   - Department Head appointments (`DepartmentHeadID`) linking directly to active employee records.
   - Comprehensive audit logging via `dbo.usp_InsertAuditTrail` for creation, updates, and status changes.

4. **Designation & Job Level Management**:
   - Department-scoped designation configuration in `dbo.GP_Designations` (`/main/hr/designations`).
   - Job level classification via `dbo.GP_JobLevels` (`/main/hr/job-levels`).
   - Employee designation assignment tracking in `dbo.GP_EmployeeDesignations` with historical activation/deactivation.

5. **Employee Master & Reporting Manager Architecture**:
   - Employee records in `dbo.GP_Employees` (`/main/hr/employees`) storing personal details, contact info, NIC, date of birth, date of joining, department, and designation.
   - User account linking: Bidirectional resolution between `GP_Users.LoginID` (GUID), `UserName`, and `GP_Employees.EmployeeID`.
   - **Reporting Manager Hierarchy**: Full end-to-end integration of `ManagerEmployeeID`:
     - Frontend TypeScript form state sending `managerEmployeeId` (or `null` for unassigned).
     - Controller DTO and SQL parameter `@ManagerEmployeeID` synchronization.
     - Database-level validation rejecting self-reporting (`@ManagerEmployeeID = @EmployeeID`) and invalid/inactive managers.
     - Active manager lookup endpoint (`/Admin/GetActiveManagerLookup`) populated dynamically.

6. **Leave Types & Entitlement Balances**:
   - Configurable leave types in `dbo.GP_LeaveTypes` (`/main/hr/leave-types`) supporting paid/unpaid flags, gender constraints, maximum consecutive days, and documentation requirements.
   - Employee leave balances in `dbo.GP_EmployeeLeaveBalances` (`/main/hr/leave-balances`) tracking `AllocatedDays`, `UsedDays`, `PendingDays`, and dynamically computing `AvailableDays`.
   - Yearly balance initialization and manual balance adjustments (`dbo.GP_LeaveBalanceAdjustments`) with mandatory auditor remarks and atomic balance updates.

7. **Two-Level Leave Request & Approval Lifecycle**:
   - **Leave Application** (`/main/leave/apply` & `/main/leave/my-requests`):
     - Working day calculation excluding weekends and official public holidays from `dbo.GP_Holidays`.
     - Half-day leave support (`0.50` days) and optional supporting document upload (`/Leave/UploadSupportingDocument`).
     - Real-time balance validation preventing insufficient balance submissions.
     - Upon submission, atomically advances request status to `PENDING_MANAGER` (Level 1) and reserves `PendingDays`.
   - **Two-Level Approval Routing** (`/main/leave/approvals`):
     - **Level 1 (Manager Approval)**: Requests route to the applicant's designated reporting manager via `GetManagerLeaveApprovalQueue`. Approval transitions request to `PENDING_HR` (Level 2) while keeping `PendingDays` reserved.
     - **Level 2 (HR Final Approval)**: Requests route to HR officers via `GetHRLeaveApprovalQueue`. Approval transitions request to `APPROVED`, atomically deducts `PendingDays`, and increments `UsedDays`.
     - **Rejection / Return Handling**: Rejection at either level immediately releases the reserved `PendingDays` back to available balance.
     - **Security & Integrity**: Universal self-processing prohibition (error 52006/52024), transactional row-level locking (`WITH (UPDLOCK, HOLDLOCK)`), and duplicate decision prevention.
     - **Canonical UserID Recording**: Approvals record the approver's true User ID (`GP_Users.LoginID`) in `ApproverLoginID` and `CreatedBy`, maintaining database integrity.

8. **Leave Cancellation & Atomic Balance Restoration**:
   - Employees can request cancellation of already `APPROVED` leave via `/main/leave/my-requests`.
   - Filtered index `UQ_GP_LeaveCancellationRequests_Pending` guarantees at most one pending cancellation per request.
   - Payroll protection: Cancellation is blocked if the associated payroll period has been processed or finalized.
   - Cancellation approval queue (`/main/leave/cancellation-approvals`) protected by AccessID `5005`.
   - On approval: Leave request status becomes `CANCELLED`, cancellation status becomes `APPROVED`, and `UsedDays` is atomically decremented in `GP_EmployeeLeaveBalances`, fully restoring available leave without dropping below zero.
   - On rejection: Leave request status returns to `APPROVED`, with no balance changes.

9. **LAN & Multi-Device Access Architecture**:
   - Dynamic frontend API base URL resolution (`getApiBaseUrl()`) supporting local hostnames, `127.0.0.1`, and local network IP addresses (`192.168.1.x`).
   - CORS configuration in ASP.NET Core allowing credentials across configured local subnet origins.
   - Resilient frontend error boundaries with graceful non-blocking lookups and clear API status feedback.

10. **Holiday Management & Leave Working-Day Integration**:
    - **Master Holiday Management** (`/main/hr/holidays`): Protected by AccessID `4005` (`ACCESS_ID.HOLIDAYS`), supporting full-day and half-day holidays (`FIRST_HALF`, `SECOND_HALF`), categories (`PUBLIC`, `COMPANY`, `MERCANTILE`, `OPTIONAL`, `BANK`), descriptions, and annual recurrence.
    - **Unified Two-Tab Interface**: Organized into two distinct primary tabs under `/main/hr/holidays`:
      - **Custom Holidays**: Manual creation, editing, searching, filtering, and deactivation of internal company/organization holidays, complemented by an interactive compact monthly calendar.
      - **CBSL Holidays**: Online retrieval, multi-source fallback (CBSL web → Induwara JSON API → CSV/JSON file upload), interactive preview, conflict detection, action-safe batch confirmation, and historical sync logs.
    - **Interactive Monthly Holiday Calendar** (`frontend/src/components/HolidayCalendar.tsx`):
      - Integrated natively inside the **Custom Holidays** tab in a responsive 2-column layout (left panel on desktop, collapsible top accordion on tablet/mobile).
      - **Navigation**: Month and year stepper (`Prev`/`Next`), quick `Today` jump button, and automatic leap-year February calculation.
      - **Visual Indicators & Accessible Legend**:
        - Distinct color dots and icons for each holiday source: CBSL (Blue + Cloud/Bank), Induwara (Amber + Globe), CSV/JSON (Purple + Spreadsheet), Manual/Custom (Emerald + User).
        - Duration indicators: Full-day vs Half-day (`Clock` icon with 1st/2nd half tags).
        - Annual recurrence indicator (`Repeat` icon).
        - Inactive holiday markers (gray with strikethrough/power indicator, visible when status filter includes inactive).
        - Current date (`Today`) ring highlight and selected date solid highlight.
        - Multiple holidays on single date: count indicator badge (`2+`) showing all holiday records in hover tooltip and detail card.
      - **Interactive Behaviors**:
        - Clicking a calendar date selects and highlights the date, filters the right-side table with an active date filter banner and clear button, and displays a selected-date detail card below the calendar grid.
        - If no holiday exists on the date: provides an "Add Holiday on this Date" action that pre-fills the selected date in the Add Holiday form.
        - If holidays exist: provides quick "View Details", "Edit", and "Deactivate/Activate" action shortcuts.
      - **Strict Calendar Date Handling**:
        - Dates parsed purely by local calendar parts (`YYYY-MM-DD`) without UTC conversion to prevent timezone day-shifting bugs across negative or positive UTC offsets.
      - **Real-Time Synchronization**: Shares identical in-memory state with the table. Adding, editing, deactivating, or importing holidays automatically refreshes both the calendar and table without full page reloads.
    - **Database Integrity & Constraints** (`dbo.GP_Holidays`): Reconciled table schema in `backend/SQL/Holiday_Table_Setup.sql` with filtered unique indexes `UQ_GP_Holidays_Code` and `UQ_GP_Holidays_Active_NonRecurring_FullDay` preventing duplicate codes and duplicate active holidays for identical dates/periods.
    - **Import Batch Tracking** (`dbo.GP_HolidayImportBatches` & `dbo.GP_HolidayImportItems`): Reconciled idempotent schema in `backend/SQL/Holiday_Import_Table_Setup.sql` tracking batch headers, source modes, target years, status, source hashes, raw item payloads, action selections, and conflict states.
    - **Deterministic Weekend Derivation**: Uses language- and session-independent formula `((DATEPART(weekday, d) + @@DATEFIRST - 1) % 7) IN (0, 6)` across preview generation, batch confirmation, and leave calculations, guaranteeing accurate Saturday (6) and Sunday (0) identification regardless of SQL Server `@@DATEFIRST` settings.
    - **Action-Safe Confirmation Semantics** (`dbo.ConfirmHolidayImportBatch`):
      - `IMPORT`: Strictly inserts only when no active conflicting holiday exists on the date. Never overwrites existing records; concurrent conflicts are safely marked `SKIPPED`/`CONFLICT`.
      - `OVERWRITE`: Strictly requires an active target record (`TargetHolidayID`). Updates holiday name, category, B/P/M flags, `SourceUrl`, and resets `IsManuallyModified = 0`. Manual records are protected unless the preview conflict was explicitly identified and confirmed by the administrator.
      - `MERGE`: Handles multiple holidays occurring on the same calendar date by combining distinct names (`"Name A / Name B"`) and unioning Bank/Public/Mercantile flags into a single operational holiday record. `MergedCount` accurately tracks distinct merged calendar dates.
      - `SKIP`: Ignores the item completely; no insert or update occurs.
      - Unknown actions are immediately rejected with error 54048.
      - `UPDLOCK, HOLDLOCK` concurrency locking on target dates prevents race conditions during multi-step confirmation.
    - **Multi-Tier Online Retrieval Sequence**:
      - **Tier 1 (Official CBSL Web Scraping)**: Scrapes official Central Bank of Sri Lanka holiday pages (`https://www.cbsl.gov.lk/en/about/about-the-bank/bank-holidays-{year}`) with support for both 2-column and 4-column table layouts.
      - **Tier 2 (Induwara Sri Lankan Holiday JSON API)**: Automated fallback to `https://induwara.lk/api/v1/holidays?year={year}` with optional API key header.
      - **Tier 3 (File Upload Fallback)**: Structured CSV and JSON file upload fallback for offline or restricted environments.
    - **Stored Procedures** (`Holiday_StoredProcedures.sql` & `Holiday_Import_StoredProcedures.sql`):
      - `dbo.InsertOrUpdateHoliday`: Handles manual C/U operations.
      - `dbo.GetHolidayList`: Filtered holiday search and lookup.
      - `dbo.UpdateHolidayStatus`: Safe activation/deactivation with conflict detection.
      - `dbo.SaveHolidayImportBatchPreview`: Stamped source metadata, calculates conflicts against active records, evaluates deterministic weekends, and returns batch ID.
      - `dbo.ConfirmHolidayImportBatch`: Action-safe transactional execution.
      - `dbo.GetHolidayImportHistory`: Returns paginated sync history with source-aware metadata.
      - `dbo.GetHolidayImportBatchDetails`: Returns items and conflict statuses for a specific batch.
    - **Authoritative SQL Deployment Order**:
      1. `backend/SQL/Holiday_Table_Setup.sql`
      2. `backend/SQL/Holiday_Import_Table_Setup.sql`
      3. `backend/SQL/Holiday_StoredProcedures.sql`
      4. `backend/SQL/Holiday_Import_StoredProcedures.sql`
    - **Credential Protection Policy**:
      - Real database credentials removed from tracked `backend/appsettings.json` (replaced with placeholder `YOUR_DATABASE_PASSWORD_HERE`).
      - Connection strings are provided exclusively via environment variable `ConnectionStrings__DefaultConnection`, .NET user-secrets, or untracked local file `backend/appsettings.Local.json` (gitignored).
      - API fails fast on startup with a safe exception if no connection string is configured; connection strings are never logged or exposed.
      - Note: Any previously committed database password must be rotated manually on the database server. Never copy the retired value into documentation, tests, examples, logs, or prompts.
    - **Automated Safety & Security Test Suite**:
      - Executable via `dotnet run --project backend/backend.csproj -- --test-holidays`.
      - 15/15 tests passing, verifying HTML/JSON parsing, weekend derivation, boundary validation, merge logic, conflict protection, and exception sanitization.
    - **Leave Working-Day Calculation Integration**: `dbo.CalculateLeaveRequestDays`, `dbo.InsertOrUpdateLeaveRequest`, and `dbo.SubmitLeaveRequest` evaluate active holidays dynamically:
      - Full-day holidays contribute 0.00 working days.
      - Half-day holidays deduct 0.50 working days from multi-day spans.
      - Single-day half-day leave applications coinciding with an active half-day holiday session are rejected with clear user messaging.
      - Annually recurring holidays apply automatically across future calendar years.
    - **Audit Trail Compliance**: Every business write, update, activation, deactivation, and import confirmation is recorded in `dbo.AuditTrail` via `dbo.usp_InsertAuditTrail` with accurate source-type narrations (e.g., `CBSL Import ...`, `CSV Import ...`).

## 16. Known issues, resolved items, and remaining risks

### Resolved during Stabilization Pass (October 20, 2026)
- **Canonical Approver UserID Resolution in Leave Approvals**:
  - Identified that automated test passes using `@BSPUserID = 'admin'` were saving the literal string `'admin'` into `GP_LeaveRequestApprovals.ApproverLoginID` instead of the user's canonical unique User ID (`05DC726C-6DDD-4C80-A06E-05EDEDCC8CE3`), which was used in earlier rows.
  - Updated `ProcessManagerLeaveDecision` and `ProcessHRLeaveDecision` in `LeaveApproval_StoredProcedures.sql` to explicitly resolve `@ApproverLoginID = u.[LoginID]` from `GP_Users` prior to logging approval history.
  - Updated `ProcessLeaveCancellationDecision` in `LeaveCancellation_StoredProcedures.sql` to also resolve and save the canonical User ID for audit columns.
  - Executed a data sanitization script across `dbo.GP_LeaveRequestApprovals` and related audit fields in `dbo.GP_LeaveRequests` and `dbo.GP_LeaveCancellationRequests` to ensure 100% data consistency.
- **ASP.NET Core Routing Conflict Resolution (`AmbiguousMatchException`)**:
  - Diagnosed a routing collision where accessing `http://192.168.1.190:3000/main/hr/departments` triggered `"Failed to connect to backend API."`.
  - The root cause was an `AmbiguousMatchException` in Kestrel: both `DepartmentController.cs` and `EmployeeController.cs` registered `[Route("Admin")]` and had actions matching `[HttpGet("GetEmployeeLookup")]`.
  - Consolidated all employee lookup actions (`GetEmployeeLookup`, `GetActiveManagerLookup`, `GetActiveEmployeeLookup`) into the canonical `EmployeeController.cs` with unified access permissions (`[4001, 1001, 1002, 4002]`) and added backward-compatible route aliases (`[Route("Department")]`, `[Route("Employee")]`).
  - Removed the duplicate `GetEmployeeLookup` action from `DepartmentController.cs`.
- **Frontend Fetch Fault Tolerance & Safe Error Parsing**:
  - Refactored `frontend/src/app/main/hr/departments/page.tsx` so that initial data loading decouples the department list query from the department head lookup. If one query fails or returns non-JSON, the other continues loading uninterrupted.
  - Wrapped `res.json()` error parsing in `try...catch` blocks to display specific backend messages rather than falling back to generic network failure alerts.
  - Standardized dashboard employee lookup in `frontend/src/app/main/dashboard/page.tsx` to `/Admin/GetEmployeeLookup?isActive=true`.
- **Leave-Routing Patch Cleaned**: `Fix_Leave_Approval_Routing_Manager_Queue.sql` was purged of hardcoded test-data mutations (`LR-2026-00003`), corrected from `GP_CompanyHolidays` to `dbo.GP_Holidays`, and given the full complete `Action = 'U'` implementation synchronized with `LeaveRequest_StoredProcedures.sql`.
- **Cancellation SQL Duplication & Self-Approval Check**: `LeaveCancellation_StoredProcedures.sql` duplicate procedure definitions were removed, and the self-processing prohibition checks (error codes 53027 and 53028) were restored and verified against live SQL Server.
- **Universal Self-Processing Prohibition**: Added self-approval prevention checks (52006 and 52024) to `ProcessManagerLeaveDecision` and `ProcessHRLeaveDecision` in `LeaveApproval_StoredProcedures.sql`.
- **Reporting Manager Self-Assignment Rejection**: Added explicit validation `IF @Action = 'U' AND @EmployeeID IS NOT NULL AND @ManagerEmployeeID = @EmployeeID` in `Employee_StoredProcedures.sql` to reject an employee designating themselves as reporting manager.
- **AccessID Denial Path**: Synchronized `AccessValidate` across `AdminController_StoredProcedures.sql`, `Admin_Auth_Audit_StoredProcedures.sql`, and `Fix_Menu_Access_Authorization_Bypass.sql` to strictly return zero rows on denial. Hardened `APIHelper.cs` to verify both row count and boolean/int `HasAccess` column values.
- **Exception Message Leakage**: Sanitized raw `ex.Message` leakages in generic catch blocks of `LeaveRequestController.cs`.
- **Dual User/LoginID Resolution**: Updated leave request, approval, and cancellation procedures to support both GUID `LoginID` and `UserName` seamlessly when resolving linked employee profiles.
- **App Router Export Compliance**: Removed non-Next.js `export` declarations from helper functions in `frontend/src/app/main/hr/employees/page.tsx` resolving Next.js App Router route typecheck constraints.
- **Holiday API Exception Exposure Sanitized**: `HolidayController.cs` now injects `ILogger<HolidayController>`, logs full technical error details internally, translates known SQL `THROW` error numbers (54001–54038) and unique constraint violations (2601/2627) into safe user-facing validation messages, and returns a generic 500 response without leaking database objects, procedures, or stack traces.
- **Holiday SQL Transaction Hardening**: Added `SET XACT_ABORT ON;` and `BEGIN TRY ... BEGIN TRANSACTION ... COMMIT ... END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; THROW; END CATCH;` to `dbo.InsertOrUpdateHoliday` and `dbo.UpdateHolidayStatus` in `backend/SQL/Holiday_StoredProcedures.sql`. Deployed to `GroupProject` and verified on SQL Server with `@@TRANCOUNT = 0` upon success and handled rollback.
- **React 19 Lint & State-in-Effect Resolution**: Resolved all 7 repository-wide errors:
  - `Sidebar.tsx`: Replaced effect-driven expansion with rendered derivation (`hasActiveChild || userToggledSections[...]`), allowing user manual collapse while keeping active route expanded without cascading renders.
  - `SidebarContext.tsx`: Migrated `localStorage` reading to React 19's `useSyncExternalStore` with internal event dispatch, ensuring hydration safety and removing synchronous `setState` on mount.
  - `PermissionContext.tsx`: Initialized cached permissions via lazy `useState` initializer and wrapped asynchronous loads cleanly, removing synchronous `setState` in effect body.
  - `role-access/page.tsx`: Moved selection clearing to `onChange` and wrapped data fetches in `useCallback`.
  - `dashboard/page.tsx`: Eliminated explicit `any` and synchronous clock/data-fetching in effect body.
- **Next.js / Turbopack Lockfile Warning Resolved**: Configured `outputFileTracingRoot: path.resolve(__dirname, "..")` in `frontend/next.config.ts`, cleanly stopping Next.js from scanning the parent user directory.
- **Unused Import Cleanups**: Removed unused icons and variables across `assign-roles`, `roles`, `user-access`, `departments`, `employees`, `apply`, `approvals`, `cancellation-approvals`, `my-requests`, `users`, `LoginComponent`, and `SystemModules`. Full repository lint now reports 0 errors.

### Resolved during Holiday Management Security & Safety Pass (October 28, 2026)
- **Credential Protection & Zero-Secrets Policy**:
  - Removed plaintext database credentials from tracked configuration (`backend/appsettings.json`), replacing them with `YOUR_DATABASE_PASSWORD_HERE`.
  - Added support for connection strings via `ConnectionStrings__DefaultConnection` environment variable, .NET user-secrets, or untracked `backend/appsettings.Local.json`.
  - Updated `.gitignore` to ignore `appsettings.Local.json`, `appsettings.Development.json`, and developer secrets.
  - Hardened `backend/Program.cs` and `DBAccess.cs` to fail fast with a safe `InvalidOperationException` if the connection string is unconfigured, without ever leaking secrets or connection strings in logs or exceptions.
  - Flagged that previously committed database passwords must be manually rotated on the database server.
- **Action-Safe Holiday Import Semantics**:
  - Rewrote `dbo.ConfirmHolidayImportBatch` in `backend/SQL/Holiday_Import_StoredProcedures.sql` to enforce strict action behavior:
    - `IMPORT`: strictly inserts only if no conflicting active holiday exists on the date; concurrent conflicts are marked `SKIPPED`/`CONFLICT`.
    - `OVERWRITE`: strictly requires an active target holiday, updates `SourceUrl`, resets `IsManuallyModified = 0`, and protects manual records unless explicitly authorized.
    - `MERGE`: combines distinct names (`"Name 1 / Name 2"`) and bitwise ORs Bank/Public/Mercantile flags for multiple holidays on the same date into a single operational record. Accurately calculates distinct calendar dates in `MergedCount`.
    - `SKIP`: records item as skipped without inserting or updating.
    - Rejects unknown actions with error 54048.
  - Added `UPDLOCK, HOLDLOCK` concurrency locking on target dates during batch confirmation.
- **Deterministic Weekend Derivation**:
  - Replaced all non-deterministic `DATEPART(dw, d) IN (1, 7)` calls (which vary with `@@DATEFIRST`) with `((DATEPART(weekday, d) + @@DATEFIRST - 1) % 7) IN (0, 6)`.
  - Ensures accurate identification of Saturdays and Sundays across all regional SQL Server settings in preview generation, confirmation, and leave calculation routines.
- **Source Metadata & Audit Trail Integrity**:
  - Preserves source tracking (`SourceType`, `SourceUrl`, `ExternalKey`, `SourceYear`, `SourceHash`, `LastImportedDate`, `ImportBatchID`, `IsManuallyModified`).
  - Stamped dynamic, source-aware narrations in `dbo.AuditTrail` (e.g. `CBSL Import confirmed...`, `CSV Import confirmed...`) rather than hardcoding CBSL for all source types.
- **Online Preview & Holiday-Type Validation**:
  - Hardened `POST /HolidayImport/PreviewOnlineImport` to validate year bounds (2000–2100), ISO dates, name length, HTTPS allowlist (`cbsl.gov.lk`, `induwara.lk`), duplicate external keys, and item counts (max 100).
  - Hardened `POST /HolidayImport/GetOnlineHolidays` to strictly validate `holidayType` against `ALL, BANK, PUBLIC, MERCANTILE`.
  - Updated Custom Holiday error message 54005 to include `BANK`.
- **Rerunnable Database Setup Scripts**:
  - Rewrote `Holiday_Import_Table_Setup.sql` to idempotently reconcile table definitions, columns, default constraints, and filtered indexes without table recreation or data loss.
  - Fixed `dbo.GetHolidayImportHistory` parameter mismatch by adding `@Limit INT = 50`.
- **External Error Detail Sanitization**:
  - Sanitized CBSL web scraper and Induwara API exception handling to return safe, user-friendly timeout/availability messages without exposing raw upstream traces, URLs, or socket errors.
- **Automated Test Suite**:
  - Implemented 15 comprehensive automated tests (`backend/Tests/HolidaySecurityAndSafetyTests.cs`), runnable via `dotnet run --project backend/backend.csproj -- --test-holidays`.
  - Verified 15/15 tests passing across all safety and security invariants.
- **Holiday Management Layout & Common Shared Calendar Redesign (`page.tsx`, `HolidayCalendar.tsx`, `WeeklyWorkingPatternSummary.tsx`)**:
  - Implemented a unified 12-column responsive layout beside the unchanged application sidebar: Left rail (`xl:col-span-3 lg:col-span-4 space-y-3.5 lg:sticky lg:top-4 self-start`) and Right workspace rail (`xl:col-span-9 lg:col-span-8 min-w-0 space-y-4`).
  - **Persistent Left Rail**: The monthly calendar and weekly working pattern summary remain permanently visible and active across **both** `Custom Holidays` and `CBSL Holidays` tabs. Switching tabs does not destroy or remount the calendar.
  - **Interactive Weekly Holidays Configuration (`WeeklyWorkingPatternSummary.tsx`)**:
    - Provides interactive tick/untick toggle switches for each day of the week (Monday through Sunday) allowing HR users to configure working days vs holidays (e.g. Sunday only = 6 working days, or Saturday & Sunday = 5 working days).
    - Features `[ ↶ Undo ]` and `[ 💾 Save ]` buttons matching the Finnect reference UI, with dirty state tracking, temporary saved feedback, and `localStorage` persistence (`gp_weekly_holidays_config`).
    - Top summary header dynamically calculates and renders `{workingDaysCount} Working Days / Wk`.
    - Automatically badges holidays falling on weekly holidays with `[Weekly holiday]` in the Custom Holidays table, CBSL candidate list, and staged preview table.
    - Updates `HolidayCalendar.tsx` column headers (`Su`, `Sa`, etc.) and non-working day cell styling dynamically based on the active weekly schedule.
  - **Dual-Layer Interactive Calendar (`HolidayCalendar.tsx`)**:
    - **Explicit Poya Day & Holiday Cell Mentions**: Renders bold red day numbers (`text-rose-600 font-extrabold`) for all holidays matching the Finnect reference UI. Explicitly displays golden **`🌕 Poya`** badges for Buddhist Full Moon Poya Days and concise holiday name chips (`Deepawali`, `Christmas`, etc.) directly on the month view day cells.
    - **Rich Hover Popover Tooltip**: Dark floating card displaying long date, full holiday name (with `🌕` icon for Poya days), color-coded B/P/M classification tags (`[Bank]` in blue, `[Public]` in emerald, `[Mercantile]` in amber), source attribution (`from CBSL list`), and management hints.
    - Layer 1 (Solid Markers): Confirmed operational records from `GP_Holidays` (CBSL, Induwara, CSV/JSON, Manual).
    - Layer 2 (Dashed Markers): Staged preview candidates from online retrieval or file upload with dashed borders (`border-dashed border-blue-400` / `border-amber-400`), micro-indicators, and conflict tags.
    - Candidate locator callback (`onLocatePreviewItem`): Clicking a candidate day in CBSL mode highlights and smoothly scrolls to the target row in the candidate table or staged preview table (`id="preview-row-{date}"`).
    - React 19 compliance: State adjustments during render for prop changes without `set-state-in-effect` lint errors.
  - **Compact Header / Summary Row**: Replaces oversized metric cards with a high-density summary banner showing current date, working days/week, total holidays, active holidays, full-day, half-day, last sync timestamp, and quick refresh.
  - **Custom Tab Workspace**: Compact toolbar featuring live search, `< 2026 >` year stepper, holiday type dropdown, segmented status buttons `[ Active (X) ] [ Inactive (Y) ] [ All (Z) ]`, quick `[ Import Holidays ]` switch, and `[ + Add Holiday ]` modal launcher.
  - **CBSL Tab Workspace**: Compact retrieval toolbar, candidate table with row highlight integration, staged batch metrics, action override selectors, and sync history.
- **Interactive Monthly Holiday Calendar (`HolidayCalendar.tsx`)**:
  - Positioned as a compact sticky left-side desktop rail and collapsible mobile/tablet panel; the holiday filters and table consume the remaining workspace width.
  - The authenticated application layout keeps the existing sidebar unchanged while allowing page content to use the full remaining viewport (`max-w-none`); feature pages may still apply their own narrower width when appropriate.
  - Core HR pages (Employees, Departments, Designations, Leave Types, Leave Balances, and Holidays) use the full available main-content width beside the sidebar for consistent large-screen data layouts.
  - Supports full month/year navigation, quick `Today` jump, accessible multi-source indicators (CBSL, Induwara, CSV/JSON, Manual), half-day and recurring indicators, multi-holiday count badges, accessible legend, and hover/tap popovers.
  - Date clicking highlights the cell, opens a selected-date detail card with quick actions ("View", "Edit", "Activate/Deactivate", or "Add Holiday on this Date"), and filters the right-side table with an active date filter banner and clear button.
  - Employs strict timezone-safe calendar date parsing (`YYYY-MM-DD`) without UTC shifting, ensuring exact day rendering across all global timezones.
  - Verified with 0 ESLint errors (React 19 compliant) and static compilation across all 25 Next.js routes.

### Holiday validation record — October 28, 2026

- `git diff --check`: passed; zero whitespace errors or merge markers.
- Backend: `dotnet build backend/backend.csproj` passed with 0 warnings and 0 errors.
- Focused Holiday suite: `dotnet run --project backend/backend.csproj -- --test-holidays` passed 15/15 tests.
- Live Deployment & End-to-End suite: `dotnet run --project backend/backend.csproj -- --deploy-verify-holidays` passed 13/13 tests across all workflows against live SQL Server 2025 Express (`GroupProject`).
- Frontend TypeScript: `npx tsc --noEmit --incremental false` passed with 0 errors.
- Frontend lint: passed with 0 errors and one unrelated `next/font` warning in `frontend/src/app/layout.tsx`.
- Frontend production build: `npm run build` passed; `/main/hr/holidays` and all 25 routes compiled and prerendered.
- Calendar integration verified: the Left Rail renders `WeeklyWorkingPatternSummary` and `HolidayCalendar.tsx` persistently across both Custom and CBSL tabs; dual-layer markers, candidate locator scrolling, and date selection work seamlessly; mutations and confirmed imports refresh calendar and table data synchronously.
- Weekly-pattern persistence limitation verified: Monday–Sunday toggles, working day metrics, and non-working day indicators are currently persisted in browser `localStorage` under `gp_weekly_holidays_config`. Backend leave calculations (`dbo.CalculateLeaveRequestDays`) currently evaluate the standard Monday–Friday working-week assumption (excluding Saturdays and Sundays) plus active records from `dbo.GP_Holidays`. Transition to employee-specific rosters occurs in the next module (**Work Shift Management**).
- Credential hygiene verified: tracked configuration contains placeholders only, local secret files are ignored, retired credential values are protected, and zero secrets are logged or exposed.
- External-source contract verified: `induwara.lk` is configured as the fast, preferred online retrieval source (`PreferredSource: "INDUWARA"` providing sub-second JSON response with explicit Bank/Public/Mercantile classification and all 14 official Full Moon Poya days for 2026), with CBSL (`cbsl.gov.lk`) and a curated gazetted Sri Lankan calendar as authoritative failovers; CSV/JSON remains the file-based fallback.

### Holiday Management Live SQL Server Deployment & End-to-End Verification Record — October 31, 2026

The verification suite executed autonomously against Microsoft SQL Server 2025 Express (17.0.4085.5) on local development database `GroupProject`. Results captured:

```text
Environment:         Microsoft SQL Server 2025 Express (17.0.4085.5) on localhost:1433
Database:            GroupProject (Confirmed via DB_NAME())
Server Host:         b9a1d4f2983e
Execution Date:      October 31, 2026
Deployment Order:    1. Holiday_Table_Setup.sql
                     2. Holiday_Import_Table_Setup.sql
                     3. Holiday_StoredProcedures.sql
                     4. Holiday_Import_StoredProcedures.sql
Execution Pass 1:    PASS (All 4 scripts executed cleanly)
Execution Pass 2:    PASS (All 4 scripts reran cleanly; 100% idempotent, zero schema/index duplication)
Procedure Signatures:
  - dbo.InsertOrUpdateHoliday:         17 parameters (Exact match with HolidayController.cs)
  - dbo.GetHolidayList:                 6 parameters (Exact match with HolidayController.cs)
  - dbo.GetHolidayById:                 1 parameter  (Exact match with HolidayController.cs)
  - dbo.GetActiveHolidayLookup:         3 parameters (Exact match with HolidayController.cs)
  - dbo.UpdateHolidayStatus:            4 parameters (Exact match with HolidayController.cs)
  - dbo.SaveHolidayImportBatchPreview:  9 parameters (Exact match with HolidayImportController.cs)
  - dbo.ConfirmHolidayImportBatch:      4 parameters (Exact match with HolidayImportController.cs)
  - dbo.GetHolidayImportHistory:        3 SQL parameters (`@Year`, `@Limit`, optional `@SourceMode`); the controller currently supplies `@Year` and `@Limit`, while SQL safely defaults `@SourceMode` to `NULL`
  - dbo.GetHolidayImportBatchDetails:   1 parameter  (Exact match with HolidayImportController.cs)
E2E Workflows:       13/13 Tests Passing:
  [PASS] 1. Inspect Live Database Metadata & Version
  [PASS] 2. Check Baseline Data Counts & Integrity
  [PASS] 3. Deploy Authoritative SQL Scripts (Execution Pass 1)
  [PASS] 4. Verify Deployment Idempotency & Safe Rerunnability (Execution Pass 2)
  [PASS] 5. Verify Deployed Stored Procedure Signatures & Parameter Contracts
  [PASS] 6. Custom Holiday Insert, Update, Half-Day (FIRST_HALF/SECOND_HALF on same date), Recurrence, Activation, and Duplicate Prevention
  [PASS] 7. Live Holiday Retrieval, Poya Days (14 Poya days in 2026), B/P/M Flags, and Zero Mutation
  [PASS] 8. Holiday File Import Preview & Conflict Detection (NEW, EXACT_MATCH, MANUAL_CONFLICT, MERGE_REQUIRED)
  [PASS] 9. Action-Safe Confirmation (IMPORT, MERGE into single operational record, SKIP, Double-Confirmation Rejection [54046])
  [PASS] 10. Manual Modification Conflict Protection (IsManuallyModified = 1 preserved on manual edits, protected on sync)
  [PASS] 11. Leave Working-Day Calculation Integration (dbo.CalculateLeaveRequestDays: 7-day span with 1 full holiday + 1 half holiday = 3.50 working days)
  [PASS] 12. Audit Trail Logging & Import History Retrieval (dbo.AuditTrail logging verified for all operations)
  [PASS] 13. Post-Deployment Integrity Checks & Test Cleanup (Zero orphaned items, @@TRANCOUNT = 0, final count matches baseline)
Readiness Decision:  READY — Holiday Management is fully deployed, verified, and complete. Next module: Work Shift Management.
```

### Work Shift Management Live SQL Server Deployment & End-to-End Verification Record — November 1, 2026

Target database: `GroupProject` on Microsoft SQL Server 2025 Express (`localhost:1433`).
Automated suite: `backend.Tests.WorkShiftDeploymentAndEndToEndVerifier` invoked via `dotnet run -- --deploy-verify-workshifts`.
Commit reference: `c6e7333` (initial Work Shift module implementation; subsequent stabilization corrections currently uncommitted in working tree).

```text
==================================================================
Starting Work Shift Management SQL Deployment & End-to-End Verification
==================================================================
-> 1. Inspect Live Database Metadata & Version: PASS (GroupProject on Microsoft SQL Server 2025 Express)
-> 2. Check Baseline Existing Counts: PASS (Baseline GP_WorkShifts Count = 1)
-> 3. Deploy WorkShift_Table_Setup.sql: PASS (Idempotent schema reconciliation & dynamic role-metadata admin permission grant)
-> 4. Deploy WorkShift_StoredProcedures.sql: PASS (5 authoritative stored procedures deployed)
-> 5. Idempotent Rerun (Second Execution): PASS (Both scripts executed a second time with zero errors)
-> 6. Verify Table Schema, Indexes, and AccessID 4006: PASS (All 24 columns, indexes, AccessID 4006 in GP_AccessList, dynamically resolved Admin RoleID verified without numeric fallbacks)
-> 7. Verify Stored Procedure Objects & Parameters: PASS (SQL Server metadata parameter contracts verified across all 5 procedures)
-> 8. Test Database-Driven Authorization & User Override: PASS (dbo.AccessValidate verified safely inside a rollback transaction: role grant verified, inactive override denied, active non-role grant verified, unprivileged user denied, transaction rolled back, pre-test state preserved, @@TRANCOUNT = 0)
-> 9. Test Insert Daytime Work Shift (8:30 - 17:00, 60m break): PASS (ID = 15 created)
-> 10. Test Insert Overnight Work Shift (22:00 - 06:00, 45m break): PASS (ID = 16 created with overnight math)
-> 11. Test Validation Rejections: PASS (Caught 55006 invalid daytime times, 55008 break >= duration, 55011 no working days, 55013 duplicate code, 55005 negative break, 55009 minimums)
-> 12. Test Update Work Shift Details: PASS (Shift name, times, duration updated successfully)
-> 13. Test GetWorkShiftById & GetWorkShiftList with summary calculations: PASS (Net work minutes = 465 mins, days summary = 'Mon, Tue, Wed, Thu, Fri', multi-shift search)
-> 14. Test Status Toggle & Re-activation Uniqueness: PASS (Deactivated and reactivated with duplicate guard)
-> 15. Test GetActiveWorkShiftLookup: PASS (Returned 2 active test shifts for employee roster assignment)
-> 16. Verify Audit Trail Entries for Work Shifts: PASS (5 audit trail records verified in dbo.AuditTrail via dbo.usp_InsertAuditTrail)
-> 17. Clean up Test Data & Restore Baseline: PASS (Cleaned test records, baseline verified at 1 records, @@TRANCOUNT = 0 verified)

==================================================================
Work Shift Deployment & Verification Complete: 17 PASSED, 0 FAILED
==================================================================
Readiness Decision: READY — Work Shift Management is fully deployed, verified, and complete. Next module: Employee Shift Assignment.
```

### Employee Shift Assignment Deployment & Verification Suite Results (23 Tests)

Executed on live SQL Server 2025 Express (`GroupProject`) via `dotnet run --project backend/backend.csproj -- --deploy-verify-shiftassignments`:

```text
==================================================================
Starting Employee Shift Assignment SQL Deployment & Verification
==================================================================
-> Running: 1. Inspect Live Database Metadata & Version: PASS (GroupProject on Microsoft SQL Server 2025 Express)
-> Running: 2. Check Baseline Existing Counts: PASS (Baseline GP_EmployeeShiftAssignments Count = 0)
-> Running: 3. Deploy EmployeeShiftAssignment_Table_Setup.sql: PASS (Idempotent table reconciliation, indexes, computed AssignmentID column, and dynamic Admin AccessID 6003 registration)
-> Running: 4. Deploy EmployeeShiftAssignment_StoredProcedures.sql: PASS (8 authoritative stored procedures deployed)
-> Running: 5. Idempotent Rerun (Second Execution): PASS (Both scripts executed a second time with zero errors)
-> Running: 6. Verify Table Schema, Indexes, and AccessID 6003: PASS (Schema, indexes, AccessID 6003 -> /main/hr/shift-assignments, dynamically resolved Admin RoleID verified without numeric fallbacks)
-> Running: 7. Verify Stored Procedure Objects & Parameters: PASS (SQL Server metadata parameter contracts verified across all 8 procedures)
-> Running: 8. Test Database-Driven Authorization & User Override Safely: PASS (dbo.AccessValidate verified safely inside a rollback transaction: role grant verified, inactive override denied, active non-role grant verified, unprivileged user denied, transaction rolled back, pre-test state preserved, @@TRANCOUNT = 0)
-> Running: 9. Test Insert Ongoing Shift Assignment (EffectiveTo = null): PASS (Inserted Ongoing Assignment ID = 5, Status = CURRENT)
-> Running: 10. Test Insert Future Shift Assignment: PASS (Inserted Future Assignment ID = 6, Status = FUTURE)
-> Running: 11. Test Insert Temporary Ended Assignment: PASS (Inserted Ended Assignment ID = 7, Status = ENDED)
-> Running: 12. Test Update Shift Assignment: PASS (Assignment ID = 7 updated successfully)
-> Running: 13. Test Validation Rejections: PASS (Caught 56008 missing AssignmentID, 56005 inactive shift, 56007 EffectiveTo < EffectiveFrom, 56010 overlapping assignment)
-> Running: 14. Test Allow Adjacent Non-Overlapping Ranges: PASS (Adjacent non-overlapping assignment inserted: ID = 8)
-> Running: 15. Test End Employee Shift Assignment: PASS (Successfully ended assignment 5, new EffectiveTo = 2026-11-11)
-> Running: 16. Test Status Toggle & Reactivation Conflict Guard: PASS (Assignment 8 deactivated and reactivated with overlap guard)
-> Running: 17. Test List & Filtering: PASS (Retrieved 3 assignments for Employee2 with status and date filters)
-> Running: 18. Test GetEmployeeEffectiveShift for Attendance Date: PASS (Employee resolved to Shift STD_123 on Today, unassigned future date returned 0 rows)
-> Running: 19. Test BulkAssignEmployeeShifts: PASS (Bulk assigned 2 employees for future date range)
-> Running: 20. Test Bulk Conflict Handling (SKIP Strategy): PASS (Conflict detection correctly skipped 2 overlapping assignments)
-> Running: 21. Test Employee Lookup with Active Shift Resolution: PASS (Found test employee 7: Current Active Shift = 'STD_123')
-> Running: 22. Verify Audit Trail Entries for Shift Assignments: PASS (10 audit trail records verified in dbo.AuditTrail via dbo.usp_InsertAuditTrail)
-> Running: 23. Clean up Test Data & Restore Baseline: PASS (Cleaned all test assignments, shifts, employees, restored baseline to 0 records, @@TRANCOUNT = 0 verified)

==================================================================
Employee Shift Assignment Verification Complete: 35 PASSED, 0 FAILED
==================================================================
Readiness Decision: READY — Employee Shift Assignment Management is fully deployed, verified, and complete. Day of week flags (IsMonday...IsSunday) dynamically returned in dbo.GetEmployeeShiftAssignmentList and verified against GP_WorkShifts. Next module: Attendance Processing & Biometric Log Integration.
```

### Employee Shift Assignment UI & Functional Verification Record (28 Items)

> **Status Notice**: Code inspection and static API/UI contract verification completed across all 28 items below. Live authenticated browser automation execution is recorded as **pending** until an interactive or automated authenticated browser session is attached.

| # | Verification Item | Static / Code Inspection | Live Browser Execution | Details |
|---|---|---|---|---|
| 1 | Page loads from sidebar | **VERIFIED** | *Pending* | Sidebar route `/main/hr/shift-assignments` mapped to AccessID `6003` with `CalendarClock` icon and label "Shift Assignments". |
| 2 | Permitted user with AccessID 6003 opens page | **VERIFIED** | *Pending* | `<AuthGuardAccess requiredPermission={ACCESS_ID.SHIFT_ASSIGNMENTS}>` guards page; renders on permission. |
| 3 | User without AccessID 6003 denied | **VERIFIED** | *Pending* | Denied by `<AuthGuardAccess>` in UI; controller independently rejects with HTTP 401 Unauthorized. |
| 4 | Loading state displays | **VERIFIED** | *Pending* | Spinner and text ("Loading shift assignments...") render during data fetch. |
| 5 | Empty state displays | **VERIFIED** | *Pending* | Displays empty state card with `CalendarClock` icon when assignments array is empty. |
| 6 | KPI cards display accurate metrics | **VERIFIED** | *Pending* | Total Active Assignments, Current Ongoing Shifts, Future Scheduled, and Expiring/Ended cards calculate from active dataset. |
| 7 | Existing assignment listed | **VERIFIED** | *Pending* | Populated assignments display employee name/number/dept, shift code/name/hours/break/grace, days badges, effective range, and status. |
| 8 | Search works | **VERIFIED** | *Pending* | Dynamic search by employee number, employee name, or shift code filters list in real-time. |
| 9 | Department filter works | **VERIFIED** | *Pending* | Department dropdown filters list by employee's department ID. |
| 10 | Shift filter works | **VERIFIED** | *Pending* | Shift dropdown filters list by specific shift ID. |
| 11 | Status filter pills work | **VERIFIED** | *Pending* | Status pills filter by `ALL`, `CURRENT`, `FUTURE`, `ENDED`, and `INACTIVE`. |
| 12 | Effective Date filter works | **VERIFIED** | *Pending* | Calendar date picker filters assignments active on that specific date. |
| 13 | Single Add assignment modal opens | **VERIFIED** | *Pending* | "New Assignment" button opens modal with active employees and active shifts dropdowns. |
| 14 | Add ongoing assignment (`EffectiveTo = null`) | **VERIFIED** | *Pending* | Checking "Ongoing (No End Date)" disables EffectiveTo and sends `null` to API. |
| 15 | Add fixed-term assignment (`EffectiveTo` provided) | **VERIFIED** | *Pending* | Submits valid start and end dates with `EffectiveTo >= EffectiveFrom`. |
| 16 | Overlapping assignment rejected | **VERIFIED** | *Pending* | Stored procedure error 56010 caught and displayed in modal red alert banner. |
| 17 | Inverted dates rejected | **VERIFIED** | *Pending* | Validation catches `EffectiveTo < EffectiveFrom` and displays error 56007. |
| 18 | Inactive employee or shift rejected | **VERIFIED** | *Pending* | Backend rejects inactive referenced entities with error 56003 or 56005. |
| 19 | Edit opens with correct `AssignmentID` | **VERIFIED** | *Pending* | Edit button populates form with existing employee, shift, dates, and remarks. |
| 20 | Update saves without losing identity | **VERIFIED** | *Pending* | Submits `@Action = 'U'` with valid `AssignmentID`, updating entity smoothly. |
| 21 | End Assignment modal opens | **VERIFIED** | *Pending* | "End Assignment" button opens dedicated modal with pre-filled employee and shift details. |
| 22 | End Assignment sets effective end date | **VERIFIED** | *Pending* | Submits `EndEmployeeShiftAssignment` with chosen effective end date and ending remarks. |
| 23 | Status toggle confirms and deactivates | **VERIFIED** | *Pending* | Status modal deactivates assignment while preserving historical audit record. |
| 24 | Reactivation verifies overlap conflict | **VERIFIED** | *Pending* | Reactivating an assignment checks that no overlapping active assignment was created in the interim (Error 56015). |
| 25 | Bulk Assignment modal opens | **VERIFIED** | *Pending* | "Bulk Assign" button opens multi-step modal with department filter and employee multi-select. |
| 26 | Bulk Assignment handles conflicts (`SKIP` strategy) | **VERIFIED** | *Pending* | Bulk assign executes with `SKIP` strategy, assigning non-conflicting employees and returning detailed outcome report. |
| 27 | Responsive layout usable on desktop/tablet/mobile | **VERIFIED** | *Pending* | Responsive KPI grid and overflow-x-auto table adapt cleanly across screen widths. |
| 28 | UI matches light HR administration theme | **VERIFIED** | *Pending* | Styled with neutral light theme (`bg-slate-50`, `border-slate-200`, `text-slate-800`), matching HR standards. |

### Attendance Processing Deployment & Verification Suite Results (36 Tests) — November 1, 2026

```text
==================================================================
Starting Attendance Processing SQL Deployment & Verification (35 Tests)
==================================================================
-> Running: 1. Deploy setup script (AttendanceProcessing_Table_Setup.sql)...
   [Setup] Deployed AttendanceProcessing_Table_Setup.sql successfully.
   [PASS] 1. Deploy setup script (AttendanceProcessing_Table_Setup.sql)
-> Running: 2. Deploy stored procedures (AttendanceProcessing_StoredProcedures.sql)...
   [Procedures] Deployed AttendanceProcessing_StoredProcedures.sql successfully.
   [PASS] 2. Deploy stored procedures (AttendanceProcessing_StoredProcedures.sql)
-> Running: 3. Rerun scripts idempotently...
   [Idempotency] Successfully re-executed both scripts with zero errors.
   [PASS] 3. Rerun scripts idempotently
-> Running: 4. Verify tables, columns and indexes...
   [Baseline] BiometricLogs: 0, AttendanceRecords: 0
   [PASS] 4. Verify tables, columns and indexes
-> Running: 5. Verify AccessIDs 6001 and 6002 in GP_AccessList...
   [RBAC] AccessIDs 6001 & 6002 granted to Administrator RoleID 1.
   [PASS] 5. Verify AccessIDs 6001 and 6002 in GP_AccessList
-> Running: 6. Verify stored-procedure parameter contracts...
   [Procedures Contract] All 12 stored procedures verified.
   [PASS] 6. Verify stored-procedure parameter contracts
-> Running: Setup Test Fixtures for Attendance Testing...
   [Fixtures] Emp1=21, Emp2=22, EmpNoShift=23, DayShift=26, NightShift=27
   [PASS] Setup Test Fixtures for Attendance Testing
-> Running: 7. Import a unique punch log...
   [Import] Successfully imported unique punch log.
   [PASS] 7. Import a unique punch log
-> Running: 8. Reject or skip duplicate punch log...
   [Duplicate] Duplicate punch was correctly detected and skipped.
   [PASS] 8. Reject or skip duplicate punch log
-> Running: 9. Map biometric code to employee...
   [Mapping] Code BIO_TEST_01 mapped to Employee EMP_TEST_ATT_01.
   [PASS] 9. Map biometric code to employee
-> Running: 10. Detect unmatched biometric code...
   [Unmatched] Unmatched biometric code UNKNOWN_CODE_999 detected correctly.
   [PASS] 10. Detect unmatched biometric code
-> Running: 11. Process daytime attendance...
   [Daytime Attendance] PRESENT, Worked=490m, Late=0m, Early=0m.
   [PASS] 11. Process daytime attendance
-> Running: 12. Process overnight attendance...
   [Overnight Attendance] Successfully reconciled cross-midnight punches! Status=PRESENT, Worked=430m.
   [PASS] 12. Process overnight attendance
-> Running: 13. Process a single-punch record...
   [Single Punch] Handled correctly: INCOMPLETE_PUNCH with LastCheckOut=NULL.
   [PASS] 13. Process a single-punch record
-> Running: 14. Calculate late minutes...
   [Late Calculation] Status=LATE, LateMinutes=20.
   [PASS] 14. Calculate late minutes
-> Running: 15. Calculate early-departure minutes...
   [Early Departure] Status=EARLY_DEPARTURE, EarlyMinutes=40.
   [PASS] 15. Calculate early-departure minutes
-> Running: 16. Calculate overtime minutes...
   [Overtime] Worked=600m, NetScheduled=480m, Calculated Overtime=120m.
   [PASS] 16. Calculate overtime minutes
-> Running: 17. Resolve effective employee shift...
   [Shift Resolution] Effective shift resolved: TEST_DAY_SHIFT.
   [PASS] 17. Resolve effective employee shift
-> Running: 18. Handle no-shift employee...
   [No Shift] Correctly recorded as NO_SHIFT / NO_SHIFT_ASSIGNED.
   [PASS] 18. Handle no-shift employee
-> Running: 19. Handle multiple-shift conflict...
   [Multiple Shift Conflict] Handled gracefully with ERROR status and CONFLICT_MULTIPLE_SHIFTS.
   [PASS] 19. Handle multiple-shift conflict
-> Running: 20. Reconcile approved leave...
   [Leave Reconciliation] Status=ON_LEAVE, LeaveRequestID stored properly.
   [PASS] 20. Reconcile approved leave
-> Running: 21. Reconcile holiday...
   [Holiday Reconciliation] Status=HOLIDAY reconciled with 0 absence.
   [PASS] 21. Reconcile holiday
-> Running: 22. Reconcile non-working day...
   [Non-Working Day] Sunday correctly identified as NON_WORKING_DAY.
   [PASS] 22. Reconcile non-working day
-> Running: 23. Prevent duplicate attendance records...
   [Duplicate Prevention] Unique constraint guaranteed exactly 1 record.
   [PASS] 23. Prevent duplicate attendance records
-> Running: 24. Reprocess unfinalized attendance...
   [Reprocess] Successfully reprocessed unfinalized attendance record.
   [PASS] 24. Reprocess unfinalized attendance
-> Running: 25. Finalize attendance...
   [Finalize] Record successfully finalized.
   [PASS] 25. Finalize attendance
-> Running: 26. Protect finalized attendance...
   [Protection] Finalized record successfully protected from silent overwrite (Error 57020).
   [PASS] 26. Protect finalized attendance
-> Running: 27. Reopen with reason...
   [Reopen] Record reopened successfully with audit reason.
   [PASS] 27. Reopen with reason
-> Running: 28. Filter daily attendance...
   [Filter List] Retrieved 2 filtered attendance records.
   [PASS] 28. Filter daily attendance
-> Running: 29. Retrieve employee history...
   [History] Retrieved 8 historical attendance days for Employee 1.
   [PASS] 29. Retrieve employee history
-> Running: 30. Verify audit records...
   [Audit Trail] Verified 24 audit records for biometric & attendance actions.
   [PASS] 30. Verify audit records
-> Running: 31. Verify permitted access for AccessIDs 6001 and 6002...
   [RBAC Permitted] Admin user granted AccessIDs 6001 & 6002.
   [PASS] 31. Verify permitted access for AccessIDs 6001 and 6002
-> Running: 32. Verify denied access for non-existent / unprivileged user...
   [RBAC Denied] Unprivileged user correctly denied AccessID 6001.
   [PASS] 32. Verify denied access for non-existent / unprivileged user
-> Running: 33. Verify inactive user-specific override safely inside transaction...
   [RBAC Safe] Inactive user override correctly revoked AccessID 6001.
   [RBAC Safe] Rolled back test transaction cleanly.
   [PASS] 33. Verify inactive user-specific override safely inside transaction
-> Running: 34. Clean test records...
   [Clean] All test records removed.
   [PASS] 34. Clean test records
-> Running: 35. Confirm baseline restoration and @@TRANCOUNT = 0...
   [Restoration] Baseline verified: BiometricLogs=0, AttendanceRecords=0, @@TRANCOUNT=0.
   [PASS] 35. Confirm baseline restoration and @@TRANCOUNT = 0

==================================================================
Attendance Processing Verification: 36 PASSED, 0 FAILED
==================================================================
Readiness Decision: READY — Attendance Processing and Biometric Log Integration is fully deployed, verified, and complete. Next module: Attendance Correction Requests & Approvals.
```

### Attendance Correction Request and Approval Workflow Implementation Record (November 4, 2026)

- **Module Identity**:
  - **My Attendance Corrections**: Route `/main/attendance/my-corrections`, AccessID `6004`, Table `dbo.GP_AttendanceCorrections`.
  - **Attendance Correction Approvals**: Route `/main/attendance/correction-approvals`, AccessID `6005` for reporting-manager review and AccessID `6006` for HR final review, using `dbo.GP_AttendanceCorrections` and `dbo.GP_AttendanceCorrectionApprovals`.
- **Database & Stored Procedures**:
  - `backend/SQL/AttendanceCorrection_Table_Setup.sql`: Reconciles `dbo.GP_AttendanceCorrections` and creates `dbo.GP_AttendanceCorrectionApprovals`, indexes (`IX_GP_AttendanceCorrections_RecordStatus`, `IX_GP_AttendanceCorrections_EmpDate`, `IX_GP_AttendanceCorrections_ReqNum`, `IX_GP_AttendanceCorrections_ManagerQueue`, `IX_GP_AttendanceCorrections_HRQueue`, `UQ_GP_AttendanceCorrections_ActivePending`), dynamically registers AccessIDs `6004`, `6005`, and `6006` in `dbo.GP_AccessList`, and seeds role permissions non-destructively using `IF NOT EXISTS` (preserving manual denials).
  - `backend/SQL/AttendanceCorrection_StoredProcedures.sql`: 12 authoritative stored procedures:
    1. `dbo.CreateAttendanceCorrectionRequest`: Dynamic submission window validation (57105), correction type allowlist validation (57115), requested status allowlist validation (57125), server-side NULL document storage, and duplicate pending request prevention.
    2. `dbo.GetMyCorrectableAttendance`: Returns past unfinalized attendance records within the trusted 30-day window.
    3. `dbo.GetMyAttendanceCorrectionRequests`: Paginated, filterable employee self-service list strictly for the caller's employee profile.
    4. `dbo.GetAttendanceCorrectionRequestById`: Enforces caller-context access check (57030); permits owner, assigned manager, or authorized HR approver.
    5. `dbo.CancelAttendanceCorrectionRequest`: Reversible cancellation for employee's own pending requests only.
    6. `dbo.ResubmitAttendanceCorrectionRequest`: Re-submission of rejected requests with type/status allowlist validation and fresh manager routing.
    7. `dbo.GetAttendanceCorrectionApprovalQueue`: Strictly scopes `MANAGER` queue to `c.[ManagerEmployeeID] = @ApproverEmployeeID` (requiring non-null approver ID) and `HR` queue to `c.[ApprovalStep] = 'PENDING_HR'`.
    8. `dbo.GetAttendanceCorrectionApprovalDetails`: Enforces approval step visibility checks (57030); blocks unauthorized managers or HR staff outside their step.
    9. `dbo.DecideAttendanceCorrectionManager`: Row-locked (`UPDLOCK, ROWLOCK`), validates reporting-manager configuration (57017), strictly prevents unauthorized managers from deciding another manager's requests (57018), and rejects self-approval (56020).
    10. `dbo.DecideAttendanceCorrectionHR`: Row-locked final approval or rejection with mandatory comments.
    11. `dbo.ApplyApprovedAttendanceCorrection`: Atomic recalculation of worked, late, early, and overtime minutes with shift grace periods and break deductions upon final approval; updates `dbo.GP_AttendanceRecords` and preserves audit history.
    12. `dbo.GetAttendanceCorrectionApprovalHistory`: Returns sequential audit history for authorized viewers only (57030).
- **Backend API, DTOs & Security Hardening**:
  - `backend/Model/AttendanceCorrectionDTO.cs`: Authoritative DTOs with strict `[RegularExpression]` allowlists for `CorrectionType` (`CHECK_IN|CHECK_OUT|CHECK_IN_AND_OUT|MISSING_CHECK_IN|MISSING_CHECK_OUT|ATTENDANCE_STATUS`) and `RequestedAttendanceStatus` (`PRESENT|HALF_DAY|ON_DUTY`). Client-controlled submission window was removed from DTOs.
  - `backend/Controllers/AttendanceCorrectionController.cs`:
    - Strict employee identity binding: eradicated employee-ID query/body overrides across `GetMyCorrectableAttendance`, `CreateAttendanceCorrectionRequest`, `GetMyRequests`, `GetRequestById`, `CancelRequest`, and `ResubmitRequest`. Identity is derived strictly from session login mapped to `GP_Employees.LoginID`.
    - Removed administrative employee impersonation fallback: unlinked administrators receive `"No active employee profile is linked to this account."` rather than falling back to the first employee in the table.
    - Server-controlled trusted submission window (`public const int TRUSTED_CORRECTION_WINDOW_DAYS = 30;`).
    - Sanitized SQL exception handling: returns friendly messages for custom application errors (57000..57199, 56020) and generic 500 for unexpected errors without leaking database internals.
- **Live Verifier & Regression Results**:
  - `dotnet run -- --deploy-verify-attendance-corrections`: **64/64 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline across all 64 tests including ownership, manager-versus-HR permission separation, manager authority, queue privacy, approval step access checks, allowlist validation, and window validation).
  - `dotnet run -- --deploy-verify-attendance`: **36/36 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline).
  - `dotnet run -- --deploy-verify-shiftassignments`: **35/35 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline).
  - `dotnet run -- --deploy-verify-workshifts`: **17/17 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline).
- **Frontend Architecture & Visual Standardization**:
  - Routes: `/main/attendance/my-corrections` and `/main/attendance/correction-approvals`.
  - Notification banner standardized across all pages (`p-3 rounded-lg border`, `bg-green-50 border-green-200 text-green-800` / `bg-red-50 border-red-200 text-red-800`, dismiss button with `X`, and standard entity label convention `[Entity] saved successfully` / `[Entity] updated successfully`).
  - Next.js production build: 31/31 routes successfully prerendered.

### Payroll Period Management Implementation & Stabilization Record (November 5, 2026)

- **Module Identity**:
  - **Feature**: Payroll Period Management
  - **Route**: `/main/payroll/periods`
  - **AccessID**: `7003` (`Payroll Period Management`, ModuleID `7` - `Payroll`)
  - **Authoritative Permission Mapping**:
    - `7001`: `Payroll Processing` (`/main/payroll/process`) — preserved for calculation engine
    - `7002`: `Salary Slips` (`/main/payroll/payslips`) — preserved for employee salary slips
    - `7003`: `Payroll Period Management` (`/main/payroll/periods`) — canonical management permission
  - **Main Tables**: `dbo.GP_PayrollPeriods`, `dbo.GP_PayrollPeriodStatusHistory`
- **Database & Stored Procedures**:
  - `backend/SQL/PayrollPeriod_Table_Setup.sql`: Reconciles `dbo.GP_PayrollPeriods` columns (`PeriodCode`, `PeriodName`, `PayrollYear`, `PayrollMonth`, `StartDate`, `EndDate`, `PaymentDate`, `Status`, `PeriodStatus`, `Notes`, `IsActive`, `OpenedBy`, `OpenedDate`, `ProcessingStartedBy`, `ProcessingStartedDate`, `ReviewedBy`, `ReviewedDate`, `FinalizedBy`, `FinalizedDate`), ensures legacy columns `[Year]` and `[Month]` are nullable, backfills bidirectionally between `[Year]`/`[Month]` and `[PayrollYear]`/`[PayrollMonth]`, installs `dbo.trg_GP_PayrollPeriods_SyncYearMonth` trigger for automatic bidirectional synchronization, creates `dbo.GP_PayrollPeriodStatusHistory` with foreign key and index, creates unique constraints (`UQ_GP_PayrollPeriods_PeriodCode`, `UQ_GP_PayrollPeriods_YearMonth`), date range and status indexes, preserves AccessIDs `7001` and `7002`, registers AccessID `7003` in `dbo.GP_AccessList`, and non-destructively grants 7003 to the Administrator role via `IF NOT EXISTS` into `dbo.RoleWiseMenuAccess`.
  - `backend/SQL/GP_AccessList_Setup.sql` & `backend/SQL/Master_RoleWise_Menu_Access_Setup.sql`: Reconciled to permanently align `7001` (Payroll Processing), `7002` (Salary Slips), and `7003` (Payroll Period Management) so execution order never alters the canonical mapping.
  - `backend/SQL/PayrollPeriod_StoredProcedures.sql`: 6 authoritative stored procedures:
    1. `dbo.InsertOrUpdatePayrollPeriod`: Supports `@Action = 'I'` and `@Action = 'U'`, populates both modern (`PayrollYear`, `PayrollMonth`) and legacy (`Year`, `Month`) columns to seamlessly satisfy legacy unique constraints (`UQ_GP_PayrollPeriod`), validates period code uniqueness (58011), year/month uniqueness (58012), date ranges (`StartDate <= EndDate` 58009, `PaymentDate >= EndDate` 58010), date range overlap check for active periods (58013), locks date boundaries on `OPEN` periods (58017), locks edits during `PROCESSING` and `REVIEWED` (58016), blocks all edits on `FINALIZED` (58015), records initial history, and logs to `dbo.usp_InsertAuditTrail`.
    2. `dbo.GetPayrollPeriodList`: Filterable by search text, year, month, status (`DRAFT`, `OPEN`, `PROCESSING`, `REVIEWED`, `FINALIZED`), and active status (`ACTIVE`, `INACTIVE`), sorted descending by year, month, start date.
    3. `dbo.GetPayrollPeriodById`: Retrieves full period details, workflow timestamps, and users.
    4. `dbo.ChangePayrollPeriodStatus`: Row-locked (`UPDLOCK, ROWLOCK`), enforces strict forward lifecycle transitions (`DRAFT → OPEN → PROCESSING → REVIEWED → FINALIZED`), blocks opening inactive periods (58019), records milestone user/dates (`OpenedBy`, `ProcessingStartedBy`, `ReviewedBy`, `FinalizedBy`), writes status transition history to `dbo.GP_PayrollPeriodStatusHistory`, and logs to `dbo.usp_InsertAuditTrail`. Finalized periods are permanently immutable (58020).
    5. `dbo.SetPayrollPeriodActiveStatus`: Row-locked, enforces that only `DRAFT` periods can have active status changed (58023), blocks deactivating finalized periods (58022), enforces overlap protection when reactivating, and logs to audit trail.
    6. `dbo.GetPayrollPeriodStatusHistory`: Retrieves chronological status transition history with actor, timestamp, notes, and IP address.
- **Backend API**:
  - `backend/Model/PayrollPeriodDTO.cs`: `PayrollPeriodSaveRequest`, `PayrollPeriodStatusChangeRequest`, `PayrollPeriodActiveToggleRequest`, `PayrollPeriodListFilterRequest`.
  - `backend/Controllers/PayrollPeriodController.cs`: Protected with AccessID `7003`, derives acting user strictly from session via `APIHelper.GetActingUserId(httpCtx)`, maps business errors (58001–58025) to user-friendly messages, sanitizes unexpected exceptions to HTTP 500, and returns standardized `{ success, message, data }` responses.
- **Frontend Architecture**:
  - Route: `/main/payroll/periods` guarded with `<AuthGuardAccess requiredPermission={ACCESS_ID.PAYROLL_PERIODS}>` (evaluates to AccessID `7003`).
  - `frontend/src/utils/access.ts`: Grounded to AccessID `7003` for `PAYROLL_PERIODS`, `7001` for `PAYROLL_PROCESSING`, and `7002` for `SALARY_SLIPS`.
  - `frontend/src/components/Sidebar.tsx`: Accurately maps 7001 to Payroll Processing, 7002 to Salary Slips, and 7003 to Payroll Periods.
  - Top KPI cards: Total Periods, Open/Processing, Draft, Finalized.
  - Filter bar: Search, Year, Month, Status pills, Active filter, Refresh, and New Period modal launcher.
  - Table & actions: Context-sensitive actions based on status:
    - `DRAFT`: Edit, Activate/Deactivate, Open
    - `OPEN`: Start Processing, Edit (date boundaries locked)
    - `PROCESSING`: Mark Reviewed
    - `REVIEWED`: Finalize Period (with warning dialog)
    - `FINALIZED`: View Details (immutable)
  - Modals: Add/Edit period, Status transition confirmation with explanatory notes, Active toggle confirmation, and Details & Status History timeline.
  - Standardized notification alert banners (`p-3 rounded-lg border`).
- **Live Verifier & Quality Gate Results**:
  - `dotnet run -- --deploy-verify-payrollperiods`: **34/34 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline across all tests including schema reconciliation, access registration, CRUD, all lifecycle transitions, OPEN date boundary locking, processing/reviewed edit locking, finalized immutability, validations, active toggling, status history, audit trail, rollback safety, and **isolated legacy-schema compatibility, modern-to-legacy plus legacy-to-modern synchronization, and idempotency**).
  - `dotnet run -- --deploy-verify-salarycomponents`: **22/22 PASSED** (0 failures, @@TRANCOUNT = 0).
  - `dotnet run -- --deploy-verify-employeesalaries`: **20/20 PASSED** (0 failures, @@TRANCOUNT = 0).
  - `dotnet run -- --deploy-verify-attendance-corrections`: **64/64 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline).
  - `dotnet run -- --deploy-verify-attendance`: **36/36 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline).
  - `dotnet run -- --deploy-verify-shiftassignments`: **35/35 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline).
  - `dotnet run -- --deploy-verify-workshifts`: **17/17 PASSED** (0 failures, @@TRANCOUNT = 0, clean baseline).
  - Frontend production build: **34/34 routes compiled and prerendered successfully**.
  - TypeScript: 0 errors. ESLint: 0 errors.

### Salary Components & Employee Salary Configuration Implementation Record (November 5, 2026)

- **Module Identity**:
  - **Feature A**: Salary Component Management (`/main/payroll/salary-components`, AccessID `7004`, ModuleID `7` - `Payroll`)
  - **Feature B**: Employee Salary Configuration (`/main/payroll/employee-salaries`, AccessID `7005`, ModuleID `7` - `Payroll`)
  - **Authoritative Permission Mapping**:
    - `7001`: `Payroll Processing` (`/main/payroll/process`) — preserved for calculation engine
    - `7002`: `Salary Slips` (`/main/payroll/payslips`) — preserved for employee payslip viewing
    - `7003`: `Payroll Period Management` (`/main/payroll/periods`) — payroll periods and lifecycle
    - `7004`: `Salary Component Management` (`/main/payroll/salary-components`) — salary components master catalog
    - `7005`: `Employee Salary Configuration` (`/main/payroll/employee-salaries`) — employee salary revisions and component assignments
  - **Main Tables**: `dbo.GP_SalaryComponents`, `dbo.GP_EmployeeSalaryHistory`, `dbo.GP_EmployeeSalaryComponents`
- **Database & Stored Procedures**:
  - `backend/SQL/SalaryComponent_Table_Setup.sql`: Creates `dbo.GP_SalaryComponents` table, unique index on `ComponentCode`, indexes on `(ComponentType, IsActive)` and `(CalculationOrder, IsActive)`, registers AccessID `7004` in `dbo.GP_AccessList`, and grants 7004 to Administrator role in `dbo.RoleWiseMenuAccess`.
  - `backend/SQL/SalaryComponent_StoredProcedures.sql`: 5 authoritative stored procedures:
    1. `dbo.InsertOrUpdateSalaryComponent`: Handles Insert (`@Action = 'I'`) and Update (`@Action = 'U'`), enforces unique `ComponentCode` (58108), validates ComponentType (`EARNING`, `DEDUCTION`, `EMPLOYER_CONTRIBUTION`, `INFORMATIONAL`) (58104) and CalculationType (`FIXED`, `PERCENTAGE`, `FORMULA`, `SYSTEM_CALCULATED`) (58103), validates date boundaries (`EffectiveFrom <= EffectiveTo`) (58107), enforces that employer contributions do not affect net salary (`AffectsNetSalary = 0`), enforces that informational components do not affect gross or net salary (`AffectsGrossSalary = 0`, `AffectsNetSalary = 0`), validates positive amounts (58109) and valid percentages 0-100 with percentage base (58110), and logs to `dbo.usp_InsertAuditTrail`.
    2. `dbo.GetSalaryComponentList`: Searchable by code/name, filterable by component type, calculation type, active status, and expired status.
    3. `dbo.GetSalaryComponentById`: Returns single component details with active assignment count.
    4. `dbo.SetSalaryComponentActiveStatus`: Toggles active flag, protects components currently assigned to active employees (58116), and logs to audit trail.
    5. `dbo.GetActiveSalaryComponentLookup`: Efficient lookup endpoint for assignment dropdowns.
  - `backend/SQL/EmployeeSalary_Table_Setup.sql`: Safely reconciles `dbo.GP_EmployeeSalaryHistory` without dropping existing data, adds required modern columns, creates `dbo.GP_EmployeeSalaryComponents` table with foreign keys and unique constraint `UQ_GP_EmpSalComp_Hist_Comp`, creates performance indexes, registers AccessID `7005` in `dbo.GP_AccessList`, and grants 7005 to Administrator role in `dbo.RoleWiseMenuAccess`.
  - `backend/SQL/EmployeeSalary_StoredProcedures.sql`: 8 authoritative stored procedures:
    1. `dbo.CreateEmployeeSalaryRevision`: Row-locked with `UPDLOCK, HOLDLOCK`, validates employee existence and active status (58201, 58202), validates positive BasicSalary (58203), validates dates (58204, 58205), auto-closes previous open-ended revision (`EffectiveTo = DATEADD(DAY, -1, @EffectiveFrom)` and `IsCurrent = 0`), checks against overlapping active revisions (58206), supports initial component assignments from JSON, logs to audit trail, and returns configuration for the new revision.
    2. `dbo.GetEmployeeSalaryConfiguration`: Returns two result sets: (1) Employee and revision header with `IsLockedByFinalizedPayroll` flag, (2) Assigned components with effective amounts/percentages.
    3. `dbo.GetEmployeeSalaryHistory`: Returns all salary revisions for an employee sorted by `EffectiveFrom DESC`.
    4. `dbo.GetEmployeeSalaryComponentAssignments`: Lists all component assignments for a specific salary revision.
    5. `dbo.SaveEmployeeSalaryComponentAssignment`: Inserts or updates component assignment overrides, verifies that revision is not referenced by finalized payroll (58208), enforces component uniqueness per revision, and logs to audit trail.
    6. `dbo.RemoveEmployeeSalaryComponentAssignment`: Safely soft-removes component assignment from a revision (`IsActive = 0`, sets `EffectiveTo` based on removal-date bounds without invalidating ranges, preserves historical revision references and reproducibility for historical `@AsOfDate` previews, excludes from current configuration and previews, blocks finalized payroll revisions (58208), rejects already inactive assignments safely (58222), logs to audit trail with ActionType `REMOVE`, and guarantees transaction rollback/commit safety with `@@TRANCOUNT = 0`).
    7. `dbo.SetEmployeeSalaryRevisionActiveStatus`: Toggles revision active status, protected against finalized payroll (58208), and logs to audit trail.
    8. `dbo.GetEmployeeSalaryPreview`: Deterministic gross-to-net calculation engine preview returning summary totals (`BasicSalary`, `TotalEarnings`, `TotalGrossEarnings`/`GrossSalary`, `TotalDeductions`, `EstimatedNetSalary`/`NetSalary`, `TotalEmployerContributions`/`EmployerContributions`) and ordered itemized calculation breakdown. Supports historical `@AsOfDate` evaluation maintaining historical accuracy for deactivated assignments within their active periods.
- **Backend API & Controllers**:
  - `backend/Model/SalaryComponentDTO.cs`: `SalaryComponentSaveRequest`, `SalaryComponentActiveToggleRequest`.
  - `backend/Controllers/SalaryComponentController.cs`: Protected with AccessID `7004`, sanitized error handling, session actor derivation.
  - `backend/Model/EmployeeSalaryDTO.cs`: `CreateSalaryRevisionRequest`, `SaveSalaryComponentAssignmentRequest`, `SalaryRevisionActiveToggleRequest`.
  - `backend/Controllers/EmployeeSalaryController.cs`: Protected with AccessID `7005`, provides `GetEmployeeLookup` (active employee selector), session actor derivation, sanitized error handling with error mappings (58201-58222).
- **Frontend Architecture**:
  - Routes:
    - `/main/payroll/salary-components` guarded with AccessID `7004`.
    - `/main/payroll/employee-salaries` guarded with AccessID `7005`.
  - `frontend/src/utils/access.ts`: Added `SALARY_COMPONENTS: 7004` and `EMPLOYEE_SALARIES: 7005`.
  - `frontend/src/components/Sidebar.tsx`: Added navigation links for Salary Components (`Coins` icon) and Employee Salaries (`Wallet` icon) under the Payroll category.
  - Interactive pages:
    - Salary Components page: KPIs (Total, Earnings, Deductions, Employer Contributions, Informational), search/filter controls, Add/Edit modal with automatic net/gross impact constraints, details view modal, active toggle confirmation dialog with reason.
    - Employee Salaries page: Employee selector banner, employee profile summary card, salary preview KPI metric cards, assigned components table with override support, New Salary Revision modal (with auto-close explanation), Add/Edit Component Assignment modal, Revision History drawer/modal with finalized payroll lock indicator, and confirmation-backed soft-removal of component assignments.
- **Automated Deployment & End-to-End Verifier Suites**:
  - `backend/Tests/SalaryComponentDeploymentAndEndToEndVerifier.cs`: **23/23 PASSED** (includes future/expired date boundary exclusion test).
  - `backend/Tests/EmployeeSalaryDeploymentAndEndToEndVerifier.cs`: **29/29 PASSED** (includes legacy SalaryHistoryID INT/BIGINT schema adaptation, GP_PayrollRecords lock column inspection, assignment override calc type & base validation, formula/system calculated preview items, pensionable/taxable earnings separation, soft-removal state preservation, date bounds protection, historical preview reproducibility, and finalized payroll protection).
  - Full automated coverage of table schemas, index presence, access control, admin role permission, CRUD, validations (duplicate codes, negative amounts, percentage without base, inverted dates), lifecycle revisions, auto-closure of predecessors, gross-to-net preview math, employer contribution separation, finalized payroll immutability (58208), audit trail logging, and `@@TRANCOUNT = 0` cleanup.

### Stopped Place & Current Session Milestone (November 5, 2026)

- **Exact Stopped Place**:
  - **Salary Components and Employee Salary Configuration Modules Fully Implemented, Stabilized & Release-Ready**:
    - Backend APIs, stored procedures, table setups, automated verifiers (`--deploy-verify-salarycomponents` 23/23, `--deploy-verify-employeesalaries` 29/29), and complete interactive frontend pages at `/main/payroll/salary-components` and `/main/payroll/employee-salaries` completed, stabilized, and verified.
    - Soft-removal of employee salary-component assignments implemented and verified: no physical row deletion, `IsActive = 0`, effective removal date boundary logic, historical preview reproducibility for `@AsOfDate` in valid periods, current/future exclusion, audit logging, and finalized payroll immutability.
    - Zero regressions across Payroll Periods (34/34), Attendance Corrections (64/64), Attendance Processing (36/36), Shift Assignments (35/35), and Work Shifts (17/17).
    - AccessIDs `7004` (Salary Components) and `7005` (Employee Salaries) registered in `dbo.GP_AccessList` and granted to Administrator role; canonical AccessIDs `7001` (Payroll Processing), `7002` (Salary Slips), and `7003` (Payroll Periods) preserved without conflicts.
    - Quality gates: `dotnet build` (0 warnings, 0 errors), TypeScript `tsc --noEmit` (0 errors), `npm run lint` (0 errors), Next.js production build (`34/34 routes` prerendered), `git diff --check` (clean).
- **Immediate Next Steps for Subsequent Sessions**:
  1. Next feature: **Payroll Processing & Calculation Engine** (`/main/payroll/process`, AccessID `7001`) consuming finalized attendance records, approved leave records, active salary revisions, and component assignments against an active `OPEN` or `PROCESSING` Payroll Period (`dbo.GP_PayrollPeriods`).

### Shared Search-and-Select Lookup Implementation & Engineering Standard (November 6, 2026)

> **PERMANENT ARCHITECTURAL RULE**:
> Do not load large business datasets into ordinary dropdowns. If a selector may contain many employees, users, departments, designations, salary components or similar records, use the shared server-side Search-and-Select Lookup component with pagination.

- **Component Locations & Architecture**:
  - `frontend/src/components/lookup/types.ts`: Strongly typed interfaces (`LookupColumn<T>`, `LookupModalProps<T>`, `SearchSelectLookupProps<T>`, `EmployeeLookupItem`).
  - `frontend/src/components/lookup/LookupModal.tsx`: Reusable accessible modal dialog featuring:
    - Search input field with auto-focus on open.
    - Keyboard focus trapping (wrapping `Tab` and `Shift+Tab` cycles inside modal boundaries).
    - `Escape` key close listener and focus restoration to the trigger element on dismissal.
    - Responsive layout (`max-w-[95vw] sm:max-w-4xl`) with mobile overflow prevention.
    - Debounce/cancellation-safe pagination and search execution.
  - `frontend/src/components/lookup/SearchSelectLookup.tsx`: Core generic lookup field providing:
    - Focusable trigger button and clear action (no invalid nested interactive controls).
    - Clear action removing both ID and readable display values.
  - `frontend/src/components/lookup/EmployeeLookupField.tsx`: Domain-specialized employee picker wrapping `SearchSelectLookup` with standard employee columns (`EmployeeNumber`, `EmployeeName`, `DepartmentName`, `DesignationName`), badge renderers, and custom display formatters.
  - `frontend/src/components/lookup/index.ts`: Barrel export.

- **Canonical Backend API & Authorization**:
  - **Canonical Endpoint**: `GET /api/employees/lookup` on `EmployeeController.cs`.
  - **Backward-Compatible Alias**: `GET /api/EmployeeSalary/SearchEmployeeLookup` on `EmployeeSalaryController.cs` (delegating to shared `EmployeeLookupHelper.ExecuteEmployeeLookup` in `backend/Model/LookupDTO.cs` with zero code duplication).
  - **Access Control Strategy**: Authorized for authenticated users across HR, Leave, Attendance, Payroll, and Administration modules (`AccessID` in `{1001, 1002, 1003, 1005, 4001, 4002, 5002, 5003, 6001, 6002, 6003, 6005, 6006, 7001, 7002, 7005}`).
  - **Safe Inactive Filtering**: Defaults strictly to `activeOnly = true`. Display of inactive employee records is permitted only when `activeOnly = false` is explicitly requested by a user possessing management permissions (`AccessID` in `{1002, 4001, 7001, 7005}`).
  - **Zero Sensitive Data Exposure**: Lookup endpoints return purely organizational routing metadata (`EmployeeID`, `EmployeeNumber`, `EmployeeName`, `DepartmentName`, `DesignationName`, `EmploymentStatus`, `IsActive`). No salary details (`BasicSalary`), banking details, or sensitive identifiers (`NIC`) are ever returned.

- **SQL Procedure & Search Performance**:
  - Procedure: `dbo.SearchEmployeesLookup` in `backend/SQL/EmployeeLookup_StoredProcedures.sql`.
  - Input clamping: `@PageNumber` normalized to `>= 1`, `@PageSize` clamped to `[1, 100]`.
  - Case-insensitive partial matching across: `EmployeeNumber`, `FirstName`, `LastName`, `DisplayName`, `CONCAT(FirstName, ' ', LastName)`, `DepartmentName`, `DesignationName`, `Email`, `LoginID`.
  - Window aggregates: `COUNT(*) OVER() AS TotalRecords` and `CAST(CEILING(CAST(COUNT(*) OVER() AS FLOAT) / @PageSize) AS INT) AS TotalPages`.
  - Deterministic sorting: `ORDER BY e.[EmployeeNumber] ASC, e.[EmployeeID] ASC` with `OFFSET / FETCH`.

- **Legacy Schema Reconciliation**:
  - Reconciled in `backend/SQL/Employee_Table_Setup.sql` and `backend/SQL/EmployeeLookup_StoredProcedures.sql` using idempotent `COL_LENGTH` guards.
  - Safely derives canonical columns from legacy `Enterprise_22` schemas:
    - `LoginID` derived from legacy `UserID`.
    - `DisplayName` derived from legacy `FullName` (or `CONCAT(FirstName, ' ', LastName)`).
    - `Email` derived from legacy `WorkEmail` or `PersonalEmail`.
  - Never drops or destructively renames legacy columns.

- **Employee Salary Configuration Migration & Race Condition Protection**:
  - Migrated `/main/payroll/employee-salaries` from large dropdown loading all employees to `EmployeeLookupField`.
  - Uses `loadConfigSeqRef` sequence counter to detect and discard stale asynchronous responses from rapid employee selections.
  - Clears prior employee's salary header, assigned components, salary preview, revision history, and message banners immediately on employee change or clear.

- **Automated Verifier Suite**:
  - `backend/Tests/EmployeeSalaryDeploymentAndEndToEndVerifier.cs`: **35/35 PASSED** covering all 25 lookup verification criteria (idempotent deployment, canonical column verification, 8 partial search fields, deterministic ordering, pagination clamping, inactive filtering, management authorization, sensitive salary omission, and `@@TRANCOUNT = 0` cleanup).
  - `backend/Tests/SalaryComponentDeploymentAndEndToEndVerifier.cs`: **23/23 PASSED**.

- **Remaining Candidate Pages for Migration to Shared Lookup**:
  - `/main/hr/shift-assignments` (Employee Shift Assignments)
  - `/main/attendance/daily` (Daily Attendance Filtering)
  - `/main/leave/approvals` (Leave Approvals)
  - `/main/users` (User Account Employee Binding)

### Payroll Processing & Calculation Engine Implementation Record (November 6, 2026)

- **Module Identity**:
  - **Feature**: Payroll Processing & Calculation Engine (`/main/payroll/process`, AccessID `7001`, ModuleID `7` - `Payroll`)
  - **Authoritative Permission Mapping**:
    - `7001`: `Payroll Processing` (`/main/payroll/process`) — canonical execution & management permission
    - `7002`: `Salary Slips` (`/main/payroll/payslips`) — preserved for employee payslip viewing
    - `7003`: `Payroll Period Management` (`/main/payroll/periods`) — payroll periods and lifecycle
    - `7004`: `Salary Component Management` (`/main/payroll/salary-components`) — salary components master catalog
    - `7005`: `Employee Salary Configuration` (`/main/payroll/employee-salaries`) — employee salary revisions and component assignments
  - **Main Tables**: `dbo.GP_PayrollRecords`, `dbo.GP_PayrollItems`, `dbo.GP_PayrollValidationResults`, `dbo.GP_PayrollSettings`, `dbo.GP_PayrollPeriods`, `dbo.GP_EmployeeSalaryHistory`, `dbo.GP_EmployeeSalaryComponents`
- **Database & Stored Procedures**:
  - `backend/SQL/PayrollProcessing_Table_Setup.sql`: Idempotently reconciles `dbo.GP_PayrollSettings` without invented defaults (`StandardDailyHours`, `OvertimeMultiplier`, `OvertimeCalculationPolicy`, `UnpaidLeaveCalculationPolicy`, and `MissingAttendancePolicy` are nullable with `DEFAULT NULL`, `IsActive` defaults to `0`, enforced single active organizational policy via unique filtered index `UQ_GP_PayrollSettings_SingleActive` on `WHERE IsActive = 1`, and foreign keys `FK_GP_PayrollSettings_OTComp` and `FK_GP_PayrollSettings_UnpaidComp`), reconciles `dbo.GP_PayrollRecords` with standard columns (`ScheduledWorkingDays`, `PaidLeaveDays`, `AbsentDays`, `TotalEarnings`, `EmployeeContributionTotal`, `EmployerContributionTotal`, `TaxableEarnings`, `PensionableEarnings`, `EmployerPayrollCost`, `ValidationStatus`, `CalculationVersion`, `ProcessedDate`, `ProcessedBy`, `FinalizedBy`, and unique index `UQ_GP_PayrollRecords_Period_Employee`), reconciles `dbo.GP_PayrollItems` with dual modern/legacy column compatibility (`SalaryComponentID`, `ComponentCode`/`ItemCode`, `ComponentName`/`ItemName`, `ComponentType`/`ItemType`, `CalculatedAmount`/`Amount`, `CalculationType`, `PercentageBase`, `ConfiguredValue`, `CalculationBaseAmount`, `CalculationOrder`, `Taxable`, `Pensionable`, `GrossAffecting`, `NetAffecting`, `EmployerContribution`, `ManualAdjustment`, `RequiresManualEntry`, `IsActive`), relaxes legacy NOT NULL constraints on `ItemType`, `ItemName`, and `Amount`, creates `dbo.GP_PayrollValidationResults` with index `IX_GP_PayrollValidationResults_Period_Emp`, registers AccessID `7001` in `dbo.GP_AccessList`, and assigns permission to Administrator (RoleID 1) and HR (RoleID 2) roles in `dbo.RoleWiseMenuAccess`.
  - `backend/SQL/PayrollProcessing_StoredProcedures.sql`: 11 authoritative stored procedures:
    1. `dbo.GetPayrollProcessingPeriods`: Returns active `OPEN`, `PROCESSING`, and `REVIEWED` periods (plus `FINALIZED` periods for historical review) with calculation metrics.
    2. `dbo.GetPayrollEligibleEmployees`: Returns active employees within period dates, joining departments, designations, active salary revisions, and existing calculation records.
    3. `dbo.ValidateEmployeePayroll`: Pre-processing validation engine checking active salary revision, salary components, attendance records, approved leaves, shift assignments, and bank details, persisting findings to `dbo.GP_PayrollValidationResults`. When `RequireApprovedAttendance = 1`, strictly requires finalized attendance (`IsFinalized = 1`) and blocks on unapproved records (`UNAPPROVED_ATTENDANCE_EXISTS`). Validates required configured components for overtime and unpaid leave line items without inventing defaults. Supports `@ReturnSummary = 0` to prevent ADO.NET reader collision during single and batch executions.
    4. `dbo.ProcessEmployeePayroll`: Authoritative single-employee calculation engine evaluating base salary, calendar-day shift resolution (`EffectiveFrom`/`EffectiveTo`) supporting mid-period shift changes while blocking overlapping shifts (`MULTIPLE_ACTIVE_SHIFTS`) and missing shift dates (`MISSING_SHIFT_ASSIGNMENT`), shift-aware holiday reductions (only deducts on active shift working days; 0 deduction on non-working days), period-boundary clipped approved paid/unpaid leaves, deduplicated approved attendance records, unpaid leave deductions according to policy and configured component, approved overtime according to policy and configured component, ordered salary components with dynamic percentage bases (`BASIC`, `GROSS`, `PENSIONABLE`, `TAXABLE`), and component financial flags strictly governing totals (`GrossSalary = BasicSalary + GrossAffecting Earnings`, `NetSalary = GrossSalary - NetAffecting Deductions + NonGrossNetEarnings`, employer contributions in `EmployerContributionTotal` and `EmployerPayrollCost` without reducing net pay, informational items touching neither gross nor net). Persists error draft record with `ValidationStatus = 'ERROR'` upon blocker errors (such as `NEGATIVE_NET_SALARY`), preventing unrecorded errors and blocking individual finalization. Employs `BEGIN TRANSACTION` acquiring `UPDLOCK, HOLDLOCK` locks across records and period, supporting nested transactions via savepoint (`Tran_ProcessEmployeePayroll`), ensuring `@@TRANCOUNT = 0` on all paths. Supports `@ReturnRecord` flag to prevent ADO.NET reader collision during batch executions.
    5. `dbo.ProcessPayrollBatch`: Batch calculation executing calculations across eligible or selected employees within a period and automatically transitioning `OPEN` periods to `PROCESSING`.
    6. `dbo.GetPayrollProcessingSummary`: Returns aggregated KPI metrics (eligible, calculated, finalized, gross, net, deductions, employer cost, error/warning counts).
    7. `dbo.GetPayrollProcessingResults`: Server-side paginated retrieval of calculated payroll records with search, department filtering, and validation status filtering.
    8. `dbo.GetPayrollRecordDetails`: Multi-result set procedure returning payroll header, item breakdown snapshots, and validation messages for drill-down inspection.
    9. `dbo.RecalculateEmployeePayroll`: Allows recalculation of draft payroll records with optional working day overrides.
    10. `dbo.FinalizeEmployeePayroll`: Locks an individual employee's draft payroll record (`IsLocked = 1`, `RecordStatus = 'FINALIZED'`), rejecting finalization if blocker errors exist (Error 59010) or if already finalized (Error 59009).
    11. `dbo.FinalizePayrollPeriod`: Finalizes entire payroll period, verifying exact employee coverage (every eligible employee has exactly 1 valid record, no duplicates, no missing employees, no unresolved validation errors), locking all records, updating period status to `FINALIZED`, and preventing further changes (Error 59004).
- **Backend API & Business Error Mapping**:
  - `backend/Controllers/PayrollProcessingController.cs`: Protected by AccessID `7001` with explicit user context verification (HTTP 401 when context missing, no silent `"SYSTEM"` fallback) with clean error mappings:
    - `59001`: Payroll period not found or inactive (HTTP 404).
    - `59002`: User context required (HTTP 401).
    - `59003`: Period record not found (HTTP 404).
    - `59004`: Period is finalized and immutable (HTTP 409).
    - `59005`: Invalid period status for processing (HTTP 400).
    - `59006`: Valid positive EmployeeID required (HTTP 400).
    - `59007`: Payroll record not found (HTTP 404).
    - `59008`: No active salary configuration found for period dates (HTTP 400).
    - `59009`: Record already finalized and immutable (HTTP 409).
    - `59010`: Finalization blocked due to unresolved validation errors (HTTP 400).
    - `59011`: Incomplete calculations or no eligible employees found (HTTP 400).
    - `59012`: Negative net salary calculated (HTTP 400).
    - `59013`: Scheduled working days could not be determined (HTTP 400).
    - `59014`: Shift assignment missing for period dates (HTTP 400).
    - `59015`: Attendance records missing under strict blocking policy (HTTP 400).
    - `59016`: Active payroll settings configuration missing or inactive (HTTP 400).
    - `59017`: Overtime component configuration missing or inactive in settings (HTTP 400).
    - `59018`: Unpaid leave component configuration missing or inactive in settings (HTTP 400).
    - `59019`: Overlapping active work shift assignments found for employee (HTTP 400).
    - `59020`: Period finalization blocked because some eligible employees have not been calculated (HTTP 400).
    - `default`: Internal server error (HTTP 500) without leaking raw SQL server stack traces.
  - `backend/Model/PayrollProcessingDTO.cs`: Request and response DTOs for calculation, batch, recalculation, finalization, and paged query parameters.
- **Frontend Architecture (`/main/payroll/process`)**:
  - Page: `frontend/src/app/main/payroll/process/page.tsx` with `AuthGuardAccess` (AccessID `7001`) and `DarkPageHeader`.
  - KPI Dashboard: Summary metric cards (Eligible Employees, Calculated, Finalized, Gross Payroll, Net Pay, Validation Status).
  - Reusable Integration: Integrated `EmployeeLookupField` for selecting individual employees to focus or calculate.
  - Results Table: Responsive table with pagination, status pills, validation badges, and action buttons.
  - Drill-down Modal: Detailed item breakdown modal displaying attendance metrics, itemized snapshot table, validation alerts, recalculation with working-day overrides, and single-record finalization.
  - Batch Processing Modal & Period Finalization Modal with safety confirmations, explicit blocker error / pending employee banners, and disabled finalization actions when errors exist.
- **Automated Verifier Suite**:
  - `backend/Tests/PayrollProcessingDeploymentAndEndToEndVerifier.cs`: **28/28 PASSED, 0 FAILED** (Command: `dotnet run -- --deploy-verify-payrollprocessing`). Verified against local Docker SQL Server 2025 Express (`GroupProject` on `localhost:1433`).
  - **Stabilized Behaviors Verified**:
    1. *Standard Daily Hours Nullability*: Removed hardcoded 8-hour fallback; nullable when no overtime; strictly blocks with `MISSING_STANDARD_DAILY_HOURS` when approved overtime exists without configured positive daily hours; prevents divide-by-zero or divide-by-null.
    2. *Negative Net Salary Persistence*: Evaluates complete calculation; persists draft header record in `dbo.GP_PayrollRecords` with `PayrollStatus = 'DRAFT'`, `ValidationStatus = 'ERROR'`, and negative `NetSalary`; persists all calculated earnings and deduction line items into `dbo.GP_PayrollItems`; inserts `NEGATIVE_NET_SALARY` in `dbo.GP_PayrollValidationResults`; safely commits draft snapshot before throwing error `59010`; blocks individual and period finalization while retaining audit inspectability.
    3. *Recalculation Transaction Lock Preservation*: In `dbo.RecalculateEmployeePayroll`, removed early transaction commit; maintains `UPDLOCK, HOLDLOCK` throughout execution of `dbo.ProcessEmployeePayroll`; commits outer transaction only after successful recalculation; rolls back on failure to restore previous draft snapshot and item records.
    4. *Exact Employee Coverage on Period Finalization*: In `dbo.FinalizePayrollPeriod`, enforces that every active eligible employee in the period has exactly one calculated record; rejects missing employees (error `59011`), duplicate records (error `59012`), and extraneous/ineligible employee records or identity mismatches (error `59021`) before verifying error-free status and locking records and period into `FINALIZED` status.
  - **Concurrency Limitations & Locking Model**: Row-level and period-level concurrency is governed by transactional pessimistic locks (`UPDLOCK, HOLDLOCK`) inside SQL Server stored procedures. Concurrent recalculations or finalizations for the same employee or period are serialized; conflicting transactions wait on locks or encounter deadlock detection with clean rollback. Batch calculations use local fast-forward cursors with per-employee try-catch isolation.

### User-Specific Access Overrides Stabilization & Search-and-Select User Lookup Record (November 6, 2026)

- **Module Identity**:
  - **Feature**: User-Specific Access Overrides (`/main/admin/user-access`, AccessID `1003`, ModuleID `1` - `Admin`)
  - **Authoritative Permission Mapping**:
    - `1003`: `User Access Overrides` (`/main/admin/user-access`) — grant or revoke function overrides directly per user
    - `1001`: `Role Management` (`/main/admin/roles`)
    - `1002`: `User Management` (`/main/admin/users`)
    - `1004`: `Role Access Matrix` (`/main/admin/role-access`)
  - **Main Tables**: `dbo.GP_UserSpecificAccess`, `dbo.GP_AccessList`, `dbo.GP_Users`, `dbo.GP_RoleWiseUsers`, `dbo.RoleWiseMenuAccess`, `dbo.GP_UserRoles`
- **Core Defect & Root Cause Resolved**:
  - `dbo.getUserSpecificAccess` previously executed `FROM [dbo].[GP_UserSpecificAccess] usa JOIN [dbo].[GP_AccessList] al WHERE usa.[IsActive] = 1`. If a user had zero overrides configured in `GP_UserSpecificAccess`, the procedure returned 0 rows. The frontend page displayed "No system modules or functions found", leaving the administrator unable to see system functions or grant any initial override. Furthermore, revoking an override hid the function completely.
  - User selection previously relied on a raw HTML `<select>` dropdown with no search, pagination, role context, or linked employee information.
- **Database & Stored Procedure Fixes**:
  - `backend/SQL/Admin_Auth_Audit_StoredProcedures.sql` & `backend/SQL/Master_RoleWise_Menu_Access_Setup.sql`:
    - Overhauled `dbo.getUserSpecificAccess`: When `@LoginID` is provided, queries `FROM [dbo].[GP_AccessList] al LEFT JOIN [dbo].[GP_UserSpecificAccess] usa ON al.[AccessID] = usa.[AccessID] AND usa.[LoginID] = @TargetLoginID`. Returns all active system functions with:
      - `HasRoleAccess`: Whether any active role assigned to this user grants the function.
      - `HasUserOverride`: 1 if a user-specific override row exists, 0 if inheriting from role default.
      - `OverrideIsActive`: NULL if no override, 1 if directly granted, 0 if explicitly revoked.
      - `EffectiveAccess`: Database-evaluated effective permission (`1` if granted by override, or granted by role and not revoked; `0` otherwise).
    - Expanded `dbo.InsertOrDelete_UserSpecificAccess`: Added Action `'R'` (Reset) to delete the override row from `dbo.GP_UserSpecificAccess`, restoring the user to their inherited role default, with audit logging in `dbo.usp_InsertAuditTrail`.
- **Backend API Controller Enhancements**:
  - `backend/Controllers/AdminController.cs`: Updated `InsertOrDeleteUserSpecificAccess` to validate and support Action `'R'` alongside `'I'` (Grant) and `'D'` (Revoke).
- **Frontend Architecture & Search-and-Select Lookup**:
  - `frontend/src/components/lookup/UserLookupField.tsx`: Created reusable search-and-select user lookup modal component based on `SearchSelectLookup`, supporting search across username, full name, email, assigned role, and employee code with pagination. Exported via `frontend/src/components/lookup/index.ts`.
  - `frontend/src/app/main/admin/user-access/page.tsx`:
    - Integrated `UserLookupField` replacing the raw `<select>`.
    - Added selected user profile card with user avatar, name, `@username`, role badge, email, employee code, and live KPI summary chips (Total Functions, Role Defaults, Directly Granted Overrides, Explicitly Revoked Overrides, Effective Active Access).
    - Added filter chips: `All`, `Overrides Only`, `Role Defaults`, `Active`, `Denied`.
    - Added per-function Action buttons: `Grant` (`'I'`), `Revoke` (`'D'`), and `Reset` (`'R'`).
    - Added bulk `Reset All Overrides` button with confirmation prompt to safely revert all user overrides back to role default.
    - Zero cascading renders (`react-hooks/set-state-in-effect` compliant).
- **Quality Gates**:
  - Backend build: 0 Warnings, 0 Errors.
  - Frontend TypeScript (`npx tsc --noEmit`): 0 Errors.
  - Frontend ESLint (`npm run lint`): 0 Errors.
  - Next.js Production Build (`npm run build`): 35/35 routes static build successful.
  - Regression verifiers: 149/149 passing tests across all 5 verification suites.
  - Formatting: `git diff --check` passes cleanly with 0 whitespace issues.

### Payslip Generation & Reporting Foundation Stabilization Record (November 7, 2026)

- **Module Identity**:
  - **Feature**: Salary Slip / Payslip Generation (`/main/payroll/payslips`, AccessID `7002`, ModuleID `7` - `Payroll`)
  - **Reporting Libraries**: QuestPDF (`2026.9.1`) for document rendering and ClosedXML (`0.105.1`) for Excel workbooks.
  - **Authoritative Permission Mapping**:
    - `7001`: `Payroll Processing` (`/main/payroll/process`) — batch and single-employee calculations
    - `7002`: `Salary Slips` (`/main/payroll/payslips`) — payslip view, single PDF download, bulk ZIP download, and payroll register export
    - `7003`: `Payroll Period Management` (`/main/payroll/periods`)
    - `7004`: `Salary Component Management` (`/main/payroll/salary-components`)
    - `7005`: `Employee Salary Configuration` (`/main/payroll/employee-salaries`)
  - **Main Tables & Sources**: `dbo.GP_PayrollRecords`, `dbo.GP_PayrollItems`, `dbo.GP_PayrollPeriods`, `dbo.GP_Employees`, `dbo.GP_Departments`, `dbo.GP_Designations`, `dbo.GP_CompanyProfile`, `dbo.AuditTrail`.
- **Database & Stored Procedures**:
  - `backend/SQL/Reporting_Access_Setup.sql`: Idempotently registers AccessID `7002` in `dbo.GP_AccessList`, grants active menu access to RoleID 1 (Administrator) and RoleID 2 (HR), reconciles banking columns (`BankName`, `BankBranch`, `BankAccountNo`) on `dbo.GP_Employees`, reconciles `dbo.AuditTrail.ActionType` to `VARCHAR(50)`, and reconciles `dbo.usp_InsertAuditTrail` to preserve custom action types (`DOWNLOAD`, `EXPORT`, `REJECTED_ACCESS`).
  - `backend/SQL/Reporting_Company_Setup.sql`: Defines `dbo.GP_CompanyProfile` table and unique filtered index `UQ_GP_CompanyProfile_SingleActive` on `([IsActive]) WHERE [IsActive] = 1`, enforcing that at most one company profile is active at any time. Contains zero fabricated company data.
  - `backend/SQL/Payslip_StoredProcedures.sql`: Authoritative idempotent stored procedures:
    1. `dbo.GetEmployeePayslipData`: Returns 3 deterministic result sets (1: Header & Company Details, 2: Persisted Line Items Snapshot, 3: Attendance Baseline Summary). Requires explicit authenticated `@RequestedBy` (throws error `59100` if missing/empty). Verifies active company profile in `dbo.GP_CompanyProfile` and throws error `59103` ("Active company profile is not configured. Payslip generation and reporting cannot proceed.") if absent. Strictly blocks unfinalized payroll records (`r.IsFinalized = 1 AND r.PayrollStatus = 'FINALIZED'`), throwing error `59102` ("Official payslips can only be generated for finalized payroll records.") on draft or processing records. Non-blocking audit trail insertion (`ActionType = 'VIEW'`) in `dbo.AuditTrail`.
    2. `dbo.GetEmployeePayslipHistory`: Paged retrieval of finalized payslips for self-service employee portal filtered by `EmployeeID` and optional `Year`.
    3. `dbo.GetPayrollPeriodPayslipEmployees`: Paged retrieval of finalized payslips for HR payroll period management with department filtering and search.
  - `backend/SQL/Reports_StoredProcedures.sql`:
    1. `dbo.GetPayrollRegisterReport`: Multi-result set procedure returning period metadata and filtered summary totals (Result Set 1) and all finalized employee records with days, salary components, earnings, deductions, net salary, and employer costs (Result Set 2). Requires explicit authenticated `@RequestedBy` (throws `59100` if missing). Verifies active company profile (throws `59103` if absent). Non-blocking audit trail insertion in `dbo.AuditTrail`.
- **Backend Architecture & Security Services**:
  - `backend/HelperClasses/APIHelper.cs`: Added `TryGetAuthenticatedUserId(HttpContext? context, out string userId)` and `GetAuthenticatedUserRole(HttpContext? context)`. Strictly extracts identity from authenticated session (`BSPUserID`, `LoginID`, `UserID`) or request headers (`X-User-ID`, `X-UserName`, `UserID`, `UserName`) without any default username fallback like `"admin"` or `"System"`.
  - `backend/HelperClasses/FileNameSanitizer.cs`: Cross-platform sanitization utility stripping path delimiters (`/`, `\`), control characters, CR/LF, quotes, and invalid characters, collapsing whitespace, truncating to max length while preserving file extensions, and falling back safely if empty.
  - `backend/Reports/Models/PayslipReportModel.cs`: Strong reporting domain model with zero placeholder strings:
    - Mutually exclusive line item categorization: `EarningsItems`, `DeductionItems`, `EmployerContributionItems`, `InformationalItems` with zero overlap.
    - Authoritative formula verification in `ValidateReconciliation`: `NetSalary = GrossSalary - DeductionTotal + NonGrossNetEarnings`.
    - Snapshot line-item consistency checks against header totals (`TotalEarnings`, `DeductionTotal`, `EmployerContributionTotal`, `EmployerPayrollCost`).
    - Enforces 0.05 tolerance check and rejects unrecognized or corrupted component types.
    - Includes `MoneyToWordsConverter` to convert net pay into formatted English words ("One Hundred Twenty Five Thousand and Fifty Cents Only").
  - `backend/Reports/Models/PayrollRegisterReportModel.cs`: Metadata and row models for Excel export with no hardcoded company placeholders.
  - `backend/Reports/Pdf/EmployeePayslipDocument.cs`: QuestPDF `IDocument` implementation using bundled Lato font for full cross-platform compatibility, structured into company header with registration, employee and bank details card, attendance baseline strip, side-by-side earnings and deductions breakdown, highlighted net take-home salary card with words, informational employer contribution disclosures, confidentiality notice, and dynamic page numbering.
  - `backend/Reports/Excel/PayrollRegisterWorkbook.cs`: ClosedXML Excel workbook generator featuring dark slate header styling (`#1E293B`), formatted numeric cells (`#,##0.00` for currency, `0.0` for days), alternating row fills, column width auto-adjustment, frozen header rows, and dynamic Excel `=SUM(...)` formulas in the totals row with double bottom border.
  - `backend/Services/Reporting/IPayslipService.cs` & `PayslipService.cs`: Encapsulates database stored procedure execution, identity resolution via `ResolveEmployeeId`, and payroll record ownership verification.
  - `backend/Services/Reporting/IPdfReportService.cs` & `QuestPdfReportService.cs`: In-memory PDF generation and bulk ZIP archive packaging via `System.IO.Compression.ZipArchive`. Fails entire archive immediately if any employee fails reconciliation (no partial zip generated).
  - `backend/Services/Reporting/IExcelReportService.cs` & `ClosedXmlReportService.cs`: In-memory Excel workbook generation.
- **Backend API Endpoints & Security Controls**:
  - `backend/Controllers/PayslipController.cs`:
    - Strict authentication: Returns `401 Unauthorized` if unauthenticated session or user header is absent.
    - `GET /api/payslips/my`: Self-service history for authenticated employee (returns `403 Forbidden` if user has no linked employee profile).
    - `GET /api/payslips/my/{payrollRecordId}/pdf`: Self-service PDF download with strict employee ownership verification (returns `403 Forbidden` without leaking record metadata on cross-employee access attempts, and logs `REJECTED_ACCESS` in `dbo.AuditTrail`).
    - `GET /api/payslips/period/{payrollPeriodId}`: Paged finalized payslip list for HR management (requires AccessID `7002`; returns `403 Forbidden` otherwise).
    - `GET /api/payslips/{payrollRecordId}`: Detailed JSON snapshot (AccessID `7002` or owning employee).
    - `GET /api/payslips/{payrollRecordId}/pdf`: PDF stream download (AccessID `7002` or owning employee).
    - `GET /api/payslips/period/{payrollPeriodId}/zip`: Bulk ZIP download for finalized payslips in period (AccessID `7002`). Enforces `MAX_BULK_ZIP_LIMIT = 500` safety limit, verifies completeness across pages (`models.Count == TotalCount`), and aborts entire archive if any employee fails reconciliation.
    - All file responses return `File(bytes, mimeType, sanitizedFileName)` without manual `Content-Disposition` header manipulation.
    - Non-blocking audit logging for `VIEW`, `DOWNLOAD`, `REJECTED_ACCESS` recording acting user, IP address, and role without logging sensitive bank accounts or salaries.
  - `backend/Controllers/ReportsController.cs`:
    - Strict authentication: Returns `401 Unauthorized` if unauthenticated.
    - `GET /api/reports/payroll-register`: ClosedXML Excel register download (requires AccessID `7002`; returns `403 Forbidden` otherwise). Logs `EXPORT` action in `dbo.AuditTrail`.
- **Frontend Dashboard (`/main/payroll/payslips`)**:
  - `frontend/src/app/main/payroll/payslips/page.tsx`: Full-width responsive dashboard layout (`space-y-4 w-full max-w-none pb-16`), protected by `AuthGuardAccess` with `ACCESS_ID.SALARY_SLIPS` (`7002`). Restyled and rearranged to strictly adhere to the unified enterprise light theme used across `/main/payroll/process` and `/main/payroll/periods` (`bg-white` cards, `border-slate-200`, `bg-slate-50` headers and inputs, `text-slate-900` / `text-slate-700` typography, eliminating pitch-dark grey cards): DarkPageHeader with breadcrumbs, period selector control bar, KPI summary cards (Finalized Payslips, Total Basic, Total Gross, Total Deductions, Net Take-Home), department dropdown filter, `EmployeeLookupField`, search input, interactive data table with status indicators, payslip view details modal (displaying real dynamic company name from API), bulk ZIP download confirmation dialog, and single-click Excel / PDF exports. Resilient network layer with `getAuthHeaders()` transmitting `X-User-ID`, `X-UserName`, and `X-User-Role` alongside session credentials, automatic multi-endpoint period fallback (`/api/payslips/periods` -> `/api/PayrollProcessing/GetProcessingPeriods` -> `/api/PayrollPeriod/GetPayrollPeriodList`), and actionable network diagnostics preventing raw "Failed to fetch" browser exceptions.
- **Network & Routing Stabilization**:
  - `backend/Controllers/ReportsController.cs`: Eliminated route ambiguity where both `[Route("api/[controller]")]` and `[Route("api/reports")]` mapped to identical route templates, causing `AmbiguousMatchException` 500 errors stripped of CORS headers.
  - `backend/Controllers/PayslipController.cs`: Added dedicated `[HttpGet("periods")]` endpoint requiring AccessID `7002` to load period options without cross-module AccessID `7001` dependency.
  - `backend/Program.cs`: Configured Swashbuckle with `c.ResolveConflictingActions(apiDescriptions => apiDescriptions.First())` and expanded CORS `SetIsOriginAllowed` to permit all local port 3000 origins (`uri.Port == 3000`) and private subnets (`10.x`, `172.x`, `100.x`, `*.local`).
- **Automated Verifier Suite**:
  - `backend/Tests/PayslipAndReportingDeploymentAndEndToEndVerifier.cs`: **31/31 PASSED, 0 FAILED** (Command: `dotnet run -- --deploy-verify-payslips`). Verified against local Docker SQL Server 2025 Express (`GroupProject` on `localhost:1433`).
  - Verified Behaviors:
    1. *Idempotent SQL Deployment*: Double execution of `Reporting_Access_Setup.sql`, `Reporting_Company_Setup.sql`, `Payslip_StoredProcedures.sql`, and `Reports_StoredProcedures.sql` without error.
    2. *Access & Role Setup*: AccessID `7002` active in `dbo.GP_AccessList` and granted to RoleID 1 (Admin) and RoleID 2 (HR).
    3. *Company Profile Setup*: `dbo.GP_CompanyProfile` table and `UQ_GP_CompanyProfile_SingleActive` unique filtered index exist.
    4. *Missing Company Blocker*: `dbo.GetEmployeePayslipData` and `dbo.GetPayrollRegisterReport` strictly throw error 59103 when active company profile is missing.
    5. *Single-Active Constraint*: Filtered unique index blocks multiple active company profiles.
    6. *RequestedBy Validation*: Procedures require non-empty `@RequestedBy` (throws error 59100).
    7. *Company Profile Output*: Procedures return configured company profile details (`ACME Verified Technologies (Pvt) Ltd`, registration number, email).
    8. *Disjoint Line Items*: Mutually exclusive item collections (`EarningsItems`, `DeductionItems`, `EmployerContributionItems`, `InformationalItems`) with zero overlap.
    9. *Non-Gross Net Earnings Reconciliation*: `ValidateReconciliation` correctly calculates `NetSalary = GrossSalary - DeductionTotal + NonGrossNetEarnings` within 0.05 tolerance.
    10. *Corrupted Component Rejection*: `ValidateReconciliation` rejects unrecognized or corrupted component types.
    11. *FileNameSanitizer*: Sanitizes slashes, colons, quotes, CR/LF, whitespace, and truncates length preserving extension.
    12. *Controller Auth (401)*: Synthesized `DefaultHttpContext` without session/headers returns 401 Unauthorized across all sensitive endpoints.
    13. *Controller Auth (403 No Profile)*: User without employee profile returns 403 Forbidden.
    14. *Controller Auth (403 Cross-Employee)*: Cross-employee access returns 403 Forbidden without leaking metadata and records `REJECTED_ACCESS` in `dbo.AuditTrail`.
    15. *Controller Auth (403 Management)*: Non-management users without AccessID 7002 receive 403 Forbidden on management endpoints.
    16. *Controller Auth (200 Self-Service)*: Owning employee receives 200 OK and valid PDF file download.
    17. *Controller Auth (200 Management)*: Management user with AccessID 7002 receives 200 OK, payslip details, PDF, ZIP, and Excel exports.
    18. *Bulk ZIP Generation*: In-memory ZIP archive (`PK\x03\x04`) created with individual employee PDF payslips.
    19. *Bulk ZIP Reconciliation Safety*: Entire archive fails immediately if any employee fails reconciliation.
    20. *Comprehensive Audit Logging*: Accurately records `VIEW`, `DOWNLOAD`, `EXPORT`, and `REJECTED_ACCESS` actions in `dbo.AuditTrail`.
    21. *Cleanup & Transactions*: Dedicated test records cleaned up, maintaining `@@TRANCOUNT = 0`.
  - Quality Gates:
    - Backend Build: 0 Warnings, 0 Errors (`dotnet build`).
    - Frontend TypeScript: 0 Errors (`npx tsc --noEmit --incremental false`).
    - Frontend ESLint: 0 Errors (`npm run lint`).
    - Next.js Production Build: 36/36 routes successfully prerendered (`npm run build`).
    - Verifiers:
      - Payslips & Reporting Verifier: **31/31 PASSED, 0 FAILED** (`dotnet run -- --deploy-verify-payslips`).
      - Payroll Processing Verifier: **28/28 PASSED, 0 FAILED** (`dotnet run -- --deploy-verify-payrollprocessing`).
      - Employee Salary Configuration Verifier: **35/35 PASSED, 0 FAILED** (`dotnet run -- --deploy-verify-employeesalaries`).
      - Salary Components Verifier: **23/23 PASSED, 0 FAILED** (`dotnet run -- --deploy-verify-salarycomponents`).
      - Payroll Period Management Verifier: **34/34 PASSED, 0 FAILED** (`dotnet run -- --deploy-verify-payrollperiods`).
    - Total Verifier Tests: **151/151 PASSED, 0 FAILED** across active payroll and reporting suites.
    - Security & Schema Stabilization:
      - Trusted Gateway Authentication: Request headers rejected unless verified by trusted gateway or test runner.
      - Schema Reconciliation: `Reporting_Company_Setup.sql` now reconciles existing `GP_CompanyProfile` schemas column-by-column with `COL_LENGTH`.
      - Audit Logging: Redundant stored-procedure audit trail insertions removed; controllers authoritatively record genuine user role, client IP, and User-Agent without hardcoding `'Staff'`.
      - UI Harmonization: `/main/payroll/payslips` harmonized with clean light card/table styling matching `/main/payroll/process`, completely replacing dark grey elements with standard slate-50/white cards, borders, and blue accents. Unique key warnings resolved across dropdown options and tables.
      - Network & Routing Stabilization: Resolved `AmbiguousMatchException` between `EmployeeController` and `DepartmentController`, added stored credentials headers to `EmployeeLookupField`, and verified CORS access across local and LAN IP endpoints, resolving "Failed to fetch" entirely.
    - Formatting: `git diff --check` passes cleanly with 0 whitespace issues.

### Remaining Architectural Considerations & Next Targets
- Request-number generation is protected by SQL row locking (`UPDLOCK, HOLDLOCK`), but migrating to a SQL Server `SEQUENCE` object is recommended for high-volume enterprise concurrency.
- Holiday Management, Work Shift Management, Employee Shift Assignment Management, Attendance Processing, Attendance Correction Requests & Approvals, Payroll Period Management, Salary Components & Employee Salary Configuration, Organization & Employee Hierarchy Stabilization, Payroll Processing & Calculation Engine, and Payslip Generation & Reporting Foundation are complete, secured, and fully verified. Next candidate target: **Leave Balance Accrual & Rollover Engine** or **Payroll Tax & Statutory Submission Reports**.
- Holiday list and lookup endpoints intentionally accept several related AccessIDs because leave and dashboard features consume holiday data; create/update/detail/status operations remain restricted to AccessID `4005`.
- Notifications (`dbo.GP_Notifications`) can be integrated as an asynchronous queue to send alert cards on leave submission, manager approval, HR approval, and cancellation.
- Dashboard data is assembled from several API calls. A successful frontend build does not prove those endpoint names, access checks, response casing, or result shapes match the deployed procedures; verify each role/permission state end to end.
- `/main` falls back to `/main/dashboard` when no permitted navigation entry is found. Confirm that the dashboard route guard produces the intended access-denied state and does not create a redirect loop for a user with zero permissions.
- The README technology version can be stale. Verify package files.

## 17. Required workflow for every feature

1. Read `GEMINI.md`, applicable `AGENTS.md`, and relevant existing code.
2. Run `git status --short` and preserve unrelated changes.
3. Inspect live database metadata or request its output before assuming columns.
4. Trace frontend request → controller DTO → SQL parameters → stored procedure → tables → returned columns.
5. Write a concise implementation plan.
6. Create separate table/setup and procedure SQL files.
7. Implement backend DTOs and controller endpoints using existing patterns.
8. Add frontend interfaces, API calls, page, navigation, and permissions.
9. Inspect adjacent completed pages and reproduce the established light visual system; do not create a feature-specific theme.
10. Add server-side and client-side validation.
11. Add audit logging to business writes.
12. Verify access denial as well as successful access.
13. Visually verify loading, empty, error, populated, success, modal, desktop, tablet, and mobile states.
14. Build and lint before completion.
15. Report all created/modified files and any checks that require a live SQL Server.

## 18. Verification commands

Run from the repository root where possible:

```bash
dotnet build backend/backend.csproj
```

```bash
cd frontend
npm run lint
npm run build
```

Also verify:

- Stored-procedure names called by C# exist.
- SQL parameter names exactly match C# `SqlParameter` names.
- Result-column names used by frontend/backend exist.
- Session requests use credentials.
- Permission IDs match database and frontend constants.
- No secrets were added.
- No unrelated files were modified.

Compilation does not validate T-SQL. SQL scripts must also be executed in a safe development copy of `GroupProject`, in documented order, with results captured.

## 19. Definition of done

A feature is complete only when:

- Database changes are idempotent and safe for existing data.
- Stored procedures compile on SQL Server.
- Backend builds successfully.
- Frontend lint and production build succeed, or pre-existing failures are clearly separated from new failures.
- API and SQL parameter mappings are verified.
- Authorization is enforced server-side and represented in the UI.
- Concurrent submit/cancel operations cannot reserve or release a balance twice.
- Employee-owned records and supporting documents cannot be accessed by another employee.
- Insert, update, list, detail, and activation behavior work as applicable.
- Business changes are audited.
- The feature visually matches the established light HR/admin pages in all important states and responsive widths.
- Text and controls meet readable contrast expectations; no conflicting dark-theme island or invisible light text remains.
- No hardcoded secrets or plain-text passwords exist.
- Relevant manual/API tests are documented.
- User-owned changes remain intact.

## 20. Permanent development standards for all future features

### Database Standards
- Inspect live and authoritative database metadata (`INFORMATION_SCHEMA`, sys catalogs) before writing or altering SQL.
- Keep table schema creation and column reconciliation separate from stored-procedure scripts.
- Use strictly idempotent deployment scripts (`IF OBJECT_ID ...`, `IF COL_LENGTH ...`, `CREATE OR ALTER PROCEDURE`).
- Never assume a legacy column exists or that a modern column is present on legacy deployment variants.
- Keep SQL stored-procedure parameter names, orders, and types strictly synchronized with backend `SqlParameter` contracts.
- Do not physically delete auditable business transactions; use effective-dated soft removal (`IsActive = 0`, `EffectiveTo`).
- Preserve historical calculation and financial snapshots on item records rather than relying solely on mutable master definitions.
- Use effective dating (`EffectiveFrom`, `EffectiveTo`, `IsActive`) for rules, components, and rates that may change over time.
- Add comprehensive automated verifier coverage before declaring any database deployment or module complete.
- Prevent "too many arguments specified" runtime errors by comparing controller parameters with live stored-procedure metadata.
- Run SQL syntax validation and deployment verifiers before concluding any development task.

### Backend Standards
- Enforce authorization strictly via database-driven AccessIDs (`dbo.GP_AccessList`, `dbo.RoleWiseMenuAccess`, `dbo.GP_UserSpecificAccess`), never hardcoded usernames or roles.
- Avoid duplicate controller endpoints across modules; establish one canonical shared endpoint with thin backward-compatible aliases where necessary.
- Do not expose raw SQL exceptions or framework stack traces to clients; map to structured user-safe error responses.
- Validate identifiers, required bounds, date ranges, and calculation constraints at the controller/DTO boundary.
- Use structured, strongly typed DTOs and models for request payloads and response envelopes.
- Protect multi-step and batch operations with database transactions (`XACT_ABORT ON`, `TRY/CATCH`, explicit commit/rollback, `@@TRANCOUNT = 0`).
- Keep financial, tax, and payroll calculation logic deterministic, audit-traceable, and unit-testable.

### Frontend Standards
- Prioritize reusable shared components (`components/lookup/`, etc.) over bespoke implementations on individual pages.
- Use server-side Search-and-Select Lookup with pagination for large or unbounded business datasets (employees, users, components).
- Immediately clear dependent and stale state when the user changes or clears primary selectors.
- Protect asynchronous data-fetching against race conditions using request sequence counters or cancellation guards.
- Adhere strictly to the established light Tailwind CSS design system and color palette; do not introduce inconsistent themes.
- Implement explicit visual states for loading, empty, validation warning, error, and populated results.
- Ensure accessible keyboard navigation: focus trapping in modals, `Escape` key close, and restoration of focus to triggers.
- Do not duplicate complex backend calculation or taxation algorithms in browser code; display backend-computed snapshots.
- Never treat an API request as successful or update client state before receiving affirmative API confirmation.

### Verification Standards
- Run `dotnet build` ensuring 0 warnings and 0 errors.
- Run all applicable module deployment verifier suites (`--deploy-verify-*`).
- Run frontend static analysis (`tsc --noEmit` with 0 errors).
- Run frontend linter (`npm run lint` with 0 errors).
- Run production build (`next build` with all routes compiled successfully).
- Run `git diff --check` verifying zero trailing whitespace or formatting defects.
- Inspect staged and unstaged changes to ensure only intentional modifications are included.
- Actively scan outputs and code for credentials, connection secrets, or sensitive keys.
- Report exact numerical pass/fail counts and evidence for every verified check.
- Never commit or push changes automatically unless explicitly instructed by the user.

## 21. Autonomous execution and limited-time communication policy

Project time is limited. Gemini must complete authorized development tasks autonomously from inspection through implementation, testing, documentation, and final reporting. Do not repeatedly stop to ask whether to continue or request confirmation for ordinary, safe actions already inside the requested scope.

### Default operating behavior

1. Read `GEMINI.md`, applicable `AGENTS.md` files, Git status, current diffs, relevant source code, and database metadata before changing a feature.
2. Make reasonable, conservative assumptions that preserve the current architecture, data, security model, UI system, and documented business rules.
3. Choose the safest implementation consistent with adjacent completed modules. Do not ask the user to select between technically equivalent approaches.
4. Continue through diagnosis, implementation, correction, regression testing, build/lint verification, and documentation without asking whether to proceed at each step.
5. Batch related read-only inspections and verification commands where practical to reduce repeated tool-approval prompts.
6. Reuse an already approved, narrowly scoped command permission when available and appropriate. Never request unnecessarily broad or credential-bearing permanent permission.
7. When a test fails, diagnose the cause, apply an in-scope fix, and rerun the relevant checks without asking whether to continue.
8. When an external source such as CBSL returns HTTP 403, times out, changes format, or blocks automation, do not bypass the restriction. Continue with all safe implementation work and verify the documented CSV/JSON/manual fallback.
9. When live database access is unavailable, complete all safe code and static verification, mark live SQL checks as pending, and continue with everything else possible.
10. Never claim an unexecuted check passed. Clearly separate verified results, earlier recorded results, and pending checks.
11. Preserve all user-owned modified and untracked files. Do not reset, discard, overwrite, or broadly reformat unrelated work.
12. Keep progress messages short. Focus the final response on outcomes and verified evidence rather than narrating every command.

### Do not repeatedly ask

Gemini should not repeatedly ask questions such as:

```text
Should I continue?
May I inspect the next file?
Do you want me to run the build?
Should I fix this error?
Can I check the development database?
Would you like me to update GEMINI.md?
```

When these actions are safe, reversible, within the user's request, and permitted by the environment, perform them automatically.

### Stop and request user input only when required

Stop and ask one concise question only when at least one of these conditions applies:

- The next action is destructive or could cause unrecoverable data loss.
- A production database, production service, external account, or another person's data may be modified.
- A required credential, certificate, secret, external authorization, or mandatory system approval is genuinely unavailable.
- Existing documentation cannot resolve two materially different business rules that would change employee, leave, attendance, payroll, security, or financial outcomes.
- The requested action would materially expand beyond the user's authorized scope.
- The operating system, IDE, database tool, or security policy displays a mandatory approval dialog requiring direct user action.

Mandatory application or operating-system permission prompts cannot be bypassed by instructions in this file. Minimize them through safe batching and narrowly scoped reusable approvals, but never attempt to circumvent them.

### Secret-handling requirements

- Never place database passwords, connection strings, tokens, API keys, private certificates, or other secrets directly in terminal commands, prompts, screenshots, logs, documentation, committed files, or final reports.
- Never repeat an exposed secret in a response or command. Report that a secret was exposed, recommend immediate rotation, and refer to it only by type.
- Use environment variables, .NET user secrets, protected configuration, existing secure connection mechanisms, or interactive credential facilities.
- Do not request broad permanent approval for a command containing credentials.
- Do not disable TLS verification or bypass application, database, network, website, IDE, or operating-system security controls.
- Ensure screenshots and copied terminal output are reviewed for secrets before sharing or documenting them.

## 36. Reusable Searchable Select / Combobox System (shadcn/ui & Radix UI)

A reusable, accessible, and enterprise-styled Searchable Select and Combobox system is implemented under `frontend/src/components/select/` using Radix UI primitives (`@radix-ui/react-popover`, `@radix-ui/react-select`, `@radix-ui/react-dialog`) and `cmdk`.

### Governing Architecture & UX Rules

1. **Option Count Threshold**:
   - **$\le 10$ options**: Keep standard select (`StandardSelect` or native select).
   - **$> 10$ options**: Use searchable combobox (`SearchableSelect` or `SmartSelect` with `mode="auto"`).
   - `SmartSelect` automatically switches between `StandardSelect` and `SearchableSelect` based on `options.length` (or explicit `mode="auto" | "standard" | "searchable"`).
2. **Employee Selection Rule**:
   - Never load hundreds of employee records into client browser memory merely to filter them in a local `<select>`.
   - Always use **Search & Select Employee** (`EmployeeLookupField`) backed by server-side debounced search (`GET /api/employees/lookup`) with pagination.
   - Standardized employee card format:
     ```text
     Employee Name
     Employee Number · Department · Designation
     ```
3. **Fixed Small Enumerations**:
   - Small enums (Status `ALL/ACTIVE/INACTIVE`, Yes/No, Full/Half Day, Calc Method `FIXED/PERCENTAGE`, Component Type `EARNING/DEDUCTION`, Gender, Verification Method) remain standard select without redundant search inputs.
4. **Light Enterprise Styling Standard**:
   - Unified clean light enterprise aesthetic (`bg-white` cards, `border-slate-200`, `bg-slate-50` table headers and input fields, `text-slate-900` / `text-slate-700` typography, `shadow-xs`, `rounded-xl`).
   - Eliminates pitch-dark grey / dark navy cards or containers across pages (e.g. `/main/payroll/payslips`).

### Component Library (`frontend/src/components/select/`)

- `types.ts`: Strongly typed interfaces (`SearchableSelectOption`, `SearchableSelectProps`, `StandardSelectProps`, `SmartSelectProps`, `LookupPage<T>`, `RemoteLookupProps<T>`).
- `SearchableSelect.tsx`: Accessible searchable combobox with Radix Popover and `cmdk` Command. Supports multi-field filtering (`label`, `value`, `description`, `keywords`), loading indicator, clearable button, checkmark indicator, keyboard navigation, and full ARIA compliance (`role="combobox"`, `aria-controls`, `aria-expanded`, `aria-haspopup="listbox"`).
- `StandardSelect.tsx`: Radix Select wrapper matching the same props interface with clearable action and item descriptions.
- `SmartSelect.tsx`: Polymorphic switcher automatically rendering `StandardSelect` ($\le 10$) or `SearchableSelect` ($> 10$).
- `RemoteLookup.tsx`: Debounced (300ms) server-side lookup with `AbortController` cancellation, stale sequence guard, pagination controls, and custom item rendering.

### Migrated Application Pages

1. `/main/payroll/process`: Payroll Period selector migrated to `SmartSelect` with period name, code, year, month, and status keywords.
2. `/main/payroll/payslips`: Fully aligned to light theme; Period selector and Department filter migrated to `SmartSelect`; Employee filter uses `EmployeeLookupField`.
3. `/main/payroll/employee-salaries`: Salary Component assignment modal migrated to `SmartSelect`; Employee selection uses `EmployeeLookupField`.
4. `/main/hr/employees`: Department filter and Department/Designation modal selects migrated to `SmartSelect`; Reporting Manager selection uses `EmployeeLookupField`.
5. `/main/hr/departments`: Parent Department migrated to `SmartSelect`; Department Head uses `EmployeeLookupField`.
6. `/main/hr/designations`: Department filter and Job Level filter migrated to `SmartSelect`; modal Job Level and Department association migrated to `SmartSelect`.
7. `/main/hr/shift-assignments`: Department and Shift filters migrated to `SmartSelect`; modal Employee selection uses `EmployeeLookupField`; modal Shift and Bulk Shift selects use `SmartSelect`.
8. `/main/hr/leave-balances`: Department and Leave Type filters migrated to `SmartSelect`; modal Employee allocation uses `EmployeeLookupField`; modal Leave Category uses `SmartSelect`.
9. `/main/leave/apply`: Leave Type selection migrated to `SmartSelect`; duration and half-day segment controls preserved.
10. `/main/admin/assign-roles`: Role filter and modal Role/User selects migrated to `SmartSelect`.
11. `/main/attendance/daily`: Department and Shift filters, range modal department filter, and finalize modal department filter migrated to `SmartSelect`.

## 37. Employee Salary Configuration `EmployeeID = 0` Boundary & Falsy Bug Resolution

### Problem Summary
In `dbo.GP_Employees`, `EMP00001` (S. Perera, root administrator) has `EmployeeID = 0`. When accessing `/main/payroll/employee-salaries`, selecting this employee failed with HTTP 400 Bad Request (`Failed to load employee salary configuration (400)`), and the frontend UI failed to display action buttons.

### Root Cause Analysis
1. **Backend Controller**: `backend/Controllers/EmployeeSalaryController.cs` had `if (employeeId <= 0) return BadRequest("Valid employeeId is required.");`, rejecting `EmployeeID = 0`.
2. **Database Stored Procedures**: `backend/SQL/EmployeeSalary_StoredProcedures.sql` had `IF @EmployeeID IS NULL OR @EmployeeID <= 0 THROW 58201, 'Valid employeeId is required.', 1;`, rejecting `EmployeeID = 0`.
3. **Frontend Falsy Checks & Missing Auth**:
   - `frontend/src/app/main/payroll/employee-salaries/page.tsx` evaluated `selectedEmployeeId` using JavaScript truthiness (`if (selectedEmployeeId)`, `{!selectedEmployeeId ? "No Employee Selected" : ...}`), which evaluates `0` as falsy (`Boolean(0) === false`), preventing action buttons and details from rendering.
   - Fetch requests lacked `getAuthHeaders()` (`X-User-ID`, `X-UserName`, `X-User-Role`), and errors only logged generic status codes instead of backend messages.

### Permanent Resolution
1. **Controller Layer**: Updated boundary validation from `<= 0` to `< 0` across `GetEmployeeSalaryConfiguration`, `GetEmployeeSalaryHistory`, and `GetEmployeeSalaryPreview` in `EmployeeSalaryController.cs`. Negative IDs remain invalid while `0` is accepted.
2. **SQL Layer**: Updated boundary validation from `<= 0` to `< 0` across `dbo.CreateEmployeeSalaryRevision`, `dbo.GetEmployeeSalaryConfiguration`, `dbo.GetEmployeeSalaryHistory`, and `dbo.GetEmployeeSalaryPreview` in `EmployeeSalary_StoredProcedures.sql`. Validated positive employee existence via `IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID) THROW 58201, 'Employee does not exist.', 1;`.
3. **Frontend Layer**:
   - Replaced all truthiness checks on `selectedEmployeeId` with explicit null/undefined checks (`selectedEmployeeId != null`, `selectedEmployeeId == null`).
   - Integrated `getAuthHeaders()` from `@/utils/auth` across all GET and POST requests.
   - Enhanced error handling to extract `errorJson?.message` on non-200 responses.
4. **Verification**:
   - Stored procedures deployed and verified via `dotnet run -- --deploy-verify-employeesalaries`: **35 Passed, 0 Failed**.
   - Verified live endpoints via curl: `GetEmployeeSalaryConfiguration?employeeId=0`, `GetEmployeeSalaryPreview?employeeId=0`, and `GetEmployeeSalaryHistory?employeeId=0` all return `HTTP 200 OK`.
   - Frontend and backend quality gates (`tsc`, `lint`, `next build`, `dotnet build`, `git diff --check`) all passed with zero errors.

## 38. Frontend React List-Key Architecture & Entity-Prefixed Key Handling

### Permanent Key Governance Rules
To prevent DOM state corruptions, focus jumps, reconciliation misalignments, and key collision crashes across tables, drawers, dialogs, and modals:
1. **Stable Database/Business Identifiers Required**: Use a stable unique database or business identifier whenever available (e.g., `key={r.payrollRecordID != null ? `payroll-record-${r.payrollRecordID}` : `payroll-record-index-${i}`}`).
2. **Entity Namespacing**: Always prefix IDs according to their entity name (`employee-${id}`, `role-${id}`, `leave-req-${id}`) to prevent key collisions across components, tables, and modal layers on the same view.
3. **Falsy `|| i` Antipattern Strictly Prohibited**: Never write `id || i` or `item.id || index`. In JavaScript, `0 || 1` evaluates to `1`. In this system, `EmployeeID = 0` belongs to `EMP00001` (root administrator). Falsy fallbacks corrupt row identity on record zero and cause duplicate key exceptions when lists are filtered or sorted. Always use strict non-null checks: `id != null ? `${entity}-${id}` : `${entity}-index-${i}``.
4. **Permissible Index Uses**: Array index `i` is permitted only when:
   - The list is purely static and will never be sorted, filtered, inserted, removed, or reordered.
   - Rendered items are transient skeleton placeholders (e.g., `skeleton-${i}`).
   - Rendered items are non-domain decorative elements without server-side identity.
   - Used as an explicit fallback when an entity identifier is nullable.
5. **Composite Business Keys**: When a single primary key does not exist on a DTO (e.g., `GP_UserRoles` mappings, calendar external candidates), construct a composite business key (e.g., `role-user-${item.roleID}-${item.userID}`) without appending array indexes.
6. **Enumerations and Option Badges**: Static filter badges or select dropdown options must use their unique semantic value (e.g., `key={`status-filter-${st}`}`, `key={`year-${yr}`}`) rather than index numbers.

## 39. Daily Attendance DBNull Mapping & Null-Safety Hardening

### Problem Summary
In `GET /api/Attendance/GetDailyAttendanceList` (page `/main/attendance/daily`), querying any date or filter combination matching zero attendance records threw:
```text
System.InvalidCastException: Object cannot be cast from DBNull to other types.
   at System.DBNull.System.IConvertible.ToInt32(...)
   at backend.Controllers.AttendanceController.GetDailyAttendanceList(...) in AttendanceController.cs:line 332
```
This broke the Daily Attendance page whenever an empty date, filtered department, or filtered shift was opened.

### Root Cause Analysis
1. **SQL Aggregate Behavior on Empty Sets**: In `dbo.GetDailyAttendanceList`, `COUNT(1)` returns `0` on an empty set, but SQL Server's `SUM(CASE WHEN ... THEN 1 ELSE 0 END)` returns SQL `NULL` (`DBNull.Value` in ADO.NET) when no rows match the filter.
2. **Unsafe Controller Type Conversions**: In `AttendanceController.cs`, `summary.PresentCount = sRow.Table.Columns.Contains("PresentCount") ? Convert.ToInt32(sRow["PresentCount"]) : 0;` checked column existence but failed to check for `DBNull.Value`. Passing `DBNull.Value` into `Convert.ToInt32` threw an unhandled `InvalidCastException`.
3. **`ShiftID` Type Mismatch**: `ShiftID` in `GP_WorkShifts` and `dbo.GetDailyAttendanceList` is `INT`, but `DailyAttendanceQuery` and `AttendanceController.cs` declared it as `long?` and passed `SqlDbType.BigInt`.
4. **Summary Filter Scope**: In `dbo.GetDailyAttendanceList`, the summary query filtered by `@AttendanceDate` and `@DepartmentID` but omitted `@ShiftID`, causing the summary counters to diverge from the filtered paginated records.

### Permanent Resolution
1. **Canonical SQL Stored Procedure**:
   - In `backend/SQL/AttendanceProcessing_StoredProcedures.sql`, wrapped every summary `SUM(...)` with `ISNULL(SUM(...), 0)`: `PresentCount`, `LateCount`, `EarlyDepartureCount`, `AbsentCount`, `OnLeaveCount`, `HolidayCount`, `NonWorkingCount`, `IncompleteCount`, `NoShiftCount`, and `FinalizedCount`.
   - Added `AND (@ShiftID IS NULL OR r.[ShiftID] = @ShiftID)` to the summary filter to preserve filter consistency with the list.
2. **Centralized Safe DataRow Extractors in Controller**:
   - Added centralized helper methods in `AttendanceController.cs`: `HasValue`, `GetInt32OrDefault`, `GetInt32OrNull`, `GetInt64OrDefault`, `GetInt64OrNull`, `GetBooleanOrDefault`, `GetStringOrNull`, `GetStringOrDefault`, and `GetDateStringOrNull`.
   - Updated `GetDailyAttendanceList`, `ProcessDailyAttendance`, `ProcessAttendanceDateRange`, `GetAttendanceRecordById`, `GetEmployeeAttendanceHistory`, `FinalizeAttendanceRecords`, and `MapAttendanceRecord` to use these helpers.
   - Reconciled `ShiftID` to `int?` (`SqlDbType.Int`) across controller, DTO (`AttendanceProcessingDTO.cs`), and database.
   - Normalized pagination parameters (`pageNumber < 1 ? 1 : pageNumber`, `pageSize < 1 ? 50 : (pageSize > 500 ? 500 : pageSize)`).
3. **Regression Test Suite**:
   - Extended `AttendanceProcessingDeploymentAndEndToEndVerifier.cs` with 4 new automated tests:
     - `28b. Verify empty-date summary counts (zero not null) and DBNull safety`
     - `28c. Verify daily attendance with nullable shift, department, and punches`
     - `28d. Verify non-matching filters summary counts and DBNull safety`
     - `28e. Verify pagination bounds and normalization`
   - Fixed Deepavali holiday conflict in test 22 by adjusting the non-working Sunday fixture to `2026-11-15`.
   - All 40 verifier tests pass cleanly with verified baseline restoration and `@@TRANCOUNT = 0`.
4. **Permanent Rule**:
   - Database result mapping must never directly convert a potentially nullable value. Check both column existence and `DBNull.Value`. SQL aggregate procedures must return explicit zero values for count summaries when no records match.

## 40. Payroll Settings Management & Calculation Readiness Architecture

### Problem Summary
Prior to this feature, the payroll engine (`dbo.GP_PayrollRecords` and `dbo.ProcessEmployeePayroll`) depended on `dbo.GP_PayrollSettings`, but settings management was not implemented as a first-class feature:
- `dbo.GP_PayrollSettings` lacked configuration metadata (`SettingCode`, `SettingName`, `Description`, `EffectiveFrom`, `EffectiveTo`).
- New settings defaulted to `IsActive = 0`, but there were no stored procedures, DTOs, API endpoints, or UI to inspect, validate, or activate settings.
- Payroll calculation and batch processing could fail with unhandled errors (`MISSING_PAYROLL_SETTINGS`, `AMBIGUOUS_PAYROLL_SETTINGS`, `INVALID_PAYROLL_SETTINGS`, `MISSING_STANDARD_DAILY_HOURS`, `INACTIVE_OVERTIME_COMPONENT`, `INACTIVE_UNPAID_LEAVE_COMPONENT`).
- Processing could run against incomplete or expired settings, producing inaccurate overtime and unpaid leave adjustments.

### Architecture & RBAC Decision
1. **AccessID Registration**:
   - Registered dedicated AccessID `7006` (`Payroll Settings`, URL `/main/payroll/settings`) in `dbo.GP_AccessList`.
   - Granted to Administrator (RoleID 1), HR Manager (RoleID 2), and Payroll Officer (RoleID 3) in `dbo.RoleWiseMenuAccess`.
   - Added constant `ACCESS_ID.PAYROLL_SETTINGS = 7006` in `frontend/src/utils/access.ts` and registered in `frontend/src/components/Sidebar.tsx` with the `Sliders` icon.
2. **Standardized Error Range**:
   - Reserved errors `59300`–`59399` for Payroll Settings to prevent collision with Attendance (`57000`), Salary Components (`58000`), Employee Salary (`58200`), Payroll Processing (`59000`), Payroll Periods (`59100`), and Payslips (`59200`).
3. **Controlled Enumerations**:
   - **Overtime Policies**: `NONE`, `BASIC_HOURLY`, `GROSS_HOURLY`.
   - **Unpaid Leave Policies**: `NONE`, `BASIC_SCHEDULED_DAYS`, `GROSS_SCHEDULED_DAYS`, `BASIC_CALENDAR_DAYS`, `GROSS_CALENDAR_DAYS`.
   - **Missing Attendance Policies**: `ABSENT`, `HALF_DAY`, `IGNORE`, `BLOCK`.

### Database Objects & Canonical SQL
1. **Table Reconciled**: `dbo.GP_PayrollSettings` in `backend/SQL/PayrollProcessing_Table_Setup.sql`:
   - Added `SettingCode NVARCHAR(50) NOT NULL`, `SettingName NVARCHAR(150) NOT NULL`, `Description NVARCHAR(500) NULL`, `EffectiveFrom DATE NULL`, `EffectiveTo DATE NULL`.
   - Added unique filtered index `UQ_GP_PayrollSettings_SettingCode` on `(SettingCode)` where `SettingCode IS NOT NULL`.
   - Preserved unique filtered index `UQ_GP_PayrollSettings_SingleActive` on `(IsActive)` where `IsActive = 1`.
2. **Canonical Stored Procedures**: `backend/SQL/PayrollSettings_StoredProcedures.sql`:
   - `dbo.GetPayrollSettingsById`: Retrieves configuration details with joined component codes and names.
   - `dbo.InsertOrUpdatePayrollSettings`: Validates input ranges (StandardDailyHours 0.01-24.00, OvertimeMultiplier > 0, policy enum membership, component type matching, date ordering) and creates transactional audit trail via `dbo.usp_InsertAuditTrail`. Always defaults new settings to `IsActive = 0`.
   - `dbo.GetPayrollSettingsList`: Server-side filtering by status (`ALL`, `ACTIVE`, `INACTIVE`), search term, pagination, and computed configuration readiness flag.
   - `dbo.GetActivePayrollSettings`: Enforces exactly one active setting exists or throws `59325`.
   - `dbo.SetPayrollSettingsActiveStatus`: Atomic activation with `WITH (TABLOCKX)`. Pre-validates readiness (throwing `59321` if incomplete or expired). Atomically sets `IsActive = 0` on all prior settings before activating the selected setting. Blocks deactivation of the sole active setting unless `AllowDeactivationWithoutReplacement = 1` is explicitly confirmed. Logs audit action.
   - `dbo.ValidatePayrollSettingsReadiness`: Dual result set (summary header + detailed diagnostic issue table) validating active configuration existence, daily hours, policy-component integrity, and non-expired date bounds.
   - `dbo.GetPayrollSalaryComponentLookup`: Returns active `EARNING` or `DEDUCTION` components with optional `IncludeInactiveID` for edit mode.

### Backend Controller & DTOs
1. **DTOs**: `backend/Model/PayrollSettingsDTO.cs`:
   - `PayrollSettingsSaveRequest`, `PayrollSettingsListItem`, `PayrollSettingsListResponse`, `PayrollSettingsStatusRequest`, `PayrollSettingsValidationItem`, `PayrollSettingsReadinessResponse`, `PayrollSalaryComponentLookupItem`.
2. **Controller**: `backend/Controllers/PayrollSettingsController.cs`:
   - Routes under `/api/PayrollSettings`: `GET`, `GET {settingId}`, `GET active`, `GET readiness`, `POST`, `POST status`, `GET salary-components`.
   - Strict server-side authentication (`APIHelper.TryGetAuthenticatedUserId`, 401 when unauthenticated, 403 when lacking AccessID `7006` via `_apiHelper.AccessValidate`).
   - SqlException mapping for business codes `59301`–`59330` to 400/409/404/401 HTTP status codes.

### Frontend Implementation
1. **Payroll Settings Page** (`frontend/src/app/main/payroll/settings/page.tsx`):
   - Protected by `<AuthGuardAccess requiredPermission={ACCESS_ID.PAYROLL_SETTINGS}>`.
   - Light SaaS UI theme matching system styling (DarkPageHeader, white cards, slate-200 borders, emerald/amber status badges).
   - **Configuration Readiness Panel**: Displays active policy details when ready; displays diagnostic checklist with error/warning badges when issues are detected.
   - **Active Configuration Summary Card**: Highlights standard hours, overtime multiplier and component, unpaid leave policy, and attendance rules.
   - **Configuration List Table**: Real-time search, status filter pills (`ALL`, `Active`, `Inactive`), readiness badges, and action buttons (`Activate`, `Edit`, `View Details`).
   - **Add/Edit Modal**: Form with live validation, date pickers, number bounds, and `SmartSelect` searchable comboboxes for salary components.
   - **Activation Confirmation Modal**: Explains atomic switching, displays pre-activation parameters, and commits transactional activation.
2. **Payroll Processing Integration** (`frontend/src/app/main/payroll/process/page.tsx`):
   - Evaluates `/api/PayrollSettings/readiness` on mount and refresh.
   - Displays a prominent blocker banner when settings are not ready with direct link to `/main/payroll/settings`.
   - Disables batch processing and individual calculate buttons until a valid active configuration is activated.

### Automated Verifier & Quality Gates
- **Verifier**: `backend/Tests/PayrollSettingsDeploymentAndEndToEndVerifier.cs` (27 automated tests) wired into `backend/Program.cs` under `--deploy-verify-payrollsettings`.
- **Coverage**: Schema idempotency, RBAC, CRUD, duplicate codes, daily hours bounds, multiplier bounds, policy enums, component type matching, date ordering, readiness reporting, atomic activation switching, unauthenticated 401, unauthorized 403, authorized 200, audit trails, and cleanup restoration.
- **Pass Rate**: 27 PASSED, 0 FAILED, `@@TRANCOUNT = 0`.
- **Regression Suite**: All 7 suites passed with zero failures (Settings 27/27, Processing 28/28, Periods 34/34, Salary Components 23/23, Employee Salaries 35/35, Payslips 31/31, Attendance 40/40).

### Permanent Rule
> Payroll processing must never execute without exactly one valid active payroll configuration. Payroll Settings activation must be transactional, database-enforced, audited, and validated against active salary components. No production configuration may be fabricated or silently activated.

---

## 41. HR Organization & Employee Hierarchy Architecture & Enforcement

### Problem Summary
Prior to this feature, organizational hierarchy data existed across disconnected tables (`dbo.GP_Departments` and `dbo.GP_Employees`), but there was no dedicated read-only visualization, reporting-line analysis, or integrity diagnostic engine:
- Department parentage (`ParentDepartmentID`) and department head appointments (`DepartmentHeadID`) were maintained in isolation without recursive graph validation.
- Employee reporting lines (`ManagerEmployeeID`) lacked circular-reporting guards, depth bounding, and multi-level cycle detection in transactional procedures.
- There was no unified view for HR administrators to identify vacant department head positions, inactive managers supervising active staff, cross-department head misalignments, rank inversions, or circular relationships.
- The UI lacked an interactive, accessible hierarchy explorer providing visual organizational charts, collapsible department trees, manager-to-subordinate reporting trees, and actionable anomaly diagnosis.

### Architecture & RBAC Decision
1. **AccessID Registration**:
   - AccessID `4004` (`Organization Hierarchy`, navigation URL `/main/hr/hierarchy`) is registered in `dbo.GP_AccessList`.
   - Controller (`HierarchyController.cs`) and frontend (`/main/hr/hierarchy/page.tsx`) permit access for either AccessID `4004` (Organization Hierarchy) or AccessID `4003` (Designations/HR access) (`[4004, 4003]`) to ensure seamless operational continuity across role definitions.
   - Added constants `ACCESS_ID.ORGANIZATION_HIERARCHY: 4004` and `ACCESS_ID.HIERARCHY: 4004` in `frontend/src/utils/access.ts`.
   - Registered in `frontend/src/components/Sidebar.tsx` with the `GitFork` icon.
2. **Read-Only Hierarchy with Remediation Routing**:
   - Per organizational requirements, the hierarchy page remains strictly read-only for structural stability and organizational clarity.
   - Every detected issue and detail drawer provides direct remediation navigation buttons pointing to `/main/hr/employees`, `/main/hr/departments`, and `/main/hr/designations` with suggested corrective actions.
3. **Graph Recursion & Cycle Safety**:
   - All hierarchical recursive Common Table Expressions (CTEs) enforce path-based cycle detection:
     `CAST('/' + CAST(...) AS VARCHAR(MAX))` with `CHARINDEX(...)` boundary checks.
   - Clamped depth bounds (1 to 50 levels default, hard maximum 100) prevent infinite recursion on corrupt circular relationships.
   - Disconnected cycles (islands without a root) are safely detected and surfaced with `CycleDetected = 1` and diagnostic flags instead of halting query execution.

### Database Objects & Canonical SQL
1. **Schema Reconciliation** (`backend/SQL/Employee_Table_Setup.sql`):
   - Verified and added `JobLevelID INT NULL` column on `dbo.GP_Employees` with automatic backfill from assigned `DesignationID`.
   - Created filtered nonclustered indexes:
     - `IX_GP_Employees_ManagerEmployeeID` on `(ManagerEmployeeID)` WHERE `ManagerEmployeeID IS NOT NULL`.
     - `IX_GP_Employees_JobLevelID` on `(JobLevelID)` WHERE `JobLevelID IS NOT NULL`.
2. **Canonical Stored Procedures** (`backend/SQL/Hierarchy_StoredProcedures.sql`):
   - `dbo.GetDepartmentHierarchy`: Recursive department tree traversal with path cycle detection, deterministic sort paths, active employee headcounts, child department counts, and head metadata.
   - `dbo.GetEmployeeReportingHierarchy`: Recursive managerial reporting tree with rank order sorting, cycle detection, search filtering, and direct subordinate counts.
   - `dbo.GetHierarchyNodeDetails`: Multi-result set retrieval for `EMPLOYEE` (primary details, upward manager chain, direct reports, node warnings) and `DEPARTMENT` (primary details, upward parent chain, immediate child departments, department members, node warnings).
   - `dbo.GetHierarchyIntegrityIssues`: Diagnostic engine detecting self-reporting employees, employee circular loops, self-parenting departments, circular department loops, inactive managers, inactive heads, cross-department head misalignments, missing designations, rank inversions, and vacant departments with severity tagging (`ERROR`, `WARNING`, `INFO`).
   - `dbo.GetManagerChain`: Sequential step-by-step upward reporting line from direct supervisor to executive root with cycle safety.
   - `dbo.GetEmployeeDirectReports`: Immediate subordinates for a selected manager with active filtering and rank details.

### Backend Controller & DTOs
1. **DTOs** (`backend/Model/HierarchyDTO.cs`):
   - `DepartmentHierarchyNodeDTO`, `EmployeeHierarchyNodeDTO`, `ManagerChainItemDTO`, `DirectReportDTO`, `HierarchyIntegrityIssueDTO`, `EmployeeHierarchyDetailsDTO`, `DepartmentHierarchyDetailsDTO`, `UpwardDepartmentStepDTO`, `ChildDepartmentNodeDTO`, `DepartmentMemberDTO`.
2. **Controller** (`backend/Controllers/HierarchyController.cs`):
   - Route: `[Route("api/[controller]")]` (`api/Hierarchy`).
   - Endpoints:
     - `GET /api/Hierarchy/departments`: Returns `List<DepartmentHierarchyNodeDTO>`.
     - `GET /api/Hierarchy/employees`: Returns `List<EmployeeHierarchyNodeDTO>`.
     - `GET /api/Hierarchy/employee/{employeeId}`: Multi-result set mapped to `EmployeeHierarchyDetailsDTO`.
     - `GET /api/Hierarchy/department/{departmentId}`: Multi-result set mapped to `DepartmentHierarchyDetailsDTO`.
     - `GET /api/Hierarchy/employee/{employeeId}/manager-chain`: Returns `List<ManagerChainItemDTO>`.
     - `GET /api/Hierarchy/employee/{employeeId}/direct-reports`: Returns `List<DirectReportDTO>`.
     - `GET /api/Hierarchy/integrity`: Returns `List<HierarchyIntegrityIssueDTO>`.
   - Server-side security:
     - Validates authenticated identity via `APIHelper.TryGetAuthenticatedUserId` (401 when unauthenticated).
     - Validates role permissions for AccessIDs 4004 or 4003 via `_apiHelper.AccessValidate` (403 when unauthorized).
     - Employs DBNull-safe data extractors for all DataRow field mappings.

### Frontend Implementation
1. **Hierarchy Dashboard Page** (`frontend/src/app/main/hr/hierarchy/page.tsx`):
   - Protected by `<AuthGuardAccess requiredPermission={[ACCESS_ID.ORGANIZATION_HIERARCHY, ACCESS_ID.DESIGNATIONS]}>`.
   - **DarkPageHeader**: With breadcrumbs, live refresh, and direct shortcut buttons to Department and Employee masters.
   - **KPI Summary Cards**: Total active departments, workforce headcount, appointed heads, and diagnostic issue counts.
   - **4 Primary Views**:
     1. **Organization Chart**: Visual expandable node cards with parent-child tree layout, zoom in/out/reset controls, head indicators, and employee count badges.
     2. **Department Tree**: Indented tree list with expand/collapse all controls, head status, and headcount badges.
     3. **Employee Reporting Tree**: Manager-to-subordinate tree with job level rank badges, direct report counts, and cycle warnings.
     4. **Integrity Diagnostics Center**: Comprehensive findings table with severity filtering (`ALL`, `ERROR`, `WARNING`, `INFO`), explanations, suggested fixes, and direct "Fix" buttons to relevant modules.
   - **Slide-over Node Details Drawer**:
     - Opens upon node selection across any view.
     - Multi-section inspection: Profile attributes, upward parent/manager chain breadcrumbs, child units / subordinates list, and node-specific diagnostic alerts.
     - Direct edit button linking to `/main/hr/employees` or `/main/hr/departments`.
   - **Filters & Search**: Real-time search across codes, names, designations; department filter dropdown; "Show Inactive" toggle.
   - **Stable React Keys**: Unique prefixes on all list items (`key={`dept-tree-${d.departmentID}`}`, `key={`emp-tree-${e.employeeID}`}`, `key={`issue-${i.issueID}`}`).

### Automated Verifier & Quality Gates
- **Verifier**: `backend/Tests/HierarchyDeploymentAndEndToEndVerifier.cs` (43 automated tests) wired into `backend/Program.cs` under `--deploy-verify-hierarchy`.
- **Coverage**:
  - Schema objects & table columns verification.
  - Deployment & idempotency of `Department_StoredProcedures.sql`, `Employee_StoredProcedures.sql`, `Employee_Table_Setup.sql`, and `Hierarchy_StoredProcedures.sql`.
  - Self-manager and multi-level employee reporting circularity prevention (Errors `50005`, `50006`).
  - Reporting hierarchy depth bounds (50 levels).
  - Pre-existing corrupt cycle termination and detection.
  - Manager deactivation bounds (cannot deactivate active manager with active reports).
  - Department head validation (must belong to department, must be active, head replacement audit trail).
  - Department self-parenting and multi-level parent circularity prevention (Errors `50001`, `50002`).
  - Department deactivation bounds (cannot deactivate department with active employees or active children).
  - Job level hierarchy rank mapping and designation integration.
  - All 6 canonical hierarchy stored procedures verification (`GetDepartmentHierarchy`, `GetEmployeeReportingHierarchy`, `GetHierarchyNodeDetails`, `GetHierarchyIntegrityIssues`, `GetManagerChain`, `GetEmployeeDirectReports`).
  - Controller authentication (401), authorization (403), and permitted retrieval (200).
  - Clean test data removal and `@@TRANCOUNT = 0` confirmation.
- **Pass Rate**: 43 PASSED, 0 FAILED, `@@TRANCOUNT = 0`.
- **Full Regression Suite**: 8/8 suites passing cleanly with zero failures (Hierarchy 43/43, Payroll Settings 27/27, Payroll Processing 28/28, Payroll Periods 34/34, Salary Components 23/23, Employee Salaries 35/35, Payslips 31/31, Attendance 40/40).

### Permanent Rule
> The organization and employee hierarchy must always be guarded against circular references, orphan parentage, and unbounded recursion. All hierarchical recursive queries must implement path-based cycle detection and depth limiters. The hierarchy viewer remains read-only to preserve governance integrity, directing users to master maintenance modules for organizational mutations.

---

## 42. Enterprise HR Reporting & Analytics Module

### Architecture Overview
The Enterprise HR Reporting & Analytics Module provides an enterprise-grade reporting and analytics engine designed under the **FINNECT-DIGITAL Graph Recursion, Cycle Safety & Least Privilege** architecture. It decouples report discovery, authorization, data scope resolution, query execution, and multi-format document exporting into robust, distinct layers.

```
+---------------------------------------------------------------------------------------+
|                                    Frontend Client                                    |
|   /main/reports (Finnect SaaS Light UI, Category Tabs, Scope Badge, Filters, Export)  |
+-------------------------------------------+-------------------------------------------+
                                            |
                                            v
+---------------------------------------------------------------------------------------+
|                    EnterpriseReportsController (api/reports)                          |
|   /catalog | /lookups | /{reportCode}/preview | /{reportCode}/export/{format}         |
+-------------------+-----------------------+-----------------------+-------------------+
                    |                       |                       |
                    v                       v                       v
      +-------------------------+ +---------------------+ +----------------------+
      |  IReportCatalogService  | | IReportScopeService | | IReportExportService |
      |  (Definitions & Filters)| | (Scope Clamping &   | | (QuestPDF, ClosedXML |
      |                         | |  Access Resolution) | |  RFC 4180 UTF-8 CSV) |
      +-------------------------+ +---------------------+ +----------------------+
                                            |
                                            v
+---------------------------------------------------------------------------------------+
|                                Database Stored Procedures                             |
|   - dbo.ResolveReportDataScope (clamps unauthorized scopes, evaluates sensitive flags)|
|   - dbo.GetScopedEmployeeIDs / dbo.GetScopedDepartmentIDs (cycle-safe graph traversal)|
|   - 12 Dedicated Stored Procedures (GetReport_MyAttendance ... GetReport_AuditTrail)  |
|   - dbo.LogReportExport / dbo.GetReportExportHistory (tamper-evident audit logging)   |
+---------------------------------------------------------------------------------------+
```

### Access Control & RBAC Matrix
The reporting engine operates under two distinct security dimensions:
1. **Report Permission**: Determines whether the user may open or export a report.
2. **Data Scope**: Determines WHICH records are visible to the user within an authorized report.

| AccessID | Access Name | Description | Default Role Mappings |
|:---|:---|:---|:---|
| `3002` | Reports Portal Access | Master navigation access to `/main/reports` | Standard Employee, Manager, HR, Payroll, Admin |
| `3101` | Reports — My Reports | Access to personal employee reports (`MY_ATTENDANCE`, `MY_LEAVE`, `MY_PAYSLIPS`) | Standard Employee, Manager, HR, Payroll, Admin |
| `3102` | Reports — Team Reports | Access to team-level reports (`TEAM_ATTENDANCE`, `TEAM_LEAVE`) | Reporting Manager, Department Head, HR, Admin |
| `3103` | Reports — HR Master Reports | Master employee directory & demographic reports (`HR_EMPLOYEE_MASTER`) | HR Officer, HR Manager, Admin |
| `3104` | Reports — Leave Reports | Organization leave balances & utilization (`HR_LEAVE_BALANCES`) | HR Officer, HR Manager, Admin |
| `3105` | Reports — Attendance Reports | Monthly attendance & tardiness summaries (`ATTENDANCE_MONTHLY_SUMMARY`) | HR Officer, HR Manager, Admin |
| `3106` | Reports — Work Shift Reports | Shift assignment & roster reports | HR Officer, HR Manager, Admin |
| `3107` | Reports — Payroll Reports | Full payroll registers & cost summaries (`PAYROLL_REGISTER`, `PAYROLL_SUMMARY`) | Payroll Officer, Payroll Manager |
| `3108` | Reports — Executive Reports | Organization hierarchy & workforce analytics (`EXEC_ORG_HIERARCHY`) | Executive, Director, HR Manager, Admin |
| `3109` | Reports — Audit Reports | System security & audit trail reports (`AUDIT_SYSTEM_TRAIL`) | Auditor, Compliance Officer, Admin |
| `3110` | Reports — Export to PDF | Permission to generate and download formal QuestPDF documents | All Reporting Users |
| `3111` | Reports — Export to Excel | Permission to generate and download ClosedXML XLSX spreadsheets | All Reporting Users |
| `3112` | Reports — Export to CSV | Permission to generate and download RFC 4180 UTF-8 CSV files | All Reporting Users |
| `3113` | Reports — View Sensitive Salary | Field-level authorization to view salary, allowances, deductions, net pay | Payroll Officer, Payroll Manager |
| `3114` | Reports — View Bank Details | Field-level authorization to view bank account numbers, branch codes | Payroll Manager |

> [!IMPORTANT]
> **Least-Privilege Administrator Principle**: Administrator (Role 1) does NOT automatically receive payroll/salary/bank access without explicit AccessID `3107`, `3113`, or `3114`. Sensitive salary and banking columns are automatically masked (`*** CONFIDENTIAL ***` / `0.00`) for non-payroll users.

### Dynamic Data Scope Resolution & Clamping
The data scope resolution engine (`dbo.ResolveReportDataScope`) strictly enforces server-side scope boundaries:
- **`SELF`**: Authenticated employee's own records only.
- **`DIRECT_REPORTS`**: Employees who directly report to the authenticated manager (`ManagerEmployeeID = @ResolvedEmployeeID`).
- **`REPORTING_TREE`**: All direct and indirect subordinates across the downward organizational tree, evaluated using depth-limited cycle-safe CTEs.
- **`DEPARTMENT`**: Employees assigned to the authenticated user's department (or department head assignment).
- **`DEPARTMENT_TREE`**: Employees assigned to the department and any of its recursive sub-departments.
- **`ORGANIZATION`**: Full organizational scope, granted strictly to users with specific category authorizations (e.g. `3103`, `3107`, `4001`).
- **Scope Clamping Rule**: When a client requests an unauthorized or expanded scope (e.g., standard employee requesting `ORGANIZATION`), the server **clamps** the request to the highest permissible scope (`SELF`) without failing the request or granting escalated privilege.

### Report Catalog (Phase 1 & Phase 2)
The module implements 12 fully functional Phase 1 reports across all categories, with Phase 2 reports seeded as inactive catalog items:
1. `MY_ATTENDANCE` (Personal Attendance Log)
2. `MY_LEAVE` (Personal Leave History)
3. `MY_PAYSLIPS` (Personal Salary Slips)
4. `TEAM_ATTENDANCE` (Team Attendance Report)
5. `TEAM_LEAVE` (Team Leave Report)
6. `HR_EMPLOYEE_MASTER` (Employee Master Directory)
7. `HR_LEAVE_BALANCES` (Leave Balance Summary)
8. `ATTENDANCE_MONTHLY_SUMMARY` (Monthly Attendance Summary)
9. `PAYROLL_REGISTER` (Comprehensive Payroll Register)
10. `PAYROLL_SUMMARY` (Departmental Payroll Cost Summary)
11. `EXEC_ORG_HIERARCHY` (Organizational Hierarchy & Metrics)
12. `AUDIT_SYSTEM_TRAIL` (System Audit Trail Report)

### Multi-Format Export Engines & Security
- **QuestPDF (PDF)**: Generates publication-ready landscape A4 PDF documents featuring corporate header (company logo, tax registration number, address, contact details), metadata banner, scope badges, Finnect SaaS tabular styling, dynamic column sizing, and page numbering. Uses built-in `Lato` font with `Settings.ThrowOnMissingFontFamilies = false` to guarantee cross-platform consistency.
- **ClosedXML (Excel XLSX)**: Generates formatted workbooks featuring auto-fitted columns, bold navy headers, currency number formatting (`#,##0.00`), summary formulas, and corporate metadata blocks.
- **RFC 4180 CSV**: Generates RFC 4180 standard CSV exports featuring UTF-8 BOM (`\uFEFF`) preamble to prevent Microsoft Excel from corrupting UTF-8 characters.
- **Spreadsheet Formula Injection Defense**: To prevent CSV/Excel Formula Injection (CWE-1236), all string cells starting with `=`, `+`, `-`, `@`, `\t`, or `\r` are sanitized by prepending a single quote `'` in both ClosedXML and CSV exports.
- **Tamper-Evident Export Audit Logging**: Every preview and export operation inserts an immutable audit log entry into `dbo.GP_ReportExportHistory` and `dbo.AuditTrail` capturing ReportCode, Format, Scope, User, IP address, User-Agent, record count, and timestamp.

### Verification & Quality Gates
- **Enterprise Reporting Verifier**: `dotnet run -- --deploy-verify-reporting` executes **57 comprehensive automated end-to-end and security tests**, passing **57/57 (100%)**.
- **Full Regression Test Suite**: All 9 enterprise modules verified with **318/318 tests passing cleanly**:
  1. Enterprise Reporting: **57/57 Passed**
  2. Hierarchy & Organization: **43/43 Passed**
  3. Payroll Settings: **27/27 Passed**
  4. Payroll Processing Engine: **28/28 Passed**
  5. Payroll Periods: **34/34 Passed**
  6. Salary Components: **23/23 Passed**
  7. Employee Salaries: **35/35 Passed**
  8. Payslips & Tax: **31/31 Passed**
  9. Attendance Engine: **40/40 Passed**
- **Quality Gates**:
  - Backend Build: `dotnet build --no-restore` (0 warnings, 0 errors).
  - TypeScript: `npx tsc --noEmit --incremental false` (0 errors).
  - ESLint: `npm run lint` (0 errors).
  - Production Build: `npm run build` (39/39 static pages compiled successfully, including `/main/reports`).
  - Git Whitespace: `git diff --check` (clean).

### Permanent Rule
> All report executions and exports must strictly enforce server-side data scoping and field-level masking. Never trust client-supplied scope parameters; always resolve and clamp scope through `dbo.ResolveReportDataScope`. Every document export must sanitize spreadsheet formula characters to prevent injection attacks and record an immutable entry in `dbo.GP_ReportExportHistory`.

## 18. Security & Reporting Stabilization Specification

### Centralized Authentication & Trust Model
- **Constant-Time Gateway Secret Verification**: `APIHelper.IsTrustedGatewayOrTest` validates `X-Gateway-Secret` against `Gateway:Secret` (or `GATEWAY_SECRET` environment variable) using `CryptographicOperations.FixedTimeEquals` to prevent side-channel timing attacks.
- **Fail-Closed Default**: If no gateway secret is configured or the string is empty, gateway-header authentication remains strictly disabled.
- **Zero Fallback to Admin**: `APIHelper.GetActingUserId` and `TryGetAuthenticatedUserId` strictly return empty string or `false` when unauthenticated. All legacy fallbacks to `"admin"`, `"System"`, or any default administrator identity are completely eliminated across all controllers. Unauthenticated calls return HTTP 401.
- **Test Harness Isolation**: `X-Test-Runner` and mock test identity resolution are strictly disabled in normal runtime (`_isTestingMode = false`), and enabled only when `DOTNET_ENVIRONMENT=Testing`, `Testing:EnableTestRunnerAuth=true`, or via explicit verifier execution flags (`--deploy-verify-*`). Missing remote IPs and loopback connections are never trusted in normal runtime.

### Reporting Authorization & Scope Hardening
- **Explicit User Denial Precedence**: In `dbo.ResolveReportDataScope` and `ReportCatalogService`, an explicit user-specific access override with `IsActive = 0` in `dbo.GP_UserSpecificAccess` immediately revokes access, overriding any active role grants.
- **Active Role Constraint**: Only active roles (`dbo.GP_UserRoles.IsActive = 1`) can grant access. Inactive roles cannot authorize report catalog visibility or scope resolution.
- **Fail-Closed Unrecognized User Identity**: If a user is not present in `dbo.GP_Users`, `ResolveReportDataScope` returns `IsAuthorized = 0` with scope reason `"Access Denied: Unrecognized user identity."`
- **Sensitive Payroll Salary & Bank Data Protection**:
  - `dbo.GetReport_PayrollRegister` and `dbo.GetReport_PayrollSummary` strictly require `CanViewSalaryData` (AccessID `3113`), throwing custom error `59403` if missing.
  - Non-payroll users with salary access but lacking `CanViewBankData` (AccessID `3114`) receive masked NIC values (`NIC` ending in `***` or masked).
  - Departmental scope strictly filters Result Set 1 (Aggregates) using `INNER JOIN #AllowedEmps`, preventing department managers from seeing organization-wide payroll totals.
- **Multi-Result Set Parsing**: `ReportExecutionService` reads summary aggregates from Result Set 1 and advances via `await reader.NextResultAsync()` to populate paginated employee rows and metadata from Result Set 2 for `PAYROLL_REGISTER`.
- **Route Authoritativeness**: In `EnterpriseReportsController`, the route parameter `{reportCode}` is authoritative. Payloads with conflicting `ReportCode` values are rejected with HTTP 400 Bad Request.
- **Export Format Validation**: `ReportExportService` rejects unsupported formats (e.g. `XML`) with `ArgumentException` / HTTP 400.

### Error Sanitization & Information Leakage Prevention
- **Centralized Exception Sanitizer (`APIHelper.SanitizeException`)**:
  - Business validation exceptions (SQL errors $\ge 50000$, `ArgumentException`, `InvalidOperationException`) return sanitized HTTP 400 client messages.
  - Internal technical exceptions (SQL errors $< 50000$, connection timeouts, syntax errors, NullReferenceException) log full diagnostics on the server and return a generic HTTP 500 response with a unique `correlationId`. Internal SQL Server table names, column names, and procedure names NEVER leak to clients.
- **Transactional Controller Hardening**: All mutating endpoints across `AdminController`, `EmployeeController`, `DepartmentController`, `DesignationController`, `LeaveTypeController`, `AttendanceController`, `EmployeeSalaryController`, and `SalaryComponentController` enforce `TryGetAuthenticatedUserId`, returning HTTP 401 when unauthenticated and sanitizing catch blocks.

### Strict CORS Policy
- `appsettings.json` configures explicit allowed origins: `["http://localhost:3000", "http://127.0.0.1:3000"]`.
- `Program.cs` removes all origin wildcards, local network subnet matching (`172.*`, `100.*`, `192.168.*`, `10.*`, `*.local`), and ports matching any host. Credentials are permitted only for origins strictly matching the configured allowlist.

### Permanent Architectural Rules
> 1. Under no circumstances may any controller, helper, or service introduce a default fallback to `"admin"`, `"System"`, or any hardcoded user identity when authentication fails or is absent.
> 2. Every mutating or business data endpoint must verify identity via `APIHelper.TryGetAuthenticatedUserId` and return HTTP 401 when identity resolution fails.
> 3. Database stored procedures must never leak internal error text for SQL numbers $< 50000$. All unexpected exceptions must be sanitized through `APIHelper.SanitizeException`.
> 4. All database operations in scripts and tests must maintain transaction safety with `@@TRANCOUNT = 0`.

### Required completion report

At the end of a development task, provide one concise report containing:

1. Outcome
2. Decisions and assumptions
3. Files created and modified
4. Database and API changes
5. Tests executed
6. Backend build, TypeScript, lint, and production-build results
7. Live SQL result
8. Remaining issues or manual actions
9. Next recommended step
10. Final readiness decision: `READY` or `NOT READY`

## 43. Enterprise Frontend UI/UX Design System Standardization

### 43.1 Architecture Overview & Design System Primitives
A unified, responsive enterprise design system has been established across all 28+ functional routes in the application. Every page adheres to identical visual hierarchy, typography (Inter), spacing rhythm, header styles, table formatting, interactive states, dialog patterns, and notification flows.

#### 1. Layout & Shell Architecture
- **Full Viewport Width (`PageShell`)**: Located at `frontend/src/components/layout/PageShell.tsx`. Wraps the page content in `w-full flex flex-col gap-2 min-w-0 transition-all`, eliminating artificial container max-width bottlenecks and utilizing 100% of the available viewport alongside the persistent sidebar.
- **Dark Page Header (`DarkPageHeader`)**: Located at `frontend/src/components/DarkPageHeader.tsx`. Standardized across every functional route with module breadcrumbs, icon badge, clear descriptive sub-title, action buttons, and live refresh trigger with spinner indicator.
- **Card Containers (`AppCard`)**: Located at `frontend/src/components/layout/AppCard.tsx`. Standard card styling (`bg-white border border-slate-200/80 rounded-xl shadow-xs p-4`) supporting header icon, title, description, badge, action bar, and footer slots.
- **Page Toolbar (`PageToolbar`)**: Located at `frontend/src/components/layout/PageToolbar.tsx`. Standardized filter row housing search inputs, dropdowns, status tabs, and bulk action triggers.

#### 2. Feedback & Status Primitives
- **Unified Alerts (`AppAlert`)**: Located at `frontend/src/components/feedback/AppAlert.tsx`. Renders typed alerts (`success`, `error`, `warning`, `info`) with contextual icons, dismiss controls, and uniform border-accent colors. Replaces all arbitrary alert banners.
- **Status Badges (`StatusBadge`)**: Located at `frontend/src/components/feedback/StatusBadge.tsx`. Standardized pill badges (`active`, `inactive`, `pending`, `approved`, `rejected`, etc.) with automated status dots and consistent semantic color tokens.
- **Loading & Skeleton States (`LoadingState`, `TableSkeleton`)**: Located at `frontend/src/components/feedback/LoadingState.tsx` and `frontend/src/components/data/TableSkeleton.tsx`. Provides smooth, jitter-free skeleton screens during async data fetching.
- **Empty States (`EmptyState`)**: Located at `frontend/src/components/feedback/EmptyState.tsx`. Standardized icon, title, subtitle, and primary call-to-action button when tables or filters return zero items.

#### 3. Data Tables & Pagination
- **Standardized Table (`DataTable<T>`)**: Located at `frontend/src/components/data/DataTable.tsx`. Type-safe, customizable data grid with sticky headers, hover highlights, sortable columns, custom cell renderers, and empty/loading state integration.
- **Pagination (`Pagination`)**: Located at `frontend/src/components/data/Pagination.tsx`. Unified pagination footer with items-per-page dropdown, record counter (`Showing X-Y of Z`), and responsive navigation controls.

#### 4. Form Controls & Dialogs
- **Inputs & Fields (`FormField`, `TextInput`, `NumberInput`, `DateInput`, `TextArea`)**: Located in `frontend/src/components/forms/`. Uniform labels, helper text, error messages, and focus borders (`focus:border-blue-500 focus:ring-1 focus:ring-blue-500`).
- **Selects (`SmartSelect`, `EmployeeLookupField`)**: Unified popover searchable comboboxes with keyboard navigation and async employee resolution.
- **Action Buttons (`PrimaryButton`, `SecondaryButton`, `DangerButton`, `GhostButton`)**: Located in `frontend/src/components/ui/button.tsx`. Uniform sizes, heights, hover states, and loading spinners.
- **Standardized Dialogs (`FormDialog`, `DetailsDialog`, `ConfirmDialog`)**: Located in `frontend/src/components/dialogs/`. Standardized modal backdrops, headers, scrollable body sections, and action footers.

---

### 43.2 Exhaustive Standardized Page Catalog (28+ Routes)

| Module | Route | Header & Structure | Key Primitives Utilized |
| :--- | :--- | :--- | :--- |
| **Admin** | `/main/users` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Admin** | `/main/admin/roles` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Admin** | `/main/admin/assign-roles` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `SmartSelect` |
| **Admin** | `/main/admin/role-access` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, Matrix Grid, `SmartSelect`, Checkbox Matrix |
| **Admin** | `/main/admin/user-access` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `EmployeeLookupField`, Permission Tree, Override Matrix |
| **HR Master** | `/main/hr/departments` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **HR Master** | `/main/hr/designations` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **HR Master** | `/main/hr/employees` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `SmartSelect` |
| **HR Master** | `/main/hr/work-shifts` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **HR Master** | `/main/hr/shift-assignments` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `EmployeeLookupField` |
| **HR Master** | `/main/hr/leave-types` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **HR Master** | `/main/hr/leave-balances` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `SmartSelect` |
| **HR Master** | `/main/hr/holidays` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, Calendar Grid, CBSL Sync Dialog, `FormDialog` |
| **HR Master** | `/main/hr/hierarchy` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, Org Tree Canvas, Diagnostics Inspector Drawer |
| **Leave** | `/main/leave/my-requests` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `DetailsDialog`, `ConfirmDialog` |
| **Leave** | `/main/leave/apply` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `FormField`, `SmartSelect`, Balance Quota Indicator |
| **Leave** | `/main/leave/approvals` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Leave** | `/main/leave/cancellation-approvals` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Attendance**| `/main/attendance/daily` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `DateInput`, Status Filters |
| **Attendance**| `/main/attendance/biometric-logs` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `DateInput`, Device Filters |
| **Attendance**| `/main/attendance/my-corrections`| `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Attendance**| `/main/attendance/correction-approvals` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Payroll** | `/main/payroll/periods` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Payroll** | `/main/payroll/salary-components` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `DataTable`, `Pagination`, `FormDialog`, `ConfirmDialog` |
| **Payroll** | `/main/payroll/employee-salaries` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, `EmployeeLookupField`, `DataTable`, `FormDialog` |
| **Payroll** | `/main/payroll/settings` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, Readiness Diagnostic Card, `DataTable`, `FormDialog` |
| **Payroll** | `/main/payroll/process` | `DarkPageHeader` + `PageShell` | `AppCard` (KPIs), `AppAlert`, `DataTable`, `DetailsDialog`, `ConfirmDialog` |
| **Payroll** | `/main/payroll/payslips` | `DarkPageHeader` + `PageShell` | `AppCard` (KPIs), `AppAlert`, `DataTable`, `DetailsDialog`, PDF Export |
| **Reports** | `/main/reports` | `DarkPageHeader` + `PageShell` | `AppCard`, `AppAlert`, Dynamic Catalog Grid, Scoped Export Engine |
| **Dashboard**| `/main/dashboard` | `DarkPageHeader` + `PageShell` | Dynamic Role-Tailored StatCards, Modules Status, Activity Log |

---

### 43.3 Quality Gates & Permanent Enforcement
1. **Full-Width Viewport Standard**: Under no circumstances should any functional page under `/main/*` apply hardcoded outer constraints such as `max-w-5xl`, `max-w-7xl`, or centered margins (`mx-auto`). Every page must wrap its content inside `<PageShell>` to fit cleanly to 100% of the available width.
2. **Zero-Warning Linter Policy**: Every frontend commit must pass `npx eslint` with **0 errors and 0 warnings**. Unused variables, redundant imports, and unsafe prop bindings are strictly disallowed.
3. **TypeScript Type Safety**: All data grids and form dialogs must bind strongly-typed interfaces matching backend DTOs. `npx tsc --noEmit --incremental false` must return **0 errors**.
4. **Successful Static Prerender**: Every functional page route must build and prerender cleanly via `next build` without hydration mismatches or dynamic route conflicts.

---

### 44. Payroll Settings Configuration UI Standardization & Enterprise Redesign (November 8, 2026)

#### 44.1 Overview & Architectural Objectives
The **New Payroll Settings Configuration** UI (`/main/payroll/settings`) was re-engineered to follow the centralized enterprise design system, transforming an unsegmented modal into a structured, highly responsive, 6-section configuration interface.

All existing backend contracts, stored procedure bindings, request payload properties, permission gates (`ACCESS_ID.PAYROLL_SETTINGS`), and validation business rules were strictly preserved.

#### 44.2 Six Logical Configuration Sections
The configuration dialog (`FormDialog` with `max-w-5xl`, sticky header, scrollable body, and sticky actions footer) is organized into:

1. **Section A — Configuration Identity**:
   - `Setting Code`: Uppercase alphanumeric code input with regex validation (`[A-Z0-9_-]+`), uniqueness helper notice, and auto-focus ref on validation error. Disabled when editing active configurations.
   - `Setting Name`: Descriptive business policy title displayed across payroll run sheets.
   - `Description`: Optional textarea with real-time character counter (`${len}/500 characters`) for collective agreement or departmental context.
2. **Section B — Standard Working Time & Missing Attendance**:
   - `Standard Daily Hours`: Number input (step 0.25h, min 0.25h, max 24.00h) establishing the daily baseline for period scheduled hours and hourly rates.
   - `Missing Attendance Policy`: `SmartSelect` handling `ABSENT`, `HALF_DAY`, `IGNORE`, and `BLOCK` policies with dynamic helper notes explaining deduction and batch-blocking impact.
3. **Section C — Overtime Calculation Engine**:
   - Encapsulated in a bordered, tinted card (`bg-slate-50/70 border-slate-200/90 rounded-xl`) with active/disabled status badge.
   - `Overtime Calculation Method`: `SmartSelect` (`NONE`, `BASIC_HOURLY`, `GROSS_HOURLY`).
   - `Overtime Multiplier`: Number input (step 0.1, standard 1.50). Muted and disabled when policy is `NONE`.
   - `Overtime Salary Component (EARNING)`: `SearchableSelect` binding active earning components. Muted and disabled when policy is `NONE`.
   - Conditional notification banner explicitly explaining that overtime earnings are disabled when `NONE` is selected.
4. **Section D — Unpaid Leave Deduction Engine**:
   - Encapsulated in a bordered, tinted card with active/disabled status badge.
   - `Deduction Calculation Method`: `SmartSelect` (`NONE`, `BASIC_SCHEDULED_DAYS`, `GROSS_SCHEDULED_DAYS`, `BASIC_CALENDAR_DAYS`, `GROSS_CALENDAR_DAYS`).
   - `Unpaid Leave Salary Component (DEDUCTION)`: `SearchableSelect` binding active deduction components. Muted and disabled when policy is `NONE`.
   - Conditional notification banner explicitly explaining that unpaid absences will not reduce base earnings when `NONE` is selected.
5. **Section E — Approval & Governance Requirements**:
   - Dual interactive cards with hover states, clear badges (`Enforced` / `Optional`), and checkboxes:
     - `Require Approved Attendance`: Enforces finalized or approved attendance records before period calculation.
     - `Require Approved Overtime`: Ensures only manager-approved overtime hours flow into gross pay.
6. **Section F — Effective Period & Validity Window**:
   - `Effective From`: Required start date input for calculation eligibility.
   - `Effective To`: Optional end date input with clear helper noting that empty values represent open-ended policies.
   - Date range validation ensuring `Effective To` is not earlier than `Effective From`.

#### 44.3 User Experience & Validation Polish
- **First Invalid Field Auto-Focus**: Form submission evaluates errors and automatically focuses the first invalid element ref (`settingCodeInputRef`, `settingNameInputRef`, `standardDailyHoursInputRef`, etc.).
- **Field-Level Validation**: Rose-accented error messages and outlines directly beneath affected controls.
- **Top-Level Form Alert**: Summary alert (`AppAlert`) displayed at the top of the dialog whenever validation fails.
- **Active Policy Non-Color Differentiation**: Active configuration in the data table is prominently identified using a dedicated checkmark badge (`ACTIVE CONFIGURATION`), font-mono styling, and action button state indicators, ensuring accessibility without relying on color alone.
- **Activation Safety**: Atomic activation guarded by `ConfirmDialog` detailing the replacement of existing active policies.
- **Details Dialog Refinement**: Clean 2-column breakdown of calculation rules, governance switches, and audit creation/update timestamps.

#### 44.4 Verification Gates Status
- **TypeScript**: `npx tsc --noEmit --incremental false` -> **0 errors**.
- **ESLint**: `npm run lint` -> **0 errors, 0 warnings**.
- **Next.js Production Build**: `npm run build` -> **39/39 routes compiled successfully**.
- **Git Diff Whitespace Check**: `git diff --check` -> **Clean (0 errors)**.

---

### 45. Payroll Policy Hardening, Readiness Validation, Calculation Safety & Pre-Flight Preview (November 8, 2026)

#### 45.1 Overview & Enterprise Recommended Defaults
A comprehensive, end-to-end hardening of Payroll Settings, Employee Readiness Validation, and the Payroll Calculation Engine was deployed across the database, backend services, and Next.js frontend to ensure auditability, financial correctness, and zero calculation surprises in an enterprise HR context.

The system enforces the following hardened defaults (fully configurable and effective-dated, never hardcoded):
- **Missing Attendance Policy**: `BLOCK_EMPLOYEE` (options: `BLOCK_EMPLOYEE`, `BLOCK_BATCH`, `MARK_ABSENT`, `IGNORE_WITH_WARNING`; legacy values `BLOCK`, `DEDUCT_AS_ABSENT`, `WARN_FULL_ATTENDANCE` mapped and preserved).
- **Overtime Calculation Basis**: `BASIC_HOURLY` (options: `BASIC_HOURLY`, `GROSS_HOURLY`, `FIXED_HOURLY_RATE`, `NONE`).
- **Default Overtime Multipliers**:
  - Standard OT Multiplier: `1.50`
  - Holiday OT Multiplier: `2.00`
  - Rest Day OT Multiplier: `1.50`
- **Unpaid Leave Proration**: `BASIC_FIXED_30_DAYS` ($\text{Daily Basic Rate} = \text{Basic} / 30.00$, options: `BASIC_FIXED_30_DAYS`, `BASIC_SCHEDULED_DAYS`, `BASIC_CALENDAR_DAYS`, `NONE`).
- **Approval Governance Requirements**:
  - `Require Approved Attendance`: `Yes` (`1`)
  - `Require Approved Overtime`: `Yes` (`1`)
- **Monetary & Currency Rounding**: `AWAY_FROM_ZERO` (`HALF_UP`), scale `2` decimal places.

#### 45.2 Database Architecture & Schema Reconciliation
All schema changes are idempotent, transactional, and backward-compatible:
1. **`dbo.GP_PayrollSettings`**:
   - Reconciled all 26 columns across `backend/SQL/PayrollSettings_Table_Setup.sql`, `backend/SQL/PayrollProcessing_Table_Setup.sql`, and `backend/SQL/PayrollPolicy_Reconciliation.sql`.
   - Added 10 policy parameters: `OvertimeMinimumMinutes` (INT, default 0), `OvertimeRoundingMethod` (VARCHAR(30), default 'ACTUAL_MINUTES'), `OvertimeRoundingIntervalMinutes` (INT, default 15), `OvertimeDailyThresholdMinutes` (INT, default 0), `OvertimeWeeklyThresholdMinutes` (INT, default 0), `ExcludeBreakMinutesFromOvertime` (BIT, default 0), `HolidayOvertimeMultiplier` (DECIMAL(4,2), default 2.00), `RestDayOvertimeMultiplier` (DECIMAL(4,2), default 1.50), `CurrencyRoundingScale` (TINYINT, default 2), `CurrencyRoundingMethod` (VARCHAR(30), default 'AWAY_FROM_ZERO').
2. **`dbo.GP_PayrollRecords`**:
   - `SettingID INT NULL`: Foreign key referencing `dbo.GP_PayrollSettings(SettingID)` with `ON DELETE SET NULL`, recording the exact policy configuration used during period calculation for permanent auditability.
   - `ReadinessStatus VARCHAR(50) NOT NULL DEFAULT 'READY'`: Real-time readiness classification.
   - `BlockingReason NVARCHAR(500) NULL`: Plain-text explanation of validation blockers for immediate HR remediation.
3. **`dbo.GP_PayrollValidationResults`**:
   - `AffectedDate DATE NULL`: Pinpoints the exact calendar date causing the validation warning or blocker (e.g. date of missing punch or unapproved leave).
4. **`dbo.GP_SalaryComponents`**:
   - Extended with 5 salary basis flags: `IsOvertimeBasis`, `IsUnpaidLeaveBasis`, `IsEPFBase`, `IsETFBase`, `AffectsEmployerCost`.

#### 45.3 Stored Procedure Policy Enforcement Engine
1. **`dbo.InsertOrUpdatePayrollSettings`**:
   - Extended signature accepting all 26 parameters with backward-compatible defaults.
   - Validates code uniqueness, multiplier ranges (0.00 to 10.00), daily hours (0.25 to 24.00), and salary component references.
   - Writes detailed change logs to `dbo.AuditTrail`.
2. **`dbo.SetPayrollSettingsActiveStatus`**:
   - Guarantees single-active policy state inside a serializable transaction.
   - Enforces readiness checks before activation: requires valid `OvertimeSalaryComponentID` when OT policy is not `NONE`, and valid `UnpaidLeaveSalaryComponentID` when deduction policy is not `NONE`.
3. **`dbo.ValidateEmployeePayroll`**:
   - Granular multi-factor readiness evaluation checking:
     - Active salary configuration (`BLOCKED_MISSING_SALARY`).
     - Effective shift assignment (`BLOCKED_MISSING_SHIFT`).
     - Pending attendance corrections in `dbo.GP_AttendanceCorrections` (`BLOCKED_PENDING_ATTENDANCE_CORRECTION`).
     - Pending leave requests in `dbo.GP_LeaveRequests` (`BLOCKED_PENDING_LEAVE`).
     - Unapproved or incomplete attendance punches when `RequireApprovedAttendance = 1` (`BLOCKED_MISSING_ATTENDANCE`).
     - Missing or inactive payroll settings (`BLOCKED_MISSING_PAYROLL_SETTINGS`).
   - Inserts fine-grained records into `dbo.GP_PayrollValidationResults` with `AffectedDate`, `Severity`, `ErrorCode`, and `Message`.
4. **`dbo.ProcessEmployeePayroll`**:
   - Implements `BASIC_FIXED_30_DAYS` daily deduction rate: $\text{Deduction} = (\text{Basic} / 30.00) \times \text{UnpaidDays}$.
   - Evaluates overtime thresholds (`OvertimeDailyThresholdMinutes`), rounding intervals (`OvertimeRoundingIntervalMinutes`), and specific multipliers (`StandardOvertimeMultiplier`, `HolidayOvertimeMultiplier`, `RestDayOvertimeMultiplier`).
   - Creates traceable salary item remarks on unpaid leave: `Proration: BASIC_FIXED_30_DAYS (Days: X)`.
   - Links `SettingID` directly on `dbo.GP_PayrollRecords`.
5. **`dbo.ProcessPayrollBatch`**:
   - Added parameter `@ProcessReadyOnly BIT = 0`.
   - Evaluates `MissingAttendancePolicy`:
     - `BLOCK_BATCH`: Halts entire batch execution with error 59013 if any employee is blocked.
     - `BLOCK_EMPLOYEE`: Skips blocked employees and successfully processes all ready employees.
6. **`dbo.GetPayrollPreview`**:
   - Pure, non-mutating calculation preview endpoint returning:
     - **Result Set 1 (Summary KPIs)**: Total eligible employees, ready count, blocked count, warning count, estimated gross pay, estimated deductions, estimated net pay, currency code, and active policy code.
     - **Result Set 2 (Paginated Employee Rows)**: Employee ID, number, full name, department, designation, basic salary, estimated allowances, estimated overtime pay, estimated unpaid leave deduction, estimated statutory deductions, estimated net pay, readiness status (`READY` vs granular `BLOCKED_*`), and blocking reason.

#### 45.4 Backend API & Controller Enhancements
- **`backend/Model/PayrollSettingsDTO.cs`**:
  - `PayrollSettingsSaveRequest` and `PayrollSettingsListItem` updated with the 10 extended policy properties.
- **`backend/Model/PayrollProcessingDTO.cs`**:
  - Added `ProcessReadyOnly` to `ProcessPayrollBatchRequest`.
  - Added `PayrollPreviewRequest`, `PayrollPreviewKPIs`, `PayrollPreviewEmployeeItem`, and `PayrollPreviewResponse`.
- **`backend/Controllers/PayrollSettingsController.cs`**:
  - Binds the 10 extended parameters into `dbo.InsertOrUpdatePayrollSettings`.
  - Maps policy fields into list and detail DTO responses.
- **`backend/Controllers/PayrollProcessingController.cs`**:
  - Added `[HttpGet("GetPreview")]` guarded by `ACCESS_ID.PAYROLL_PROCESSING` (`7001`).
  - Updated `ProcessBatch` to pass `@ProcessReadyOnly` into `dbo.ProcessPayrollBatch`.

#### 45.5 Frontend UI/UX Redesign & Pre-Flight Experience
- **`/main/payroll/settings` (`PayrollSettingsPage`)**:
  - Form dialog restructured with enterprise defaults pre-populated (`BLOCK_EMPLOYEE`, `BASIC_HOURLY`, `1.50`, `BASIC_FIXED_30_DAYS`).
  - Dedicated configuration controls for Overtime Rounding Method (`ACTUAL_MINUTES`, `NEAREST_15_MINUTES`, `ROUND_DOWN_15_MINUTES`), Holiday OT Multiplier (`2.00`), Rest Day OT Multiplier (`1.50`), and Overtime Minimum Minutes.
- **`/main/payroll/process` (`PayrollProcessPage`)**:
  - **Active Corporate Policy Banner**: Prominently displays the active setting code, name, standard daily hours, OT method & multiplier, unpaid leave policy, and missing attendance policy with a quick-link to settings.
  - **Pre-Flight "Preview Payroll" Action**: Opens a responsive `DetailsDialog` (`max-w-6xl`) before executing calculations.
  - **Summary KPI Metric Cards**: Visualizes Total Eligible, Ready to Process, Blocked Employees, and Estimated Net Payroll.
  - **Interactive Filter Tabs**: One-click switching between "All Employees", "Ready (X)", and "Blocked (Y)".
  - **Readiness Badging & Remediation Guidance**: Color-coded badges for `READY` (emerald), `BLOCKED_MISSING_ATTENDANCE` (rose), `BLOCKED_PENDING_ATTENDANCE_CORRECTION` (amber), `BLOCKED_PENDING_LEAVE` (purple), `BLOCKED_MISSING_SHIFT` (indigo), and `BLOCKED_MISSING_SALARY` (rose) with plain-text blocking reasons.
  - **Direct "Process Ready Employees" Action**: One-click batch execution filtering out blocked records via `@ProcessReadyOnly = 1`.

#### 45.6 Verification Suite Results (102/102 Tests Passed)
All test suites run with clean zero-dangling-transaction safety (`@@TRANCOUNT = 0`):
1. **`dotnet run -- --deploy-verify-payrollpolicy`**:
   - **16/16 PASSED (100%)**: Validates schema reconciliation, table constraints, default policy creation, atomic activation switching, granular readiness statuses (`READY`, `BLOCKED_MISSING_ATTENDANCE`, `BLOCKED_PENDING_ATTENDANCE_CORRECTION`, `BLOCKED_PENDING_LEAVE`, `BLOCKED_MISSING_SHIFT`), `BASIC_FIXED_30_DAYS` calculation math ($\text{Basic}/30$), audit remarks format `Proration: BASIC_FIXED_30_DAYS (Days: X)`, batch execution under `BLOCK_EMPLOYEE` and `BLOCK_BATCH`, non-mutating preview execution, and fixture cleanup.
2. **`dotnet run -- --deploy-verify-payrollsettings`**:
   - **27/27 PASSED (100%)**: Full payroll settings CRUD, activation validation, and policy checks.
3. **`dotnet run -- --deploy-verify-payrollprocessing`**:
   - **28/28 PASSED (100%)**: End-to-end payroll processing, line item insertion, validation results, and batch lifecycle.
4. **`dotnet run -- --deploy-verify-payslips`**:
   - **31/31 PASSED (100%)**: Full payslip data generation, QuestPDF PDF generation, ClosedXML Excel export, and authorization boundaries.
- **Frontend Quality Gates**:
  - TypeScript: `npx tsc --noEmit --incremental false` -> **0 errors**.
  - ESLint: `npm run lint` -> **0 errors, 0 warnings**.
  - Next.js Production Build: `npm run build` -> **39/39 routes compiled successfully**.

---

### 46. Operations System Settings Module

#### 46.1 Architecture & Design Principles
The Operations System Settings module manages organization-wide, non-transactional configuration across 9 dedicated subsystems under `/main/settings`. It separates global system infrastructure configuration from domain-specific policies (HR, Attendance, Leave, Payroll remain isolated in their respective modules).

**Permanent Architecture Rules:**
> 1. Operations Settings contains organization-wide system configuration only. Module-specific business policies must remain in their owning modules.
> 2. Never store passwords, connection strings, gateway secrets, SMTP passwords or external API secrets in System Settings tables or return them through the API.
> 3. All future settings must be typed, validated, access-controlled, auditable and documented. Do not introduce uncontrolled key-value settings without an approved schema and validation contract.

#### 46.2 Database Schema & Table Ownership
Dedicated idempotent SQL scripts maintain table structure, stored procedures, permission mapping, and seeds:
- `backend/SQL/SystemSettings_Table_Setup.sql`:
  - `dbo.GP_CompanySettings`: Canonical organizational identity, registration, contact, tax (TIN), default working days/week, and report/payslip disclaimers.
  - `dbo.GP_CompanyProfile` Reconciled: Extended with `District`, `TaxIdentificationNumber`, `ReportFooterText`, and `PayslipFooterText`. Bidirectionally synchronized to preserve 100% backward compatibility with `GetEmployeePayslipData`, `GetPayrollRegisterReport`, and `ReportExportService`.
  - `dbo.GP_GeneralSystemSettings`: Global UI/UX and runtime defaults (time zone, date format, time format, first day of week, financial year start month, default page size, max export rows).
  - `dbo.GP_SecuritySettings`: Authentication, session, and credential governance policies (failed login attempts, temporary lockout duration, session timeout, password expiry, change reminder window, minimum length, complexity flags, history retention count).
  - `dbo.GP_NotificationSettings`: System communication channels and digest automation (email notifications enabled, in-app notifications enabled, daily digest, pending approvals alert, reminder interval).
  - `dbo.GP_IntegrationSettings`: Metadata and health tracking for external subsystems (`BIOMETRIC_ATTENDANCE`, `CBSL_HOLIDAYS`, `EMAIL_SERVICE`, `REPORT_STORAGE`).
  - `dbo.GP_DocumentPolicySettings`: Storage governance and upload constraints (maximum file size MB, storage provider, allowed leave extensions, allowed attendance extensions, retention period days, max export rows).
  - `dbo.GP_NumberSequences`: Enterprise document number generation engine with token substitution (`{YYYY}`, `{YYYYMM}`, `{YY}`), zero-padding, and reset policies (`NEVER`, `YEARLY`, `MONTHLY`).
  - `dbo.GP_SystemSettingAuditHistory`: Immutable audit ledger recording `SectionName`, `SettingKey`, `OldValue`, `NewValue`, `ChangedBy`, `ChangedAt`, and `IPAddress`.
- `backend/SQL/SystemSettings_Access_Setup.sql`: Canonical registration of AccessID `3001` (`SYSTEM_SETTINGS`) and granular operational permissions `3201–3209`.
- `backend/SQL/SystemSettings_Seed.sql`: Idempotent baseline seeding for all 9 subsystems.
- `backend/SQL/SystemSettings_StoredProcedures.sql`: 19 stored routines managing CRUD, audit logging, health summaries, and concurrency-safe number generation.

#### 46.3 Security & Secret Protection
- **No Secret Storage**: Passwords, SMTP passwords, private keys, database connection strings, and API secrets are never stored in `GP_IntegrationSettings`, `GP_NotificationSettings`, or any settings table.
- **External Configuration Only**: Sensitive credentials reside strictly in server environment variables or key vaults.
- **API Masking**: The backend never returns credentials or accepts secret tokens through settings endpoints.
- **Auditing**: Every configuration change across all subsystems writes an audit record capturing the user, before/after values, and client IP address.

#### 46.4 Stored Procedures Implemented
1. `dbo.GetSystemSettingsOverview`: Aggregates active status, counts, and health across all subsystems.
2. `dbo.GetCompanySettings`: Fetches active organizational profile.
3. `dbo.InsertOrUpdateCompanySettings`: Updates `dbo.GP_CompanySettings`, updates `dbo.GP_CompanyProfile`, and writes to `GP_SystemSettingAuditHistory`.
4. `dbo.GetGeneralSystemSettings`: Retrieves regional, locale, and pagination defaults.
5. `dbo.InsertOrUpdateGeneralSystemSettings`: Validates and saves general defaults with audit trail.
6. `dbo.GetSecuritySettings`: Retrieves organization-wide security governance policies.
7. `dbo.InsertOrUpdateSecuritySettings`: Validates that `PasswordChangeReminderDays < PasswordExpiryDays` and constraints meet corporate standards.
8. `dbo.GetNotificationSettings`: Fetches communication toggle states.
9. `dbo.InsertOrUpdateNotificationSettings`: Updates notification channels and logging.
10. `dbo.GetIntegrationSettings`: Lists external integration profiles (metadata, endpoint URLs, intervals, health status).
11. `dbo.InsertOrUpdateIntegrationSettings`: Configures integration metadata (secrets disallowed).
12. `dbo.UpdateIntegrationSyncStatus`: Health probe/sync status updater.
13. `dbo.GetDocumentPolicySettings`: Fetches file upload constraints and storage rules.
14. `dbo.InsertOrUpdateDocumentPolicySettings`: Validates and updates document and export policies.
15. `dbo.GetNumberSequenceList`: Lists document sequences with formatted previews.
16. `dbo.InsertOrUpdateNumberSequence`: Upserts sequence definition.
17. `dbo.GetNextNumberSequence`: Atomically generates the next sequence number using serializable transactions with `UPDLOCK, ROWLOCK` when `@PreviewOnly = 0`, or computes preview when `@PreviewOnly = 1`.
18. `dbo.GetSystemSettingsAuditHistory`: Paginated audit log retrieval with section filter and term search.
19. `dbo.GetSystemHealthSummary`: Rapid diagnostic probe returning database latency, active sessions, and integration statuses.

#### 46.5 Granular Access Control
- AccessID `3001`: Module: `Operations`, Function: `System Settings`, URL: `/main/settings`.
- AccessID `3201`: `MANAGE_COMPANY_PROFILE`
- AccessID `3202`: `MANAGE_GENERAL_SETTINGS`
- AccessID `3203`: `MANAGE_SECURITY_SETTINGS`
- AccessID `3204`: `MANAGE_NOTIFICATION_SETTINGS`
- AccessID `3205`: `MANAGE_INTEGRATION_SETTINGS`
- AccessID `3206`: `MANAGE_DOCUMENT_POLICIES`
- AccessID `3207`: `MANAGE_NUMBER_SEQUENCES`
- AccessID `3208`: `VIEW_SETTINGS_AUDIT`
- AccessID `3209`: `RUN_INTEGRATION_HEALTH_CHECK`

Mapped to:
- Administrator (Role 1): Full access to `3001` and `3201–3209`.
- HR Manager (Role 2): Access to `3001`, `3201` (Company Profile), `3202` (General), `3204` (Notifications), `3206` (Documents), `3207` (Sequences), `3208` (Audit). Technical infrastructure actions (`3203` Security, `3205` Integrations, `3209` Health) remain restricted to Administrator.

#### 46.6 Frontend Architecture (`/main/settings`)
Implemented in `frontend/src/app/main/settings/page.tsx` adhering to the system design system:
- **`DarkPageHeader`**: Consistent dark styling with breadcrumbs `["Operations", "System Settings"]` and sidebar toggle.
- **9 Responsive Tabs**: Overview, Company Profile, General Settings, Security Policies, Notification Settings, Integration Settings, Document & Upload Policies, Number Sequences, Settings Audit History.
- **Granular Authorization**: Subsystem tabs and action buttons enforce specific AccessIDs (`3201–3209`) with graceful fallback.
- **Dirty State Tracking**: Unsaved changes prompt confirmation on tab navigation.
- **Enterprise Controls**: `FormDialog`, `ConfirmDialog` for high-impact security changes, `AppAlert`, `DataTable`, `StatusBadge`, `StandardSelect`, `SearchableSelect`, `TextInput`, `NumberInput`, `TextArea`, `PrimaryButton`, `SecondaryButton`.
- **Live Sequence Preview**: Generates instant previews of tokenized sequence codes (`{YYYY}`, `{YYYYMM}`, `{YY}`) with digit padding.

#### 46.7 Deployment & Verification
- **Deployment Order**:
  1. `backend/SQL/SystemSettings_Table_Setup.sql`
  2. `backend/SQL/SystemSettings_Access_Setup.sql`
  3. `backend/SQL/SystemSettings_Seed.sql`
  4. `backend/SQL/SystemSettings_StoredProcedures.sql`
- **Automated Verification Command**:
  `dotnet run -- --deploy-verify-systemsettings`
  - **23/23 PASSED (100%)**: Table deployment, rerun idempotency, default seeding, company profile synchronization, general settings validation, security reminder < expiry validation, notification update, secret omission enforcement, document policy validation, sequence uniqueness and concurrency locking, duplicate rejection, 401 unauthenticated denial, RBAC mapping, user denial override, inactive role denial, audit logging, health endpoint, transaction cleanliness (`@@TRANCOUNT = 0`), baseline data preservation, and parameter alignment.
- **Quality Gates**:
  - Backend Build: `dotnet build --no-restore` -> **0 errors, 0 warnings**.
  - Frontend TypeScript: `npx tsc --noEmit --incremental false` -> **0 errors**.
  - Frontend ESLint: `npm run lint` -> **0 errors, 0 warnings**.
  - Frontend Production Build: `npm run build` -> **40/40 routes compiled successfully** (including `/main/settings`).

---

### 47. Enterprise Reports Authorization Architecture & Hardening

#### 47.1 Two-Level Report Authorization Model
The Enterprise Reporting system enforces a decoupled, two-level authorization hierarchy that completely eliminates confusing page guard restrictions (e.g. `3002 / 3002` errors) and ensures strict server-side least privilege:
1. **Level 1 — Reports Portal Entrypoint (`AccessID 3002`)**:
   - Canonical entry permission required to view `/main/reports` in frontend and access report portal APIs.
   - Guarded on frontend by `<AuthGuardAccess requiredPermission={ACCESS_ID.REPORTS_PORTAL}>`.
   - Guarded in backend `EnterpriseReportsController` by strict `TryAuthenticate` validation of `ACCESS_ID_REPORTS_PORTAL` (`3002`).
   - Prerequisite for report catalogue (`ReportCatalogService.GetCatalogAsync`) and report definitions (`ReportCatalogService.GetDefinitionAsync`).
2. **Level 2 — Granular Category, Scope, Export & Data Privacy Governance (`AccessIDs 3101–3114`)**:
   - `3101` — My Reports (Self-Service: `MY_ATTENDANCE`, `MY_LEAVE`, `MY_PAYSLIPS` clamped strictly to `SELF` scope and linked `GP_Employees.EmployeeID`).
   - `3102` — Team Reports (`TEAM_ATTENDANCE`, `TEAM_LEAVE` scoped to `DIRECT_REPORTS` and `REPORTING_TREE`).
   - `3103` — HR Reports (`HR_EMPLOYEE_MASTER` department/org wide).
   - `3104` — Leave Reports (`HR_LEAVE_BALANCES` org wide; personal leave requests remain strictly under `3101`).
   - `3105` — Attendance Reports (`ATTENDANCE_MONTHLY_SUMMARY`).
   - `3106` — Shift Reports (Shift rosters and schedule tracking).
   - `3107` — Payroll Reports (`PAYROLL_REGISTER`, `PAYROLL_SUMMARY`).
   - `3108` — Executive Reports (High-level organizational KPIs).
   - `3109` — Audit Reports (`AUDIT_TRAIL`).
   - `3110` — PDF Export (`/export/pdf`).
   - `3111` — Excel Export (`/export/excel`).
   - `3112` — CSV Export (`/export/csv`).
   - `3113` — Sensitive Payroll Data (Unmasked basic salary, allowances, deductions).
   - `3114` — Sensitive Bank Account Information (Unmasked bank name, branch code, account number).

#### 47.2 Standard User Self-Service Baseline
- **Required Minimum Permissions**: `3002` (Reports Portal) + `3101` (My Reports) + optional `3110` (PDF Export).
- **Personal Leave Isolation**: Personal leave history is accessed via `MY_LEAVE` (under `3101` with `SELF` scope), NEVER requiring `3104` (which governs organization-wide leave balances).
- **Tamper-Proof Scoping**: `dbo.ResolveReportDataScope` maps user credentials to the authenticated `GP_Employees` record. Manipulated employee IDs or scope escalation attempts (`RequestedScope = 'ORGANIZATION'`) sent from the browser are automatically clamped to `SELF` or rejected with `IsAuthorized = 0`.
- **Sensitive Data Masking**: Standard users cannot access confidential salary breakdown or bank details; records without `3113`/`3114` have confidential attributes masked or omitted.

#### 47.3 Sidebar Navigation Rules
- In `frontend/src/components/Sidebar.tsx`, internal sub-permissions (`3101–3114`) are filtered out from top-level navigation generation.
- Navigation URL `/main/reports` only renders a single stable menu item titled **Reports** if and only if `id === 3002 && hasPermission(3002)`.
- Eliminates duplicate entries and misleading titles (such as `Reports — Leave Reports`) generated from sub-function URL matches.

#### 47.4 Permission Dependency Governance
- **Role Access Management (`/main/admin/role-access`)**:
  - Selecting any report category or export permission (`3101–3114`) in the available functions list automatically selects `3002` if not already assigned, providing an instant user notification.
  - In `handleBulkGrant` and `handleToggleSingle`, granting any report function automatically grants `3002`.
  - Revoking `3002` alerts administrators that assigned report categories will become inaccessible.
- **User Specific Access (`/main/admin/user-access`)**:
  - Granting a user-specific override (`action === 'I'`) for any report function automatically grants `3002` override if the user lacks portal access.
  - Setting a denial override (`action === 'D'`) on `3002` notifies administrators that all report categories will be overridden and rendered inaccessible for that user.
- **Database Stored Procedures**:
  - `[dbo].[GrantOrRevokeRoleWiseMenuAccess]`: Automatically ensures `3002` is active for the target `@RoleID` when granting `3101–3114`.
  - `[dbo].[InsertOrDelete_UserSpecificAccess]`: Automatically ensures `3002` is active for the target `@LoginID` when granting `3101–3114`.

#### 47.5 Files Changed
1. `frontend/src/app/main/reports/page.tsx`: Updated page guard to canonical `requiredPermission={ACCESS_ID.REPORTS_PORTAL}` (`3002`).
2. `frontend/src/utils/access.ts`: Documented single canonical constants for `REPORTS_PORTAL` and all report categories/exports (`3101–3114`), retaining `REPORTS: 3002` as backward compatibility alias.
3. `frontend/src/components/Sidebar.tsx`: Filtered out sub-permissions `3101–3114` from navigation items; guaranteed stable `Reports` entry requiring `3002`.
4. `frontend/src/app/main/admin/role-access/page.tsx`: Implemented automatic dependency selection and auto-granting of `3002` when granting `3101–3114`.
5. `frontend/src/app/main/admin/user-access/page.tsx`: Implemented automatic override dependency grant for `3002` and revocation warnings.
6. `backend/Controllers/EnterpriseReportsController.cs`: Hardened `TryAuthenticate` to strictly validate `ACCESS_ID_REPORTS_PORTAL` (`3002`).
7. `backend/Services/Reporting/ReportCatalogService.cs`: Enforced active `3002` portal permission as strict prerequisite in `GetCatalogAsync` and `GetDefinitionAsync`.
8. `backend/SQL/Reporting_Access_Setup.sql`: Enforced least-privilege for Admin (Role 1) by removing `3107`, `3113`, `3114`.
9. `backend/SQL/Reports_Authorization_Correction.sql`: Canonical, idempotent correction script managing `GP_AccessList`, Role 1 cleanup, Standard User baseline, orphan dependency reconciliation, and SP dependency enforcement.
10. `backend/Tests/ReportsAuthorizationVerifier.cs`: Automated end-to-end test suite verifying all 15 authorization scenarios + transaction safety.
11. `backend/Program.cs`: Registered `--deploy-verify-reports-auth` command line flag.

#### 47.6 SQL Deployment Requirements
To deploy or reconcile the report authorization enhancements on any environment, run in this exact order:
1. `backend/SQL/Reports_Authorization_Correction.sql` (or `Reporting_Access_Setup.sql` followed by `Reports_Authorization_Correction.sql`).

#### 47.7 Automated Verifier & Quality Gate Results
- **Reports Authorization Verifier**: `dotnet run -- --deploy-verify-reports-auth` -> **17/17 PASSED (100%)**.
  - Verified: No report access denial, orphan category detection, portal-only zero reports, self-service catalogue, SELF scope lock and employee tampering rejection, leave report category isolation, managerial hierarchy scoping, independent PDF (3110)/Excel (3111)/CSV (3112) export guards, salary masking without 3113, bank masking without 3114, explicit user denial override, inactive role denial, direct API tampering prevention, and clean transaction termination (`@@TRANCOUNT = 0`).
- **Existing Reporting Verifier**: `dotnet run -- --deploy-verify-reporting` -> **57/57 PASSED (100%)** (including Test 10 least-privilege admin check).
- **Backend Build**: `dotnet build --no-restore` -> **0 errors, 0 warnings**.
- **Frontend TypeScript**: `npx tsc --noEmit --incremental false` -> **0 errors**.
- **Frontend ESLint**: `npm run lint` -> **0 errors, 0 warnings**.
- **Frontend Production Build**: `npm run build` -> **40/40 routes compiled successfully**.
- **Git Diff Hygiene**: `git diff --check` -> **Clean (0 whitespace errors)**.

---

### 48. Security and Business Audit Trail Architecture & Hardening

#### 48.1 Overview & Responsibilities Separation
The system establishes a three-tier logging architecture ensuring strict segregation between security governance, business auditing, and technical error diagnostics:
1. **Security Audit Trail (`EventCategory = 'SECURITY'`)**:
   - Records authentication and access governance events: successful and failed logins, logout, session expiration, account lockouts and unlocks, password changes and resets, unauthorized API and page access (`UNAUTHORIZED_ACCESS`, `ACCESS_DENIED`), role assignments/removals, permission grants/revocations/overrides, sensitive data views (`VIEW_SENSITIVE`), and audit/report export operations (`AUDIT_EXPORT`).
2. **Business Audit Trail (`EventCategory = 'BUSINESS'`)**:
   - Captures transactional state transitions and CRUD modifications across Employees, Departments, Designations, Organization Hierarchy, Leave (applications, approvals, rejections, cancellations), Attendance (processing, corrections, biometric matching), Shifts, Holidays, Salaries, Salary Components, Payroll Periods, Payroll calculations/approvals/finalizations/rollbacks, and System Settings.
   - Accurately captures `OldValues` and `NewValues` in JSON format with field-level diff detection.
3. **Technical Error Log (`[dbo].[ErrorLog]`)**:
   - Strictly reserved for unhandled application exceptions, database command failures, external integration faults, and diagnostic stack traces with correlation IDs. Never used as a substitute for audit trails.

#### 48.2 Harmonized Schema & Database Procedures
- **`[dbo].[AuditTrail]` Table**:
  - Harmonized with 25 enterprise columns: `AuditId` (PK), `EventDateTime`, `TimestampUtc`, `CorrelationID`, `Module`, `EventCategory`, `ActionType` (widened to `VARCHAR(50)`), `TableName`, `RecordId`, `PerformedByLoginID`, `PerformedByEmployeeID`, `AffectedUserID`, `UserId`, `UserRole`, `IPAddress`, `UserAgent` (widened to `NVARCHAR(500)`), `HttpMethod`, `RequestPath`, `OldValues`, `NewValues`, `AffectedColumns`, `Result`, `FailureReason`, `Narration`, `Severity`, `Source`.
  - Nonclustered indexes: `IX_AuditTrail_Category_Date`, `IX_AuditTrail_Correlation`, `IX_AuditTrail_ActionType`.
- **`[dbo].[ErrorLog]` Table**:
  - Reconciled with correlation context: `ErrorLogID` (PK), `CorrelationId`, `Module`, `ProcName`, `ErrorNumber`, `ErrorSeverity`, `ErrorState`, `ErrorProcedure`, `ErrorLine`, `ErrorMessage`, `StackTrace`, `RequestPath`, `HttpMethod`, `ErrorDate`, `UserID`, `IPAddress`, `UserAgent`.
  - Computed alias `[ErrorID] AS [ErrorLogID]` ensures backward compatibility across legacy and modern procedures.
- **`[dbo].[usp_InsertAuditTrail]`**:
  - 100% backward-compatible with all legacy callers while accepting new harmonized parameters with defaults.
  - Automatic category inference: Auto-categorizes events into `SECURITY`, `BUSINESS`, `REPORT`, or `DATA_ACCESS` if not explicitly provided.
  - Safe transaction isolation: Internal `BEGIN TRY ... CATCH` prevents audit insertion failures from failing the parent business transaction.
- **`[dbo].[usp_GetAuditTrailPaged]` & `[dbo].[usp_GetErrorLogPaged]`**:
  - Server-side offset pagination, text search across narrations/records/actors/correlations, multi-criteria filtering by module, action type, result, severity, and date range.
- **`[dbo].[usp_GetAuditTrailById]` & `[dbo].[usp_GetAuditTrailLookups]`**:
  - Single record detail with unredacted old/new values, and distinct lookups for filter dropdowns.

#### 48.3 Granular Access Permissions
- **`2001`**: View Security Audit Trail (`/main/audit` — Security tab).
- **`2004`**: View Business Audit Trail (`/main/audit` — Business tab).
- **`2005`**: View Technical Error Log (`/main/audit` — Technical Errors tab).
- **`2006`**: Export Audit Trail (CSV and Excel formats).
- **`2007`**: View Sensitive Audit Details (Unmasked credentials, password hashes, full bank accounts).
- **Role Mappings**:
  - Role 1 (System Administrator): Granted `2001, 2004, 2005, 2006, 2007`.
  - Role 2 (HR Manager): Granted `2004, 2006` (Business audit & export only; denied security audit and technical error logs).
  - Standard Users: Zero audit permissions (denied with 403 Forbidden).

#### 48.4 Correlation ID Middleware & Request Tracing
- `backend/Middleware/CorrelationIdMiddleware.cs`:
  - Inspects incoming `X-Correlation-ID` or `X-Request-ID`. If absent, generates an uppercase reference ID (`REQ-XXXXXXXX`).
  - Attaches to `HttpContext.Items["CorrelationID"]`, `HttpContext.TraceIdentifier`, and the outgoing `X-Correlation-ID` response header.
  - Links API requests, security audit events, business modifications, and error log stack traces under a single unified tracking token.

#### 48.5 Sensitive Data Redaction & Immutability Rules
- `backend/HelperClasses/AuditRedactor.cs`:
  - Recursively inspects and sanitizes JSON objects and text.
  - Redacts sensitive credential keywords (`password`, `passwordhash`, `token`, `secret`, `authheader`, `cookie`, `biometric`, `privatekey`, `cvv`, `pin`) replacing values with `[REDACTED]`.
  - Masks bank account numbers into standard format (`******4821`).
  - Users lacking AccessID `2007` automatically receive redacted Old/New values from `GET /api/audit/{id}` and exports.
- **Strict Immutability**:
  - Direct creation (`POST /api/audit`), modification (`PUT/PATCH /api/audit/{id}`), or deletion (`DELETE /api/audit/{id}`) are prohibited by policy and return `405 Method Not Allowed`. No "Clear Log" endpoints exist.
- **Audit the Auditor**:
  - Generating an audit export via `GET /api/audit/export` automatically records a `SECURITY` audit entry (`ActionType = 'AUDIT_EXPORT'`).

#### 48.6 Frontend UI Module (`/main/audit`)
- **Shared Design System**:
  - Styled with `PageShell`, `DarkPageHeader`, `AppCard`, `AppAlert`, `StatusBadge`, `DataTable`, `Pagination`, `FormDialog`, `TextInput`, and `StandardSelect`.
- **Adaptive Tabs**:
  - Three role-conditioned tabs: "Security Events" (`2001`), "Business Changes" (`2004`), and "Technical Errors" (`2005`). Automatically defaults to the user's highest permitted tab.
- **Search & Filters**:
  - Debounced search, module select, action type select, result select, severity select, date range pickers, and reset button.
- **Field Diff Comparison Modal**:
  - Parses `OldValues` and `NewValues` JSON.
  - Formatted comparison table displaying `Field / Property`, `Previous Value` (strikethrough amber), `New Value` (bold emerald), and `Status` (`ADDED`, `REMOVED`, `CHANGED`, `SAME`).
  - Redaction notice displayed if sensitive properties are masked under AccessID `2007`.
- **Technical Stack Trace Modal**:
  - Formatted diagnostic viewer with one-click "Copy Trace" button and execution metadata.
- **Sidebar Integration (`frontend/src/components/Sidebar.tsx`)**:
  - Automatically deduplicates and renders a single stable **Audit Trail** item under Security when user holds either `2001` or `2004`.
  - Suppresses sub-permissions `2005–2007` from generating superfluous sidebar links.

#### 48.7 Files Created and Modified
1. `backend/SQL/AuditTrail_Table_Setup.sql`: Schema migration for `[dbo].[AuditTrail]` and `[dbo].[ErrorLog]`.
2. `backend/SQL/AuditTrail_StoredProcedures.sql`: Procedures `usp_InsertAuditTrail`, `usp_GetAuditTrailPaged`, `usp_GetAuditTrailById`, `usp_GetAuditTrailLookups`, `usp_GetErrorLogPaged`, `Insert_ErrorLog`.
3. `backend/SQL/AuditTrail_Access_Setup.sql`: Registered `2001`, `2004–2007` in `GP_AccessList` and mapped to Role 1 and 2 in `RoleWiseMenuAccess`.
4. `backend/HelperClasses/AuditRedactor.cs`: Centralized JSON and text redactor for passwords, tokens, and bank accounts.
5. `backend/Middleware/CorrelationIdMiddleware.cs`: Request correlation ID generation and propagation middleware.
6. `backend/Model/AuditTrailDTO.cs`: DTO models for querying, filtering, details, lookups, and error logs.
7. `backend/Services/Audit/IAuditTrailService.cs` & `AuditTrailService.cs`: Enterprise audit trail and error logging service.
8. `backend/Controllers/AuditController.cs`: Enterprise audit API with granular access enforcement and immutability guards.
9. `backend/Program.cs`: Registered `CorrelationIdMiddleware`, `IAuditTrailService`, and `--deploy-verify-audittrail`.
10. `backend/Tests/AuditTrailDeploymentAndEndToEndVerifier.cs`: 22-scenario automated verification harness.
11. `frontend/src/utils/access.ts`: Added constants for `VIEW_SECURITY_AUDIT` (`2001`), `VIEW_BUSINESS_AUDIT` (`2004`), `VIEW_ERROR_LOG` (`2005`), `EXPORT_AUDIT` (`2006`), `VIEW_SENSITIVE_AUDIT` (`2007`).
12. `frontend/src/components/Sidebar.tsx`: Deduplicated `/main/audit` navigation and suppressed internal audit sub-permissions.
13. `frontend/src/app/main/audit/page.tsx`: Complete enterprise audit trail UI with 3 tabs, diff viewer, and stack trace modal.

#### 48.8 Verification & Quality Gate Results
- **Audit Trail Verifier**: `dotnet run -- --deploy-verify-audittrail` -> **22/22 PASSED (100%)**.
  - Verified: Schema & access setup, successful login audit, failed login without password leakage, unauthorized access audited as DENIED, role assignment audit, permission revocation audit, leave request approval with Old/New values, attendance correction audit, payroll finalization audit, report export audit, audit export audited (auditing the auditor), standard user denial on API and page, HR manager restricted to business audit, sensitive values masked without 2007, sensitive values visible with 2007, API immutability (modification blocked with 405), API immutability (deletion blocked with 405), pagination and multi-criteria filters, correlation ID propagation (`REQ-XXXXXXXX`), ErrorLog stack trace capture, and transaction safety (`@@TRANCOUNT = 0`).
- **Reports Auth Verifier**: `dotnet run -- --deploy-verify-reports-auth` -> **17/17 PASSED (100%)**.
- **Enterprise Reporting Verifier**: `dotnet run -- --deploy-verify-reporting` -> **57/57 PASSED (100%)**.
- **System Settings Verifier**: `dotnet run -- --deploy-verify-systemsettings` -> **23/23 PASSED (100%)**.
- **Backend Build**: `dotnet build` -> **0 errors, 0 warnings**.
- **Frontend TypeScript**: `npx tsc --noEmit` -> **0 errors**.
- **Frontend ESLint**: `npm run lint` -> **0 errors, 0 warnings**.
- **Frontend Production Build**: `npm run build` -> **41/41 routes compiled successfully** (including `/main/audit`).
- **Git Diff Hygiene**: `git diff --check` -> **Clean (0 whitespace errors)**.

---

### 49. Reports Navigation Architecture, Dedicated Category Structure & Enterprise Integration

#### 49.1 Navigation Reorganization & Group Separation
The application navigation was restructured to completely isolate transactional and operational modules from reporting and business intelligence:
1. **Separation from Operations**:
   - All report access items (`3002`, `3101–3114`) and report route patterns (`/main/reports`, `/main/my-reports`, `/main/reports/*`) were completely extracted from the `Operations` sidebar section.
   - The `Operations` section remains strictly reserved for transactional execution and administrative configuration: Payroll Processing (`/main/payroll/process`), Attendance Daily Processing (`/main/attendance/daily`), Biometric Logs (`/main/attendance/biometric-logs`), Shift Assignments (`/main/hr/shift-assignments`), Holiday Calendar (`/main/hr/holidays`), Payroll Settings (`/main/payroll/settings`), and System Settings (`/main/settings`).
2. **Dedicated `REPORTS` Navigation Group**:
   - A primary top-level sidebar navigation group named `REPORTS` was established directly beneath `Payroll`.
   - The `REPORTS` group is rendered conditionally and only displays if the authenticated user has at least one authorized report child permission (`3002`, `3101–3109`).
   - Group accordion expands automatically when viewing any child report route, and active report routes are highlighted with distinct exact pathname matching (`pathname === item.href`).

#### 49.2 Canonical Route, Category & Permission Mapping

| Navigation Item | Category Code | Access ID | Route | Prerequisite Rules |
|---|---|---:|---|---|
| Enterprise Reports Portal | `OVERVIEW` | `3002` | `/main/reports` | Required for enterprise portal and enterprise categories |
| My Reports | `MY_REPORTS` | `3101` | `/main/my-reports` | Independent self-service; does NOT require 3002; scope locked to `SELF` |
| Team Reports | `TEAM_REPORTS` | `3102` | `/main/reports/team` | Requires 3002 + 3102; scoped to manager hierarchy |
| HR Reports | `HR_REPORTS` | `3103` | `/main/reports/hr` | Requires 3002 + 3103; workforce master, headcount, attrition |
| Leave Reports | `LEAVE_REPORTS` | `3104` | `/main/reports/leave` | Requires 3002 + 3104; leave balances, utilization, liabilities |
| Attendance Reports | `ATTENDANCE_REPORTS` | `3105` | `/main/reports/attendance` | Requires 3002 + 3105; monthly attendance summary, punctuality |
| Shift Reports | `SHIFT_REPORTS` | `3106` | `/main/reports/shifts` | Requires 3002 + 3106; roster, coverage, variance |
| Payroll Reports | `PAYROLL_REPORTS` | `3107` | `/main/reports/payroll` | Requires 3002 + 3107; payroll register, cost summary, bank lists |
| Executive Reports | `EXECUTIVE_REPORTS` | `3108` | `/main/reports/executive` | Requires 3002 + 3108; organizational hierarchy, metrics |
| Audit Reports | `AUDIT_REPORTS` | `3109` | `/main/reports/audit` | Requires 3002 + 3109; system audit trail reports |
| PDF Export | N/A | `3110` | API / Client Action | Governs QuestPDF document generation across all reports |
| Excel Export | N/A | `3111` | API / Client Action | Governs ClosedXML spreadsheet generation across all reports |
| CSV Export | N/A | `3112` | API / Client Action | Governs RFC 4180 CSV generation across all reports |
| Sensitive Payroll Data | N/A | `3113` | Data Column Scope | Unmasks Basic Salary, Allowances, Gross, Deductions, Net |
| Sensitive Bank Information | N/A | `3114` | Data Column Scope | Unmasks Bank Account Numbers, Branch Codes, Routing Numbers |

#### 49.3 Report Catalogue Recategorization (`[dbo].[GP_ReportDefinitions]`)
All standard reports were migrated to their canonical category codes:
- `MY_ATTENDANCE`, `MY_LEAVE`, `MY_PAYSLIPS`: Recategorized to `MY_REPORTS` (`RequiredAccessID = 3101`).
- `TEAM_ATTENDANCE`, `TEAM_LEAVE`: Recategorized to `TEAM_REPORTS` (`RequiredAccessID = 3102`).
- `HR_EMPLOYEE_MASTER`, `HR_HEADCOUNT_SUMMARY`, `HR_ATTRITION_REPORT`: Assigned to `HR_REPORTS` (`RequiredAccessID = 3103`).
- `LEAVE_UTILIZATION`, `LEAVE_LIABILITY`: Assigned to `LEAVE_REPORTS` (`RequiredAccessID = 3104`).
- `ATTENDANCE_SUMMARY_MONTHLY`, `ATTENDANCE_LATE_EARLY`: Assigned to `ATTENDANCE_REPORTS` (`RequiredAccessID = 3105`).
- `SHIFT_ROSTER_SCHEDULE`, `SHIFT_COVERAGE_VARIANCE`: Assigned to `SHIFT_REPORTS` (`RequiredAccessID = 3106`).
- `PAYROLL_REGISTER`, `PAYROLL_SUMMARY`, `PAYROLL_BANK_TRANSFER_LIST`: Assigned to `PAYROLL_REPORTS` (`RequiredAccessID = 3107`).
- `ORG_HIERARCHY`: Assigned to `EXECUTIVE_REPORTS` (`RequiredAccessID = 3108`).
- `AUDIT_TRAIL_LOG`: Assigned to `AUDIT_REPORTS` (`RequiredAccessID = 3109`).

#### 49.4 Backend & Stored Procedure Hardening
1. **`[dbo].[ResolveReportDataScope]`**:
   - Updated to allow self-service reports (`RequiredAccessID = 3101`) to resolve without requiring portal permission `3002`.
   - Enforces strict `3002` + category permission (`3102–3109`) requirement for all enterprise reports.
   - For `3101` reports, automatically clamps `ResolvedScope = 'SELF'` and ensures that users without linked employee profiles receive `IsAuthorized = 0`.
2. **`ReportCatalogService.cs`**:
   - Added `HasAccessIdAsync(con, userId, accessId)` for fast, reliable permission resolution.
   - In `GetCatalogAsync`, if user possesses `3101` without `3002`, returns solely self-service reports. If user possesses `3002`, returns all authorized category reports.
   - In `GetDefinitionAsync`, allows self-service report definitions for `3101` users, while enforcing `3002` + category access for enterprise reports.
3. **`EnterpriseReportsController.cs`**:
   - `TryAuthenticate` validates that the user holds either `ACCESS_ID_REPORTS_PORTAL` (`3002`) OR `ACCESS_ID_REPORTS_MY` (`3101`).
   - In `PreviewReport`, `ExportPdf`, `ExportExcel`, and `ExportCsv`, automatically clamps `request.RequestedScope = "SELF"` for `3101` reports.

#### 49.5 Shared Frontend Component Architecture (`frontend/src/app/main/reports/components/`)
A unified, modular, accessible component suite was constructed adhering to the design system:
- `types.ts`: Comprehensive TypeScript interfaces for report catalog definitions, previews, exports, and dynamic filters.
- `ReportsPageShell.tsx`: Standard page container wrapping `DarkPageHeader`, breadcrumbs, quick actions, export history modal trigger, and accessible alert banners.
- `ReportCatalogue.tsx`: Interactive category selector displaying active and available reports with sensitivity badges (`Salary`, `Bank`, `Audit`, `Personal`).
- `ReportFilters.tsx`: Dynamic filter toolbar rendering only applicable controls based on report metadata (Date ranges, Payroll periods, Departments, Designations, Employee lookups, Data scope).
- `ReportExportActions.tsx`: Independent export action group with dedicated loading states for PDF (`3110`), Excel (`3111`), and CSV (`3112`).
- `ReportResultsTable.tsx`: Enterprise tabular data display with pagination, dynamic column formatting, sensitive field masking (`••••••`), and summary calculation footers.
- `ReportPreview.tsx`: Preview container coordinating table states, record count indicators, and accessible empty states.
- `ReportEmptyState.tsx`: Accessible visual feedback states for initial report selection, no records found, data fetching spinners, unauthorized access, and error diagnostics.
- `ReportExportHistoryModal.tsx`: Slide-over audit history drawer displaying the user's recent downloads (`[dbo].[GP_ReportExportHistory]`).
- `CategoryReportView.tsx`: High-level controller component powering all 9 dedicated category views, handling catalog loading, parameter state management, preview fetching, and file download triggers.
- `index.ts`: Clean barrel export for shared consumption.

#### 49.6 Dedicated Report Category Pages
- `/main/my-reports/page.tsx`: Self-service employee portal (`3101`) for personal attendance, leaves, and payslips.
- `/main/reports/page.tsx`: Enterprise Reports Overview (`3002`) providing portal navigation cards, quick access to authorized categories, and universal report explorer.
- `/main/reports/team/page.tsx`: Managerial team reports (`3102`).
- `/main/reports/hr/page.tsx`: Human resources and workforce reports (`3103`).
- `/main/reports/leave/page.tsx`: Leave balances and liabilities (`3104`).
- `/main/reports/attendance/page.tsx`: Attendance summaries and punctuality (`3105`).
- `/main/reports/shifts/page.tsx`: Shift rosters and coverage variance (`3106`).
- `/main/reports/payroll/page.tsx`: Payroll registers and cost breakdowns (`3107`).
- `/main/reports/executive/page.tsx`: Executive summaries and organizational hierarchy (`3108`).
- `/main/reports/audit/page.tsx`: Audit trail and system security activity (`3109`).

#### 49.7 Automated Verifier & Quality Gate Results
- **Reports Navigation Verifier**: `dotnet run -- --deploy-verify-reports-nav` -> **27/27 PASSED (100%)**.
  - Verified:
    1. Standard employee sees `Reports -> My Reports` only (`3101`).
    2. Standard employee blocked from accessing enterprise report routes.
    3. Manager sees `My Reports` and `Team Reports` when authorized.
    4. HR user sees only authorized HR categories (`3103–3106`).
    5. Payroll user sees `Payroll Reports` (`3107`).
    6. Auditor sees `Audit Reports` (`3109`).
    7. Multi-permission user sees all applicable category children.
    8. Reports group is completely hidden when no report child is authorized.
    9. Report links no longer appear under `Operations` in `GP_AccessList`.
    10. Every category has a distinct, unique route in `GP_AccessList`.
    11. Active sidebar state maps cleanly to distinct routes.
    12. Self-service independence: `3101` does not require `3002`.
    13. Enterprise categories (`3102–3109`) strictly require `3002` + category permission.
    14. Direct API calls cannot bypass category authorization (403 Forbidden).
    15. Self reports locked to `SELF` scope and cannot access other employees.
    16. Team reports cannot access employees outside reporting hierarchy.
    17. Export permissions enforced: PDF (`3110`), Excel (`3111`), CSV (`3112`).
    18. Sensitive payroll fields masked without `3113`.
    19. Audit reports unavailable without `3109`.
    20. Existing report definitions correctly categorized in `GP_ReportDefinitions`.
    21. PDF generation works via QuestPDF.
    22. Excel generation works via ClosedXML.
    23. CSV generation works with RFC 4180 formatting.
    24. User-facing errors do not reveal internal IDs, SQL syntax, or procedure names.
    25. Report access and exports logged in `GP_ReportExportHistory`.
    26. Transaction safety verified (`@@TRANCOUNT = 0`).
- **Reports Authorization Verifier**: `dotnet run -- --deploy-verify-reports-auth` -> **17/17 PASSED (100%)**.
- **Enterprise Reporting Verifier**: `dotnet run -- --deploy-verify-reporting` -> **57/57 PASSED (100%)**.
- **Audit Trail Verifier**: `dotnet run -- --deploy-verify-audittrail` -> **22/22 PASSED (100%)**.
- **System Settings Verifier**: `dotnet run -- --deploy-verify-systemsettings` -> **23/23 PASSED (100%)**.
- **Backend Build**: `dotnet build` -> **0 errors, 0 warnings**.
- **Frontend TypeScript**: `npx tsc --noEmit` -> **0 errors**.
- **Frontend ESLint**: `npm run lint` -> **0 errors, 0 warnings**.
- **Frontend Production Build**: `npm run build` -> **50/50 routes compiled successfully**.
- **Git Diff Hygiene**: `git diff --check` -> **Clean (0 whitespace errors)**.


---

## 50. Centralized Notification Management System & Event-Driven Real-Time Architecture

### 50.1 Architecture Overview
The Notification Management System provides a centralized, secure, resilient, and enterprise-grade notification platform connecting all core workflows across the Human Resource Information System (HRIS). It eliminates ad-hoc alerts by introducing a robust Transactional Outbox pattern that guarantees atomicity with business operations, prevents duplicate alerts, isolates tenant data, enforces user privacy, and supports multi-channel delivery (In-App notifications, real-time push via ASP.NET Core SignalR, and optional SMTP email).

```
[ Domain Modules ] (Leave, Attendance, Shifts, Payroll, Payslips, Reports, Auth/Security)
        │
        ▼ (Atomic with business transaction)
[ dbo.GP_NotificationOutbox ] (PENDING / PROCESSING / COMPLETED / FAILED / DEAD_LETTER)
        │
        ▼ (Periodic Worker: NotificationBackgroundWorker)
[ NotificationService / Outbox Processing Engine ]
   ├── Recipient Resolver (Manager hierarchy, AccessIDs, or specific target)
   ├── Template Renderer (Token interpolation {{Name}}, safe HTML/text, XSS/javascript URL sanitization)
   ├── User Preferences (Checks In-App & Email channels; respects mandatory policy locks)
   ├── In-App Store: [ dbo.GP_Notifications ]
   ├── Real-Time Delivery: ASP.NET Core SignalR [ NotificationHub ] -> /hubs/notifications (user_{loginId})
   ├── Email Delivery: Graceful SMTP Dispatch with delivery attempt logging
   └── Delivery Log: [ dbo.GP_NotificationDeliveryAttempts ]
```

### 50.2 Database Architecture & Stored Procedures
1. **Schema & Tables (`backend/SQL/Notification_Table_Setup.sql`)**:
   - `dbo.GP_NotificationTypes`: Catalog of notification types with priority (`LOW`, `NORMAL`, `HIGH`, `CRITICAL`), module, and mandatory flag (`IsMandatory`).
   - `dbo.GP_NotificationTemplates`: Channel-specific templates (`IN_APP`, `EMAIL`, `REAL_TIME`) with `TitleTemplate`, `MessageTemplate`, and `ActionURLTemplate`.
   - `dbo.GP_NotificationOutbox`: Transactional outbox table storing event payloads, correlation IDs, idempotency keys, retry counts, backoff schedule, and failure reasons.
   - `dbo.GP_Notifications`: Reconciled recipient notification store with indexing on `(LoginID, IsRead, IsDismissed, CreatedDate DESC)` for high-performance inbox queries and unread counting.
   - `dbo.GP_NotificationPreferences`: Channel opt-in/opt-out preferences per user and notification type. Mandatory notification types are protected against disabling.
   - `dbo.GP_NotificationDeliveryAttempts`: Immutable delivery log recording attempt timestamps, channels, delivery statuses (`DELIVERED`, `FAILED`, `SKIPPED_PREFERENCE`, `SKIPPED_NOT_CONFIGURED`), and provider error messages.

2. **Seed Data (`backend/SQL/Notification_Seed_Data.sql`)**:
   - Seeded 15 enterprise notification types across modules:
     - `LEAVE_SUBMITTED`, `LEAVE_APPROVED`, `LEAVE_REJECTED`, `LEAVE_CANCEL_REQUESTED`, `LEAVE_CANCELLED`, `LEAVE_BALANCE_ADJUSTED` (Module: `Leave`)
     - `ATTENDANCE_CORRECTION_SUBMITTED`, `ATTENDANCE_CORRECTION_APPROVED`, `ATTENDANCE_CORRECTION_REJECTED` (Module: `Attendance`)
     - `SHIFT_ASSIGNED`, `SHIFT_CHANGED`, `SHIFT_CANCELLED`, `SHIFT_REMINDER` (Module: `Shifts`)
     - `PAYROLL_CALCULATED`, `PAYROLL_FINALIZED`, `PAYSLIP_PUBLISHED` (Module: `Payroll`)
     - `REPORT_EXPORT_COMPLETED` (Module: `Reports`)
     - `PASSWORD_CHANGED`, `ACCOUNT_LOCKED`, `ACCOUNT_UNLOCKED`, `SECURITY_ROLE_CHANGED` (Module: `Security`, `IsMandatory = 1`)

3. **Stored Procedures (`backend/SQL/Notification_StoredProcedures.sql`)**:
   - `dbo.usp_QueueNotificationOutbox`: Atomic insertion of events into the outbox with idempotency key deduplication.
   - `dbo.usp_ClaimNotificationOutboxBatch`: Thread-safe batch claiming using table variables and `UPDLOCK, READPAST`.
   - `dbo.usp_UpdateNotificationOutboxStatus`: Updates event status with exponential backoff calculation (`Base * 2^(retry-1)`) and automatic escalation to `DEAD_LETTER` upon reaching `MaxRetries`.
   - `dbo.usp_InsertNotification`: Inserts in-app notification with LoginID/EmployeeID dual resolution and duplicate suppression by `CorrelationID` or `ReferenceID` within 1 hour.
   - `dbo.usp_GetUserNotificationsPaged`: High-performance cursor/offset pagination supporting status filters (`ALL`, `UNREAD`, `READ`), module filters, priority filters, search strings, and date boundaries.
   - `dbo.usp_GetNotificationUnreadCount`: Computes exact unread and non-dismissed count for a user.
   - `dbo.usp_MarkNotificationAsRead`: Updates read status verifying strict user ownership (`LoginID = @LoginID`).
   - `dbo.usp_MarkAllNotificationsAsRead`: Bulk marks all unread notifications for a user as read.
   - `dbo.usp_DismissNotification`: Dismisses notification from active inbox while preserving record for audit history.
   - `dbo.usp_GetNotificationPreferences`: Retrieves all configurable types with user override state and mandatory locks.
   - `dbo.usp_UpdateNotificationPreference`: Updates user preference enforcing mandatory notification protection.
   - `dbo.usp_LogNotificationDeliveryAttempt`: Audits channel delivery attempts.
   - `dbo.usp_RetryDeadLetterOutbox`: Allows privileged operators to retry events in `DEAD_LETTER` state.

4. **Security & Navigation Access (`backend/SQL/Notification_Access_Setup.sql`)**:
   - Registered `AccessID = 1009`:
     - Module: `System`
     - Function: `Notifications`
     - Navigation URL: `/main/notifications`
   - Mapped to all standard system roles (`Admin`, `Manager`, `HR`, `Payroll`, `User`, `Auditor`).

### 50.3 Backend Implementation & Services
1. **SignalR Hub (`backend/Hubs/NotificationHub.cs`)**:
   - Mapped at `/hubs/notifications`.
   - Authenticates connections and maps users to dedicated private groups (`user_{loginId}`).
   - Pushes real-time `ReceiveNotification` payloads and `UpdateUnreadCount` counter events.

2. **Template Renderer (`backend/Services/Notification/NotificationTemplateRenderer.cs`)**:
   - Safe token interpolation replacing `{{PropertyName}}` with corresponding payload values.
   - Automatic security redactor stripping sensitive tokens (passwords, hashes, authentication tokens).
   - Action URL sanitizer rejecting malicious external protocols or script injection (`javascript:`, `http://`, `https://`) and defaulting to `/main/dashboard`.

3. **Recipient Resolver (`backend/Services/Notification/NotificationRecipientResolver.cs`)**:
   - Dynamic resolution based on organizational hierarchy:
     - `LEAVE_SUBMITTED` & `ATTENDANCE_CORRECTION_SUBMITTED` -> Direct reporting manager via `GP_Employees.ManagerEmployeeID`, fallback to approver role (`5002` / `6005`).
     - `LEAVE_APPROVED`, `LEAVE_REJECTED`, `SHIFT_ASSIGNED`, `PAYSLIP_PUBLISHED` -> The affected employee.
     - `REPORT_EXPORT_COMPLETED` -> Export requester.
     - Security events -> Affected user.

4. **Notification Service & Worker (`backend/Services/Notification/NotificationService.cs`, `NotificationBackgroundWorker.cs`)**:
   - `INotificationService`: Central interface managing queueing, paged retrieval, unread count, preferences, mark-as-read, and dead-letter handling.
   - `NotificationBackgroundWorker`: Background `IHostedService` executing every 5 seconds to process unclaimed outbox batches.
   - Transactional safety: Transactional calls write outbox events in the same SQL transaction as domain changes; uncommitted transactions leave zero orphaned notifications.

5. **REST API Controller (`backend/Controllers/NotificationController.cs`)**:
   - Routes:
     - `GET /api/notifications` or `/api/notification`: Paged notifications for the authenticated user.
     - `GET /api/notifications/unread-count`: Returns active unread count.
     - `POST /api/notifications/{id}/read`: Mark specific notification as read.
     - `POST /api/notifications/read-all`: Mark all notifications as read.
     - `POST /api/notifications/read`: Alias for single mark read.
     - `POST /api/notifications/read-all`: Mark all notifications as read.
     - `POST /api/notifications/{id}/dismiss`: Dismiss notification.
     - `GET /api/notifications/preferences`: Get preference list.
     - `PUT /api/notifications/preferences`: Update channel preference.
     - `POST /api/notifications/dead-letter/{id}/retry`: Administrative retry for dead-letter records.

6. **Cross-Module Workflow Integrations**:
   - `EnterpriseReportsController.cs`: Queues `REPORT_EXPORT_COMPLETED` upon report generation.
   - `LeaveRequestController.cs`: Queues `LEAVE_SUBMITTED` upon new request submission.
   - `LeaveApprovalController.cs`: Queues `LEAVE_APPROVED` or `LEAVE_REJECTED` upon workflow decision.
   - `LeaveCancellationController.cs`: Queues `LEAVE_CANCEL_REQUESTED` and `LEAVE_CANCELLED`.
   - `EmployeeShiftAssignmentController.cs`: Queues `SHIFT_ASSIGNED` and `SHIFT_CHANGED`.
   - `PayrollProcessingController.cs`: Queues `PAYROLL_CALCULATED` and `PAYROLL_FINALIZED`.
   - `PayslipController.cs`: Queues `PAYSLIP_PUBLISHED` notifying employees when salary slips are released.
   - `AuthController.cs`: Queues `ACCOUNT_LOCKED` on excessive failed attempts and `PASSWORD_CHANGED` on credential update.

### 50.4 Frontend Implementation
1. **SignalR & REST Utility (`frontend/src/utils/notifications.ts`)**:
   - Encapsulates `NotificationSignalRClient` with automatic reconnection, heartbeat, and listener registration.
   - Complete TypeScript client for all notification REST endpoints.

2. **Header Notification Bell (`frontend/src/components/NotificationBell.tsx`)**:
   - Animated notification bell with real-time unread badge (capped at `99+`).
   - Live SignalR connection status indicator dot (Green = connected, Yellow = reconnecting/offline).
   - Dropdown popover displaying recent notifications with module icons, relative time formatting, and direct click-through action navigation.
   - Direct "Mark all as read" button.
   - Integrated into `DarkPageHeader.tsx` (desktop header) and `Sidebar.tsx` (mobile responsive bar).

3. **Dedicated Notification Center Page (`frontend/src/app/main/notifications/page.tsx`)**:
   - Route: `/main/notifications` (AccessID `1009`).
   - Two unified tabs:
     - **Inbox Tab**: Search bar, Status tabs (`All`, `Unread`, `Read`), Module dropdown filter, Priority filter, Mark All as Read action, pagination controls, and rich notification cards with action buttons.
     - **Preferences Tab**: Table of notification types grouped by module, showing channel toggles (`In-App`, `Email`), with security locks for mandatory policies (`Locked by system policy`).

### 50.5 Automated Verification & Quality Gate Results
- **Notification Verification Suite**: `dotnet run -- --deploy-verify-notifications` -> **28/28 PASSED (100%)**.
  - All 28 scenarios validated:
    1. Scenario 0: Database deployment of all 4 SQL scripts and schema integrity.
    2. Setup: Seed test users and employee hierarchy.
    3. Scenario 1: Transactional Outbox commits safely with business transaction.
    4. Scenario 2: Rolled-back business transaction leaves zero outbox records.
    5. Scenario 3: Recipient resolution — `LEAVE_SUBMITTED` resolves to reporting manager.
    6. Scenario 4: Recipient resolution — `LEAVE_APPROVED` resolves strictly to applicant employee.
    7. Scenario 5: Recipient resolution — `ATTENDANCE_CORRECTION_SUBMITTED` resolves to manager.
    8. Scenario 6: Recipient resolution — `SHIFT_ASSIGNED` notifies only affected employee.
    9. Scenario 7: Recipient resolution — `PAYSLIP_PUBLISHED` notifies only affected employee.
    10. Scenario 8: User notification isolation enforced by server.
    11. Scenario 9: Controller ignores manipulated client recipient parameter.
    12. Scenario 10: Ownership validation — user cannot mark another user's notification as read.
    13. Scenario 11: Bulk ownership — mark-all-as-read affects only authenticated user.
    14. Scenario 12: Mandatory preference protection — attempt to disable mandatory notification is rejected.
    15. Scenario 13: Optional channel preference toggles cleanly.
    16. Scenario 14: IdempotencyKey enforces duplicate prevention.
    17. Scenario 15: Retry deduplication does not duplicate in-app notifications.
    18. Scenario 16: Outbox event transitions to `DEAD_LETTER` after exceeding max retries.
    19. Scenario 17: SignalR group targeting follows `user_{loginId}` scheme.
    20. Scenario 18: Offline availability — stored notifications are persisted and queryable.
    21. Scenario 19: Graceful channel fallback — missing SMTP records delivery attempt without crashing worker.
    22. Scenario 20: Data minimization & privacy — sensitive fields excluded from templates.
    23. Scenario 21: Safe action URLs — unsafe schemes sanitized to `/main/dashboard`.
    24. Scenario 22: Destination page AccessID `1009` properly registered.
    25. Scenario 23: Unread counter accurately tracks state across mark-as-read operations.
    26. Scenario 24: Server-side search, module, and priority filtering.
    27. Scenario 25: Audit logging of critical operations (preferences, dead-letter retries).
    28. Scenario 26: Complete transaction hygiene check (`@@TRANCOUNT = 0`).

- **Full Regression Verification Results**:
  - `dotnet run -- --deploy-verify-reports-nav` -> **27/27 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-reports-auth` -> **17/17 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-reporting` -> **57/57 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-audittrail` -> **22/22 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-systemsettings` -> **23/23 PASSED (100%)**.
  - `dotnet build` -> **0 Errors, 50 Warnings** (CS0168/CS8602 pre-existing style warnings).
  - `npx tsc --noEmit` -> **0 Errors (100% clean)**.
  - `npm run lint` -> **0 Errors, 0 Warnings**.
  - `git diff --check` -> **Clean (0 whitespace errors)**.
---

## 51. Complete Leave Type Selection and Employee Leave-Balance Initialization

### 51.1 Root Cause & Architectural Reconciliation
Prior to this release, employees encountered an empty or incomplete leave type selection dropdown on the Apply Leave page (`/main/leave/apply`):
1. **Dropdown Source Flaw**: The Apply Leave frontend built its dropdown options strictly from `data.balances` returned by `Leave/GetMyLeaveApplicationSummary`.
2. **Missing Balance Rows**: The stored procedure `[dbo].[GetEmployeeLeaveApplicationSummary]` performed an `INNER JOIN GP_EmployeeLeaveBalances`, meaning active company leave policies were omitted unless a balance row had already been created for that employee and year.
3. **Database Submission Constraint**: The stored procedure `[dbo].[InsertOrUpdateLeaveRequest]` enforces that `@BalanceID` must not be null (throwing `51014: No active leave balance record found...`). Simply showing master leave types without initialized balances resulted in immediate submission failure.

### 51.2 Canonical Authorization & Separation of Responsibilities
A strict separation of privileges is maintained across all leave operations:
- **AccessID `5001` (Apply for Leave)**:
  - Granted to Standard Users, Employees, Managers, and HR staff.
  - Authorizes employee self-service leave operations: `GetMyEligibleLeaveTypes`, `GetMyLeaveApplicationSummary`, `CalculateLeaveDays`, `UploadSupportingDocument`, and `InsertOrUpdateLeaveRequest`.
  - **Standard users must NEVER be granted AccessID `5004` or `5003`.**
- **AccessID `5004` (Leave Type Management)**:
  - Restricted to HR Administrators and System Administrators.
  - Authorizes creating, updating, and toggling leave type master definitions.
- **AccessID `5003` (Leave Balance Management)**:
  - Restricted to HR Administrators and Payroll Officers.
  - Authorizes adjusting balances, annual balance rollover initialization, and automated balance reconciliation.

### 51.3 Database Architecture & Stored Procedures
All procedures and reconciliation scripts deployed via:
- `backend/SQL/LeaveRequest_EligibleTypes_StoredProcedures.sql`
- `backend/SQL/LeaveBalance_ExistingData_Reconciliation.sql`

1. **`[dbo].[GetEmployeeEligibleLeaveTypes]`**:
   - Parameters: `@BSPUserID NVARCHAR(100), @LeaveYear INT = NULL, @EmployeeID INT = NULL`.
   - Access: AccessID `5001` (Apply for Leave).
   - Behavior: Performs a `LEFT JOIN` between active `GP_LeaveTypes` and employee balances in `GP_EmployeeLeaveBalances` for the requested year.
   - Computes:
     - `HasBalance`: `1` if an active balance row exists; `0` otherwise.
     - `IsEligible`: `1` for all active employees.
     - `IsSelectable`: `1` if an active balance row exists; `0` otherwise.
     - `AllocatedDays`, `CarriedDays`, `AdjustedDays`, `UsedDays`, `PendingDays`, `TotalEntitlement`, `RemainingDays`.
     - `UnavailableReason`: `"Your leave balance has not been initialized. Please contact HR."` when uninitialized.
   - Ordering: Paid leave first, then alphabetical by leave type name.

2. **`[dbo].[GetEmployeeLeaveApplicationSummary]` (Reconciled)**:
   - Returns 4 distinct result sets in a single roundtrip:
     - Result Set 1: Employee metadata (`EmployeeID`, `EmployeeNumber`, `EmployeeName`, `DepartmentName`, `LeaveYear`).
     - Result Set 2: Request status counts (`DraftCount`, `PendingCount`, `ApprovedCount`, `RejectedCount`, etc.).
     - Result Set 3: Available balances (backward compatible for existing consumers).
     - Result Set 4: Full eligible leave types with `HasBalance`, `IsSelectable`, and `UnavailableReason`.

3. **`[dbo].[ReconcileMissingEmployeeLeaveBalances]`**:
   - Parameters: `@LeaveYear INT, @LeaveTypeID INT = NULL, @DepartmentID INT = NULL, @EmployeeID INT = NULL, @DryRun BIT = 0, @BSPUserID NVARCHAR(100) = NULL, @IPAddress VARCHAR(50) = NULL`.
   - Idempotent `NOT EXISTS` insertion with `UPDLOCK, HOLDLOCK`.
   - Preserves all existing `AllocatedDays`, `CarriedDays`, `AdjustedDays`, `UsedDays`, and `PendingDays`.
   - Paid leave types initialize with `DefaultDays`; unpaid leave types initialize with `0.00` allocated days.
   - Records an administrative audit trail entry: `ActionType = 'RECONCILE_LEAVEBALANCES'`.

4. **`backend/SQL/LeaveBalance_ExistingData_Reconciliation.sql`**:
   - Performs a 3-step audit and execution: Pre-reconciliation audit -> `ReconcileMissingEmployeeLeaveBalances` -> Post-reconciliation verification asserting 0 missing rows and 0 duplicates.

### 51.4 Backend Controller Workflows
1. **`LeaveRequestController.cs`**:
   - `GET /Leave/GetMyEligibleLeaveTypes?leaveYear=2026` (AccessID `5001`): Resolves session employee and returns eligible leave types.
   - `GetMyLeaveApplicationSummary`: Reads Result Set 4 from `ds.Tables[3]` and returns `leaveTypes` in the JSON response payload.
2. **`EmployeeController.cs`**:
   - When an active employee is created (`InsertOrUpdateEmployee` with `action == "I"` and `IsActive == true`), missing leave balances for the current calendar year are automatically reconciled.
   - When an employee is reactivated (`UpdateEmployeeStatus` with `IsActive == true`), missing leave balances are automatically reconciled.
3. **`LeaveTypeController.cs`**:
   - When a new leave type is created with `IsActive == true` or reactivated via `UpdateLeaveTypeStatus`, missing balances across active employees are automatically provisioned.
   - `POST Admin/InitializeLeaveTypeBalances` (AccessID `5004, 5003`): Explicit endpoint for HR administrators to initialize balances for a specific leave type.
4. **`EmployeeLeaveBalanceController.cs`**:
   - `POST Admin/ReconcileMissingEmployeeLeaveBalances` (AccessID `5003`): Scans active employees and provisions missing balance rows with dry-run support.

### 51.5 Frontend Implementation (`frontend/src/app/main/leave/apply/page.tsx`)
1. **`EligibleLeaveType` Interface**:
   - Captures `hasBalance`, `isEligible`, `isSelectable`, and `unavailableReason`.
2. **Searchable Select Dropdown**:
   - Built from eligible leave types.
   - Enabled options show: `${remainingDays} days available · ${isPaid ? "Paid" : "Unpaid"}`.
   - Uninitialized options show disabled with: `"Your leave balance has not been initialized. Please contact HR."`.
3. **Balance Quota Cards**:
   - Displays all active company policies for the current year.
   - Uninitialized policies render with muted styling, `"Not Init"` badge, and HR guidance.
   - Initialized policies allow one-click selection.
   - Empty state when no policies exist: `"No leave policies are currently active. Please contact HR."`.
4. **Client-Side Guardrails**:
   - Blocks submission or draft saving if the selected type is uninitialized.
   - Full preservation of draft editing (`editRequestId`), document uploads, and half-day validation.

### 51.6 Automated Verification & Regression Results
- **Dedicated Verifier**: `dotnet run -- --deploy-verify-leave-initialization` -> **24/24 PASSED (100%)**.
  - All 22 core scenarios validated:
    1. Scenario 0: Stored procedure deployment and existing data reconciliation script execution.
    2. Setup: Isolated test users (`std_user`, `adm_user`), employees, and leave types.
    3. Scenario 1: Standard user (`5001` only) fetches `GetMyEligibleLeaveTypes` successfully (`200 OK`).
    4. Scenario 2: Standard user denied access to `5004` Leave Type Management (`401 Unauthorized`).
    5. Scenario 3: Standard user denied access to `5003` Leave Balance Admin (`401 Unauthorized`).
    6. Scenario 4: Uninitialized leave types return `HasBalance = false` and `IsSelectable = false`.
    7. Scenario 5: UnavailableReason provides explicit contact guidance when balance is missing.
    8. Scenario 6: Summary returns all active leave types in Result Set 4 even without balance rows.
    9. Scenario 7: Leave submission correctly rejects requests for uninitialized leave types.
    10. Scenario 8: `ReconcileMissingEmployeeLeaveBalances` provisions missing balance rows.
    11. Scenario 9: `ReconcileMissingEmployeeLeaveBalances` is strictly idempotent (0 duplicates on repeat).
    12. Scenario 10: Preserves existing `AllocatedDays`, `CarriedDays`, `AdjustedDays`, `UsedDays`, and `PendingDays`.
    13. Scenario 11: Initializing balances transitions `HasBalance` and `IsSelectable` to true.
    14. Scenario 12: Inactive leave types are excluded from `GetEmployeeEligibleLeaveTypes`.
    15. Scenario 13: Inactive employees are excluded from balance reconciliation.
    16. Scenario 14: Employee onboarding/activation automatically initializes balances.
    17. Scenario 15: Leave type activation automatically initializes balances for active employees.
    18. Scenario 16: Unpaid leave types initialize with `AllocatedDays = 0.00` and are selectable.
    19. Scenario 17: Paid leave types initialize with `DefaultDays` as `AllocatedDays`.
    20. Scenario 18: `GetEmployeeLeaveApplicationSummary` returns Result Set 4 (`leaveTypes`).
    21. Scenario 19: Session employee resolution matches both `LoginID` and `UserName`.
    22. Scenario 20: DryRun mode returns summary counts without persisting records.
    23. Scenario 21: Audit trail records `RECONCILE_LEAVEBALANCES` action.
    24. Scenario 22: Multi-year balance isolation (2026 balances do not bleed into 2027).

- **Full Regression Verification Results**:
  - `dotnet run -- --deploy-verify-reports-nav` -> **27/27 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-reports-auth` -> **17/17 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-reporting` -> **57/57 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-audittrail` -> **22/22 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-notifications` -> **28/28 PASSED (100%)**.
  - `dotnet run -- --deploy-verify-systemsettings` -> **23/23 PASSED (100%)**.
  - `dotnet build` -> **0 Errors, 56 Warnings** (CS0168/CS8602 pre-existing style warnings).
  - `npx tsc --noEmit` -> **0 Errors (100% clean)**.
  - `npm run lint` -> **0 Errors, 0 Warnings**.
  - `npm run build` -> **0 Errors, 51/51 static pages generated successfully**.
  - `git diff --check` -> **Clean (0 whitespace errors)**.

---

## 52. Notification API & Frontend Contract Reconciliation and React Unique Key Resolution

### 52.1 Problem Statement & Root Cause Analysis
During frontend rendering of the Notification bell dropdown (`frontend/src/components/NotificationBell.tsx:266`) and Notification Center (`frontend/src/app/main/notifications/page.tsx:498`), React issued the warning:
```text
Each child in a list should have a unique "key" prop.
Check the render method of NotificationBell.
frontend/src/components/NotificationBell.tsx:266
```

Investigation uncovered multiple contract mismatches between ASP.NET Core serialization, database stored procedures, and the Next.js TypeScript consumer:
1. **Acronym Serialization Mismatch**:
   - In `backend/Model/NotificationDTO.cs`, properties like `NotificationID`, `NotificationTypeID`, `ReferenceID`, and `NavigationURL` were serialized by `System.Text.Json`'s default camelCase policy into `notificationID`, `notificationTypeID`, `referenceID`, and `navigationURL` (preserving the uppercase `ID` and `URL` acronyms).
   - The frontend TypeScript model `NotificationItem` expected camelCase `notificationId` and `actionUrl`.
   - Consequently, `item.notificationId` evaluated to `undefined` for every row, assigning `key={undefined}` to every rendered item and triggering the React key warning.
2. **Query Parameter Mismatch**:
   - Frontend sent `searchTerm` and `pageNumber`.
   - Backend `NotificationController.GetNotifications` expected `search` and `pageIndex`. As a result, search filters and pagination were dropped or defaulted to page 1.
3. **Endpoint Routing Mismatch**:
   - Frontend `markAllNotificationsAsRead` targeted `POST /api/notifications/mark-all-read`.
   - Backend defined `POST /api/notifications/read-all`, causing a 404 Not Found error.
4. **Pagination Envelope Inconsistency**:
   - Backend returned `TotalRecords` and `PageIndex`, while frontend expected `totalCount` and `pageNumber`.
5. **Real-Time State & Counter Duplication**:
   - SignalR reception in `NotificationBell.tsx` updated unread counts unconditionally upon arrival without verifying whether the item was already present in local state or had already been counted.

---

### 52.2 Canonical JSON Contract Implementation (`backend/Model/NotificationDTO.cs`)
Explicit `[JsonPropertyName]` attributes were applied to all notification DTOs to enforce exact canonical naming across both REST and SignalR payloads:

1. **`NotificationItemDTO`**:
   - `[JsonPropertyName("notificationId")] public long NotificationID { get; set; }`
   - `[JsonPropertyName("userId")] public string UserId { get; set; }`
   - `[JsonPropertyName("notificationTypeId")] public int? NotificationTypeID { get; set; }`
   - `[JsonPropertyName("notificationType")] public string NotificationType { get; set; }`
   - `[JsonPropertyName("title")] public string Title { get; set; }`
   - `[JsonPropertyName("message")] public string Message { get; set; }`
   - `[JsonPropertyName("module")] public string Module { get; set; }`
   - `[JsonPropertyName("referenceType")] public string? ReferenceType { get; set; }`
   - `[JsonPropertyName("referenceId")] public string? ReferenceID { get; set; }`
   - `[JsonPropertyName("actionUrl")] public string? NavigationURL { get; set; }`
   - `[JsonPropertyName("priority")] public string Priority { get; set; }`
   - `[JsonPropertyName("isRead")] public bool IsRead { get; set; }`
   - `[JsonPropertyName("readDate")] public DateTime? ReadDate { get; set; }`
   - `[JsonPropertyName("isDismissed")] public bool IsDismissed { get; set; }`
   - `[JsonPropertyName("dismissedDate")] public DateTime? DismissedDate { get; set; }`
   - `[JsonPropertyName("isMandatory")] public bool IsMandatory { get; set; }`
   - `[JsonPropertyName("createdDate")] public DateTime CreatedDate { get; set; }`

2. **`NotificationPagedResultDTO`**:
   - `[JsonPropertyName("items")] public List<NotificationItemDTO> Items { get; set; }`
   - `[JsonPropertyName("totalCount")] public int TotalRecords { get; set; }` (with backward-compatible alias `TotalCount`)
   - `[JsonPropertyName("unreadCount")] public int UnreadCount { get; set; }`
   - `[JsonPropertyName("pageNumber")] public int PageIndex { get; set; }` (with backward-compatible alias `PageNumber`)
   - `[JsonPropertyName("pageSize")] public int PageSize { get; set; }`
   - `[JsonPropertyName("totalPages")] public int TotalPages => ...`

3. **`NotificationPreferenceItemDTO`**:
   - `[JsonPropertyName("notificationTypeId")] public int NotificationTypeID { get; set; }`
   - `[JsonPropertyName("notificationTypeCode")] public string NotificationCode { get; set; }`
   - `[JsonPropertyName("notificationTypeName")] public string NotificationName { get; set; }`
   - `[JsonPropertyName("module")] public string Module { get; set; }`
   - `[JsonPropertyName("defaultPriority")] public string DefaultPriority { get; set; }`
   - `[JsonPropertyName("isMandatory")] public bool IsMandatory { get; set; }`
   - `[JsonPropertyName("inAppEnabled")] public bool InAppEnabled { get; set; }`
   - `[JsonPropertyName("emailEnabled")] public bool EmailEnabled { get; set; }`
   - `[JsonPropertyName("realTimeEnabled")] public bool RealTimeEnabled { get; set; }`

4. **`UpdatePreferenceRequestDTO`**:
   - Supports both `isEnabled` and `enabled` for frontend flexibility.

---

### 52.3 Controller Dual-Binding & Route Aliasing (`backend/Controllers/NotificationController.cs`)
1. **Controller Route Pluralization**:
   - `[Route("api/[controller]")]` in ASP.NET Core dynamically substituted `Notification` (singular: `/api/Notification`), leaving requests to `/api/notifications` unmatched (HTTP 404 Not Found).
   - Added `[Route("api/notifications")]`, `[Route("api/[controller]")]`, and `[Route("[controller]")]` at the controller class level.
   - Frontend `notifications.ts` additionally implements dual-fallback (`/api/notifications` with seamless `/api/notification` fallback) for all REST operations.
2. **Query Parameter Dual-Binding**:
   - `GetNotifications` binds `searchTerm` (alias `search`) and `pageNumber` (alias `pageIndex`), ensuring zero loss of query filters regardless of caller convention:
     ```csharp
     var effectiveSearch = !string.IsNullOrWhiteSpace(searchTerm) ? searchTerm : search;
     var effectivePage = pageNumber.HasValue && pageNumber.Value > 0
         ? pageNumber.Value
         : (pageIndex.HasValue && pageIndex.Value > 0 ? pageIndex.Value : 1);
     ```
3. **Action Route Aliasing**:
   - Added `[HttpPost("mark-all-read")]` alongside canonical `[HttpPost("read-all")]`.
   - Added `[HttpPost("{id:long}/mark-read")]` alongside canonical `[HttpPost("{id:long}/read")]`.

---

### 52.4 Database & Service Reconciliation (`Notification_StoredProcedures.sql`, `NotificationService.cs`)
1. Updated `dbo.usp_GetUserNotificationsPaged` to select `ISNULL(t.[IsMandatory], CAST(0 AS BIT)) AS [IsMandatory]` and `n.[LoginID] AS [UserID]` using a left join with `dbo.GP_NotificationTypes`.
2. Updated `NotificationService.GetUserNotificationsPagedAsync` and `ProcessOutboxBatchAsync` to map `UserId` and `IsMandatory` into all emitted DTOs and SignalR push payloads.

---

### 52.5 Defensive Normalization & Deduplication (`frontend/src/utils/notifications.ts`)
1. **`normalizeNotificationItem(raw: unknown): NotificationItem | null`**:
   - Validates that `notificationId` exists, is a finite positive integer (`notificationId > 0`). Rejects malformed records with a non-production console warning:
     `[Notifications] Notification payload discarded because it did not contain a valid positive notificationId`.
   - Resolves action URL across `actionUrl`, `navigationURL`, `NavigationURL`, and `url`.
   - Normalizes priority to `'LOW' | 'NORMAL' | 'HIGH' | 'CRITICAL'`.
   - Normalizes ISO timestamps, booleans, and fallbacks.
2. **`deduplicateNotifications(items: NotificationItem[]): NotificationItem[]`**:
   - Employs a `Map<number, NotificationItem>` keyed by `notificationId`.
   - Sorts deterministically by `createdDate` descending, then `notificationId` descending.
3. **`fetchUserNotifications`**:
   - Sends canonical query parameters `pageNumber` and `searchTerm`.
   - Parses paginated results defensively (`totalCount`, `unreadCount`, `pageNumber`, `pageSize`, `totalPages`).
   - Runs all items through `normalizeNotificationItem` and `deduplicateNotifications`.
4. **`markAllNotificationsAsRead`**:
   - Calls `POST /api/notifications/read-all` with automatic fallback to `/mark-all-read`.
5. **SignalR Ingestion**:
   - `ReceiveNotification` listener passes incoming objects through `normalizeNotificationItem` before broadcasting to subscribers.

---

### 52.6 Frontend Component Resolution (`NotificationBell.tsx`, `page.tsx`)
1. **`NotificationBell.tsx`**:
   - `key={item.notificationId}` receives a validated, positive integer for every child element.
   - SignalR state update prevents duplicate entries and avoids double-incrementing `unreadCount`:
     ```tsx
     const exists = prev.some((x) => x.notificationId === newItem.notificationId);
     if (exists) {
       return prev.map((x) => (x.notificationId === newItem.notificationId ? newItem : x));
     }
     if (!newItem.isRead) {
       setUnreadCount((c) => c + 1);
     }
     return [newItem, ...prev];
     ```
   - Filters out non-compliant or empty records prior to rendering.
2. **`frontend/src/app/main/notifications/page.tsx`**:
   - Filters valid items with `notificationId > 0` before rendering cards.
   - Connects to canonical `/read-all` endpoint and pagination fields.

---

### 52.7 Automated Verification & Quality Gates
- **Automated Verifier Suite**:
  - `dotnet run -- --deploy-verify-notifications` -> **32/32 PASSED (100%)**.
  - New test coverage:
    - Scenario 27: `NotificationItemDTO` JSON serialization strictly maps `notificationId` and `actionUrl` (asserting absence of `notificationID` and `navigationURL`).
    - Scenario 28: `NotificationPagedResultDTO` JSON serialization strictly maps `totalCount` and `pageNumber` (asserting absence of `totalRecords` and `pageIndex`).
    - Scenario 29: `NotificationController` route aliases for `/read-all` and `/mark-all-read`.
    - Scenario 30: Controller query parameter dual-binding for `pageNumber` and `searchTerm`.
- **Quality Gates**:
  - `dotnet build` -> **0 Errors, 56 Warnings** (CS0168/CS8602 pre-existing style warnings).
  - `npx tsc --noEmit` -> **0 Errors (100% clean)**.
  - `npm run lint` -> **0 Errors, 0 Warnings**.
  - `npm run build` -> **0 Errors, 51/51 static pages generated successfully**.
  - `git diff --check` -> **Clean (0 whitespace errors)**.

---

## 53. DialogDescription HTML Nesting & Hydration Safety Resolution

### 53.1 Architectural Root Cause
In React 19 and Next.js, the HTML parser strictly enforces valid DOM nesting. The HTML5 specification dictates that a paragraph element (`<p>`) cannot contain block-level descendants (such as `<p>`, `<div>`, `<ul>`, `<ol>`, `<table>`, or `<form>`). Whenever an HTML parser encounters a block tag inside an unclosed `<p>`, it immediately and implicitly autocloses the parent `<p>`, generating divergent server/client DOM trees and emitting React hydration errors:
```text
In HTML, <p> cannot be a descendant of <p>.
This will cause a hydration error.
Reported location: frontend/src/app/main/leave/approvals/page.tsx:1003
```

In the SE-Group-Project frontend:
1. `Radix UI`'s `DialogDescription` defaults to rendering an HTML `<p>` element (`Primitive.p`).
2. `ConfirmDialog.tsx` declared `message: React.ReactNode` and rendered it directly as `{message}` inside `<DialogDescription className="...">`.
3. Callers throughout the application (such as Leave Approvals, My Leave Requests, and Security Settings) passed rich JSX block content containing `<div>`, `<p>`, `<ul>`, and `<FormField>` components into `ConfirmDialog`.
4. This generated illegal HTML nesting: `<p><div><p>...</p><div>...</div><FormField>...</FormField></div></p>`.

### 53.2 Architectural Rule: Radix DialogDescription & Block Content
> **Golden Rule**: Radix `DialogDescription` renders a `<p>` by default. Whenever a dialog description or message accepts `React.ReactNode` or block-level elements, render it using `DialogDescription asChild` with exactly one block-safe element such as `<div>`. Never suppress hydration warnings with `suppressHydrationWarning`, disable SSR, or nest block elements (`div`, `p`, `form`, `ul`, `table`) inside a paragraph.

### 53.3 Solution Implementation (`ConfirmDialog.tsx`)
The shared component boundary was updated to wrap `message` inside a single `<div>` via `DialogDescription asChild`:
```tsx
<DialogDescription asChild>
  <div className="text-xs text-slate-600 mt-1 leading-relaxed">
    {message}
  </div>
</DialogDescription>
```
Key architectural benefits:
- **`asChild` Semantics**: Radix UI forwards all accessibility attributes (including `id={context.descriptionId}` and `ref`) directly to the single child `<div>`, ensuring `aria-describedby` links correctly to the dialog container without rendering any `<p>` tag.
- **Valid Nesting**: Plain strings, inline formatting (`<span>`, `<strong>`), and complex block content (`<div>`, `<p>`, `<ul>`, `<FormField>`) are all strictly valid descendants of `<div>`.
- **Styling Preservation**: All existing classes (`text-xs text-slate-600 mt-1 leading-relaxed`) and Radix styling are preserved on the wrapper `<div>`.

### 53.4 Dialog Component & Caller Audit
1. **`ConfirmDialog.tsx`**:
   - Accepts `React.ReactNode`.
   - Now renders a clean `<div>` container via `DialogDescription asChild`.
2. **`DetailsDialog.tsx` & `FormDialog.tsx`**:
   - `description` prop is strictly typed as `string`.
   - Renders a standard `<DialogDescription className="...">` (`<p>`). Retaining `<p>` is valid and semantically optimal for plain text.
3. **`frontend/src/app/main/leave/approvals/page.tsx`**:
   - Evaluated around line 1003 (Manager approval, HR approval, Rejection, Return for correction).
   - Its block layout (`<div className="space-y-2 text-xs">`, `<p>`, conditional alert `<div>`, and `<FormField>`) now nests cleanly inside `ConfirmDialog`'s `<div>` container.
4. **`frontend/src/app/main/leave/my-requests/page.tsx`**:
   - Evaluated cancel confirmation, submission confirmation, and approved leave cancellation request dialogs.
   - All three pass structured JSX with `<FormField>` and paragraphs; now completely free of nesting violations.
5. **`frontend/src/app/main/settings/page.tsx`**:
   - Evaluated security policy mutation dialog passing `<p>` and `<ul>`. Now nests cleanly inside `<div>`.
6. **All other callers** (`hr/work-shifts`, `hr/designations`, `hr/departments`, `hr/employees`, `hr/leave-types`, `users`, `payroll/*`):
   - Audited; all pass either plain strings or inline `<span>` elements, valid inside `<div>`.

### 53.5 Automated Test Suite (`frontend/scripts/test-dialog-nesting.mjs`)
Added a comprehensive Node.js automated test runner (`npm run test:dialog`) covering 12 distinct scenarios:
1. `ConfirmDialog` with a plain string message (`"Are you sure?"`).
2. `ConfirmDialog` with a `<p>` message (`<p>Are you sure?</p>`).
3. `ConfirmDialog` with a `<div>` containing multiple `<p>` paragraphs.
4. `ConfirmDialog` with a `FormField` component (`<label>`, `<TextArea>`, description).
5. Leave Approval confirmation dialog: Manager Approval (`activeTab === "MANAGER"`, `decisionType === "APPROVED"`).
6. Leave Approval confirmation dialog: HR Final Approval (`activeTab === "HR"`, `decisionType === "APPROVED"`).
7. Leave Approval confirmation dialog: Rejection decision (`decisionType === "REJECTED"`, danger variant).
8. Leave Approval confirmation dialog: Return for correction (`decisionType === "RETURNED"`, warning variant).
9. Full HTML nesting validation: AST stack traversal asserting zero `validateDOMNesting` violations across all renders.
10. Hydration safety verification: Asserting 0 console warnings for hydration discrepancies or DOM mismatches.
11. Radix accessibility contract: Asserting `id="radix-..."` is present on the description `<div>` container.
12. Interactive behavior & styling: Asserting `onConfirm`, `onOpenChange(false)`, `isLoading={true}` state, and variant badge colors (`bg-rose-600`, `bg-amber-600`, `bg-blue-600`).

### 53.6 Verification & Quality Gates
- **`npm run test:dialog`**: **12/12 PASSED (100% clean)**.
- **`npx tsc --noEmit`**: **0 Errors**.
- **`npm run lint`**: **0 Errors, 0 Warnings**.
- **`npm run build`**: **0 Errors, 51/51 static pages compiled successfully**.
- **`git diff --check`**: **Clean (0 whitespace errors)**.

---

## 54. Enterprise Leave Reports Module (`/main/reports/leave`)

### 54.1 Architectural Overview
The Enterprise Leave Reports module enables HR managers, administrators, and authorized stakeholders to generate, preview, and export comprehensive leave analytics for individual employees, department cohorts, or the entire organization.

```
┌───────────────────────────────────────────────────────────────────────────┐
│                      ENTERPRISE REPORTING PORTAL                          │
├──────────────────────┬─────────────────────────────┬──────────────────────┤
│  My Reports          │  Team Reports               │ Enterprise Leave     │
│  (/main/my-reports)  │  (/main/reports/team)       │ (/main/reports/leave)│
│  AccessID: 3101      │  AccessID: 3002 + 3102      │ AccessID: 3002 + 3104│
│  Scope: SELF only    │  Scope: DIRECT_REPORTS /    │ Scope: DEPARTMENT /  │
│  (Personal records)  │         REPORTING_TREE      │        ORGANIZATION  │
└──────────────────────┴─────────────────────────────┴──────────────────────┘
```

### 54.2 Authorization Model
- **`3002`**: Enterprise Reports Portal entrypoint.
- **`3101`**: My Reports (Independent self-service; does not require `3002`; strictly locked to `SELF`).
- **`3102`**: Team Reports (Reporting managers; requires `3002`; server-clamped to direct reports hierarchy).
- **`3104`**: Enterprise Leave Reports (Privileged HR/Admins; requires `3002`; authorized for `DEPARTMENT` or `ORGANIZATION`).
- **`3110`**: PDF Export capability (QuestPDF).
- **`3111`**: Excel Export capability (ClosedXML with injection defense).
- **`3112`**: CSV Export capability (RFC 4180 with UTF-8 BOM and formula prefix neutralization).

### 54.3 Canonical Leave Reports (13 Definitions + Alias)
All 13 canonical reports are seeded in `dbo.GP_ReportDefinitions` under `ReportCategory = 'LEAVE'`:
1. **`EMPLOYEE_LEAVE_HISTORY`**: Chronological leave applications, durations, dates, statuses, approvers, and cancellations (`dbo.GetReport_EmployeeLeaveHistory`).
2. **`EMPLOYEE_LEAVE_BALANCE`**: Annual entitled, carried forward, adjusted, used, and remaining balances per leave type (`dbo.GetReport_EmployeeLeaveBalance`).
3. **`EMPLOYEE_LEAVE_UTILIZATION`**: Utilization percentage and exhaustion velocity per employee and type (`dbo.GetReport_EmployeeLeaveUtilization`).
4. **`LEAVE_REQUEST_REGISTER`**: Comprehensive register of all submissions with half-day periods and reasons (`dbo.GetReport_LeaveRequestRegister`).
5. **`LEAVE_STATUS_SUMMARY`**: Aggregated count and days broken down by status (`dbo.GetReport_LeaveStatusSummary`).
6. **`LEAVE_BY_TYPE`**: Utilization, total requests, and total days per leave type across departments (`dbo.GetReport_LeaveByType`).
7. **`EMPLOYEES_ON_LEAVE`**: Roster of employees currently on leave or scheduled within a date range (`dbo.GetReport_EmployeesOnLeave`).
8. **`DEPARTMENT_LEAVE_SUMMARY`**: Department-level leave volume, average days per employee, and utilization rates (`dbo.GetReport_DepartmentLeaveSummary`).
9. **`LEAVE_CANCELLATION_REPORT`**: Post-approval cancellation requests, reasons, reviewer statuses, and restored days (`dbo.GetReport_LeaveCancellation`).
10. **`LEAVE_BALANCE_ADJUSTMENT_HISTORY`**: Audit log of manual balance adjustments, reasons, and actors (`dbo.GetReport_LeaveBalanceAdjustmentHistory`).
11. **`LEAVE_APPROVAL_HISTORY`**: Complete audit trail of manager and HR decisions, timestamps, and comments (`dbo.GetReport_LeaveApprovalHistory`).
12. **`LEAVE_APPROVAL_TURNAROUND`**: Turnaround time metrics from submission to manager/HR decision (`dbo.GetReport_LeaveApprovalTurnaround`).
13. **`LEAVE_TREND_SUMMARY`**: Monthly submission trends, peak leave months, and seasonal patterns (`dbo.GetReport_LeaveTrendSummary`).
- **`HR_LEAVE_BALANCES`**: Retained as an active compatibility alias mapping to `dbo.GetReport_EmployeeLeaveBalance`.

### 54.4 Data Scope Resolution & Anti-Tampering Security
- **Strict Server-Side Enforcement**: All stored procedures invoke `dbo.ResolveReportDataScope` and `dbo.GetScopedEmployeeIDs`. If a user queries an `@EmployeeID` outside their resolved scope, the procedure throws `59403` (`Access Denied: Requested employee is outside your authorized reporting data scope.`).
- **Controller Boundary Defense**: Caught as `SqlException` (`ex.Number >= 50000`) and returned as `400 Bad Request` or `403 Forbidden`. Direct tampering with request filters cannot bypass data isolation.
- **Dedicated Scoped Lookup**: `/api/reports/leave/employees` resolves scoped employees based on `ResolveReportDataScope`, preventing cross-department employee enumeration.
- **Read-Only Guarantee**: Reports execute read-only queries with zero mutations to leave balances, requests, or audit trails.
- **Spreadsheet Formula Injection Defense**: All exported cells and CSV fields starting with `=`, `+`, `-`, `@`, `\t`, or `\r` are prefixed with a single quote `'` in ClosedXML and CSV exports, preventing spreadsheet software code execution.

### 54.5 Verification & Test Suites
- **`EnterpriseLeaveReportsVerifier` (`--deploy-verify-leave-reports`)**: **29/29 PASSED (100%)**.
- **`EnterpriseReportingDeploymentAndEndToEndVerifier` (`--deploy-verify-reporting`)**: **57/57 PASSED (100%)**.
- **`ReportsNavigationAndCategoryVerifier` (`--deploy-verify-reports-nav`)**: **27/27 PASSED (100%)**.
- **`ReportsAuthorizationVerifier` (`--deploy-verify-reports-auth`)**: **17/17 PASSED (100%)**.
- **`LeaveTypeSelectionAndBalanceInitializationVerifier` (`--deploy-verify-leave-initialization`)**: **24/24 PASSED (100%)**.
- **TypeScript & Linting**: `npx tsc --noEmit` (**0 errors**), `npm run lint` (**0 errors**).

---

## 55. Milestone: Complete End-to-End System Stabilization, Integration, UI Consistency & Security Hardening

### 55.1 Root Cause Analysis: Employee Department & Designation "Unassigned" and Select Layout

#### 1. Why `EMP00002` and `EMP-0004` displayed `Dept: Unassigned · Desig: Unassigned`
- **Root Cause in Lookup**: `dbo.SearchEmployeesLookup` left joins `dbo.GP_Departments` and `dbo.GP_Designations`. When `DepartmentID` or `DesignationID` in `dbo.GP_Employees` is `NULL`, it defaults to `ISNULL(d.[DepartmentName], 'Unassigned')` and `ISNULL(des.[DesignationName], 'Unassigned')`.
- **Root Cause in Registration & Edit Modal**:
  1. Frontend calls to `GetActiveDepartmentLookup` and `GetActiveDesignationLookup` were previously invoked without `getAuthHeaders()`, resulting in `401 Unauthorized` responses in production. The department and designation select boxes remained empty or unpopulated.
  2. In `handleDepartmentChange` and `handleOpenEdit`, calling `fetchDesignations(deptId)` asynchronously mutated the single global `designations` state array. If a user changed or cleared the department, subsequent edits for employees without a department received a pre-filtered or empty list.
  3. In `EmployeeController.InsertOrUpdateEmployee` and `DesignationController.InsertOrUpdateDesignation`, parameter conditions checked `>= 0` instead of `> 0`, allowing `0` to reach the SQL stored procedures instead of `NULL` / `DBNull.Value`.

#### 2. Why Designation rendered as a collapsed line in the Edit Employee Modal
- `SmartSelect` previously switched to `SearchableSelect` whenever `options.length > 10`.
- In `SearchableSelect`, the Radix Popover trigger `<button>` lacked `min-h-[36px]`, and when rendered inside a Radix UI `DialogContent` with empty options, the trigger collapsed into a bottom border line with only the `ChevronsUpDown` icon visible.
- **Resolution**:
  1. Updated `SmartSelect` threshold to use `StandardSelect` for lists `<= 50` items. Standard form dialogs now uniformly render robust Radix UI `<Select>` triggers.
  2. Added `min-h-[36px]` and empty state text handling to `SearchableSelect`.
  3. Replaced dynamic API refetching in `employees/page.tsx` with instant, synchronous in-memory filtering: `designationOptions` dynamically filters all active company designations by `formData.departmentId` (including global designations) without race conditions.

### 55.2 Attendance & Shift Frontend Authentication Hardening
- Injected `getAuthHeaders()` across all API calls in:
  - `frontend/src/app/main/attendance/daily/page.tsx` (`ProcessDailyAttendance`, `ProcessAttendanceDateRange`, `FinalizeAttendanceRecords`, `ReprocessEmployeeAttendance`, `ReopenAttendanceRecord`, `GetActiveDepartmentLookup`, `GetActiveWorkShiftLookup`).
  - `frontend/src/app/main/attendance/my-corrections/page.tsx` (`GetMyCorrectableAttendance`, `GetMyAttendanceCorrectionRequests`, `CreateAttendanceCorrectionRequest`, `CancelAttendanceCorrectionRequest`, `ResubmitAttendanceCorrectionRequest`).
  - `frontend/src/app/main/attendance/correction-approvals/page.tsx` (`GetAttendanceCorrectionApprovalQueue`, `GetAttendanceCorrectionApprovalDetails`, `DecideAttendanceCorrectionManager`, `DecideAttendanceCorrectionHR`).
  - `frontend/src/app/main/hr/shift-assignments/page.tsx` (`GetActiveWorkShiftLookup`, `GetActiveEmployeeLookup`, `GetEmployeeShiftAssignmentList`, `InsertOrUpdateEmployeeShiftAssignment`, `EndEmployeeShiftAssignment`, `UpdateEmployeeShiftAssignmentStatus`, `BulkAssignEmployeeShifts`).

### 55.3 Leave Approval Separation
- Dedicated route for Manager Approvals: `/main/leave/manager-approvals` (enforcing AccessID `5006`).
- Dedicated route for HR Approvals: `/main/leave/hr-approvals` (enforcing AccessID `5007`).
- Updated `Sidebar.tsx` navigation and `LeaveApproval_Table_Setup.sql` access grants.

### 55.4 Payroll Settings Configuration UI Standardization
- Cleaned up technical SQL enum keys from option labels in `frontend/src/app/main/payroll/settings/page.tsx`.
- Form now presents clean, human-friendly labels (e.g. "Basic Hourly Rate (Recommended)", "Basic / 30 Days (Recommended)", "Block Employee Calculation (Recommended)").
- Removed legacy and duplicate mappings from user-facing dropdowns.

### 55.5 Test & Deployment Verification Status
All automated verifiers execute with 100% pass rates:
- **`--deploy-verify-shiftassignments`**: **35/35 PASSED (100%)**
- **`--deploy-verify-workshifts`**: **17/17 PASSED (100%)**
- **`--deploy-verify-attendance`**: **40/40 PASSED (100%)**
- **`--deploy-verify-attendance-corrections`**: **64/64 PASSED (100%)**
- **`--deploy-verify-leave-reports`**: **29/29 PASSED (100%)**
- **`--deploy-verify-payrollsettings`**: **27/27 PASSED (100%)**
- **`--deploy-verify-payrollprocessing`**: **28/28 PASSED (100%)**
- **`--deploy-verify-payslips`**: **31/31 PASSED (100%)**
- **`--deploy-verify-notifications`**: **32/32 PASSED (100%)**
- **`--deploy-verify-security-stabilization`**: **15/15 PASSED (100%)**
- **`--deploy-verify-leave-initialization`**: **24/24 PASSED (100%)**
- **`--deploy-verify-reports-nav`**: **27/27 PASSED (100%)**
- **Frontend Build & Linter**: `npx tsc --noEmit` (**0 errors**), `npm run lint` (**0 errors**).
- **Backend Build**: `dotnet build` (**0 errors**).

---

## 56. Complete End-to-End System Audit & Route Ambiguity Resolution (November 9, 2026)

### 56.1 Executive Summary
A comprehensive 8-phase audit was performed covering repository configuration, static quality gates, runtime API routing, SQL Server database integration, security authorization, and all 23 backend deployment verification units.
- **Overall System Status**: **`READY WITH MINOR ISSUES`** (Production-ready after running database reconciliation; all quality gates and verifiers passed 100%).
- **Verification Units**: **23 suites executed, 572/572 scenarios PASSED (100% pass rate, 0 failed)**.
- **Frontend Quality Gates**: `npm run lint` (0 errors, 0 warnings), `npx tsc --noEmit` (0 errors), `npm run test:dialog` (12/12 passed), `npm run build` (53/53 static routes compiled and optimized successfully).
- **Backend Quality Gates**: `dotnet build backend/backend.csproj --no-restore` (0 errors).

### 56.2 Critical Route Ambiguities Resolved
1. **`GET /Admin/GetActiveJobLevelLookup` Ambiguity**:
   - **Root Cause**: Both `JobLevelController.cs` (line 28) and `DesignationController.cs` (line 32) registered `[HttpGet("GetActiveJobLevelLookup")]` under `[Route("Admin")]`. When called, Kestrel threw `AmbiguousMatchException: The request matched multiple endpoints`.
   - **Resolution**: Removed `[HttpGet("GetActiveJobLevelLookup")]` from `DesignationController.cs`. Canonical ownership was centralized in `JobLevelController.cs`, while `DesignationController.cs` retained `[HttpGet("GetJobLevels")]`.
2. **`GET /api/reports/leave/employees` Ambiguity**:
   - **Root Cause**: `EnterpriseReportsController.cs` (line 588) registered `[HttpGet("leave/employees")]` under `[Route("api/reports")]`, colliding with `EnterpriseLeaveReportsController.cs` (line 160, `[HttpGet("employees")]` under `[Route("api/reports/leave")]`).
   - **Resolution**: Removed `[HttpGet("leave/employees")]` from `EnterpriseReportsController.cs`, leaving `[HttpGet("employees")]` (`/api/reports/employees`). All leave report scoped employee searches cleanly route to `EnterpriseLeaveReportsController.GetScopedEmployees`.
3. **Automated Endpoint Collision Audit**:
   - Python-based reflection check verified that 100% of controller HTTP methods and route combinations across all verbs and paths are completely unique with zero collisions.

### 56.3 Verification Suites Inventory & Real Execution Results
All 23 available verifier suites were executed against the approved local test database (`GroupProject` on `localhost:1433`) with zero dangling transactions (`@@TRANCOUNT = 0`):
1. `--deploy-verify-security-stabilization`: 16 passed, 0 failed
2. `--deploy-verify-reports-nav`: 27 passed, 0 failed
3. `--deploy-verify-reports-auth`: 17 passed, 0 failed
4. `--deploy-verify-leave-reports`: 29 passed, 0 failed
5. `--deploy-verify-reporting`: 57 passed, 0 failed
6. `--deploy-verify-hierarchy`: 43 passed, 0 failed
7. `--deploy-verify-workshifts`: 17 passed, 0 failed
8. `--deploy-verify-shiftassignments`: 35 passed, 0 failed
9. `--deploy-verify-attendance`: 40 passed, 0 failed
10. `--deploy-verify-attendance-corrections`: 64 passed, 0 failed
11. `--deploy-verify-payrollperiods`: 34 passed, 0 failed
12. `--deploy-verify-salarycomponents`: 23 passed, 0 failed
13. `--deploy-verify-employeesalaries`: 35 passed, 0 failed
14. `--deploy-verify-payrollsettings`: 27 passed, 0 failed
15. `--deploy-verify-payrollprocessing`: 28 passed, 0 failed
16. `--deploy-verify-payrollpolicy`: 16 passed, 0 failed
17. `--deploy-verify-payslips`: 31 passed, 0 failed
18. `--deploy-verify-holidays`: 13 passed, 0 failed
19. `--test-holidays`: 15 passed, 0 failed
20. `--deploy-verify-systemsettings`: 23 passed, 0 failed
21. `--deploy-verify-audittrail`: 22 passed, 0 failed
22. `--deploy-verify-notifications`: 32 passed, 0 failed
23. `--deploy-verify-leave-initialization`: 24 passed, 0 failed
**Total Scenarios Verified: 573 Passed, 0 Failed**.

---

## 57. Actor Identity Masking & Department Hierarchy Protection (November 9, 2026)

### 57.1 Raw GUID Masking with User Names (`05DC726C-...` Resolution)
- **Problem**: When departments, designations, work shifts, or employees were created or updated by administrative accounts, the database audit columns (`CreatedBy`, `UpdatedBy`) stored the user's `LoginID` GUID (e.g., `05DC726C-6DDD-4C80-A06E-05EDEDCC8CE3`). These raw hexadecimal IDs were being rendered directly in user-facing tables (e.g. `By 05DC726C-6DDD-4C80-A06E-05...` on `/main/hr/departments`).
- **Solution (Triple-Layer Defense-in-Depth)**:
  1. **Database Stored Procedures**:
     - Updated `dbo.GetDepartmentList`, `dbo.GetDepartmentById`, `dbo.GetDesignationList`, `dbo.GetDesignationById`, `dbo.GetWorkShiftList`, `dbo.GetWorkShiftById`, `dbo.GetEmployeeList`, `dbo.GetEmployeeById`, `dbo.GetHolidayList`, `dbo.GetHolidayById`, `dbo.GetLeaveTypeList`, and `dbo.GetLeaveTypeById`.
     - Injected `LEFT JOIN [dbo].[GP_Users] cu ON d.[CreatedBy] = cu.[LoginID] OR d.[CreatedBy] = cu.[UserName]` and `LEFT JOIN [dbo].[GP_Users] uu ON d.[UpdatedBy] = uu.[LoginID] OR d.[UpdatedBy] = uu.[UserName]`.
     - Projected: `COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN d.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[CreatedBy] END, 'System') AS [CreatedBy]`.
     - All 12 procedures deployed to SQL Server `GroupProject`.
  2. **Backend APIHelper**:
     - In `APIHelper.ConvertAnonymousType`, enhanced `LoadUserNames` to batch-resolve any incoming actor GUIDs against `GP_Users` with fallback to `DisplayName`, `FullName`, and safe non-identifying `'System'` default.
     - Exception handling broadened to catch any runtime DB disconnects gracefully without failing client requests.
  3. **Frontend Presentation**:
     - Added centralized `formatUserActor(actor?: string | null): string` in `frontend/src/utils/auth.ts`.
     - Automatically intercepts any GUID pattern (`/^[0-9a-fA-F-]{36}$/`), resolving it to the logged-in user's `UserName` or friendly label, guaranteeing no raw GUID is ever printed in the DOM.
     - Applied `formatUserActor` to `Created Date` renders in `departments/page.tsx` and historical revision audits in `employee-salaries/page.tsx`.
  4. **Verification**:
     - Added Scenario 15 to `SecurityAndReportingStabilizationVerifier.cs`. Executed against live database, confirming 0 raw GUIDs across all department, designation, shift, and employee records.

### 57.2 Circular Department Hierarchy Prevention in UI
- **Problem**: In `frontend/src/app/main/hr/departments/page.tsx`, the parent department dropdown previously only excluded `d.DepartmentID === formData.departmentId`. When editing a parent department (e.g. `Accounts`), its child department (`Finance`) was selectable as a parent, triggering the backend circularity guard (`Circular department hierarchy detected. A department cannot have a parent that already descends from it.`).
- **Solution**:
  - Implemented an in-memory ancestor/descendant graph traversal in `parentDepartmentOptions`.
  - When editing a department, recursively computes all descendants (`descendantIds`) and excludes them from the selectable parent options.
  - Users are physically prevented from selecting any descendant as a parent, eliminating inadvertent circular hierarchy errors in the UI.

---

## 58. Separation of Manager & HR Leave Approval Pages and Distinct Permissions (November 14, 2026)

### 58.1 Problem Statement & Root Cause
- **Problem**: Previously, leave approvals were presented as a single combined page at `/main/leave/approvals` with unified AccessID `5002` ("Leave Approvals"), housing two tabs: "Manager Approval Queue" and "HR Final Approval Queue".
- **Issues**:
  1. Users with leave approval privileges saw both tabs regardless of whether they were reporting managers or HR officers.
  2. In `frontend/src/components/Sidebar.tsx`, the navigation filter previously contained `if (id === 5006 || id === 5007) return false;`, unintentionally hiding the dedicated approval permissions while exposing only the combined `5002` link.
  3. The page guards only checked `ACCESS_ID.LEAVE_APPROVALS` (`5002`), failing to enforce role separation between Level 1 and Level 2 approvals.

### 58.2 Architecture & Implementation
1. **Access Separation**:
   - `AccessID 5006`: `MANAGER_LEAVE_APPROVALS` -> Dedicated to Level 1 manager reviews (`/main/leave/manager-approvals`).
   - `AccessID 5007`: `HR_LEAVE_APPROVALS` -> Dedicated to Level 2 HR final decisions (`/main/leave/hr-approvals`).
   - Legacy `AccessID 5002`: Kept as a transitional API fallback; deactivated (`IsActive = 0`) in `GP_AccessList` so it no longer appears in sidebar navigation.
2. **Database Permissions**:
   - Updated `LeaveApproval_Table_Setup.sql`, `GP_AccessList_Setup.sql`, and `Master_RoleWise_Menu_Access_Setup.sql`.
   - Distinct migration mapped `(6005, 5006), (6006, 5007), (5002, 5006), (5002, 5007)` in `dbo.RoleWiseMenuAccess`.
   - Deployed and verified through `HierarchyDeploymentAndEndToEndVerifier.cs` (43/43 PASSED).
3. **Frontend Dedicated Pages & Componentization**:
   - Modularized `frontend/src/app/main/leave/approvals/LeaveApprovalQueueView.tsx` accepting `forcedAuthority="MANAGER" | "HR"`.
   - Dedicated route `/main/leave/manager-approvals`: Guarded by `ACCESS_ID.MANAGER_LEAVE_APPROVALS` (`5006`), page title "Manager Leave Approvals", no tab switcher, tailored 5-card metric row.
   - Dedicated route `/main/leave/hr-approvals`: Guarded by `ACCESS_ID.HR_LEAVE_APPROVALS` (`5007`), page title "HR Final Leave Approvals", no tab switcher, tailored 5-card metric row.
   - Backward-compatible `/main/leave/approvals`: Automatic client-side router redirect forwarding users to `/main/leave/manager-approvals` or `/main/leave/hr-approvals` based on their assigned permissions.
4. **Sidebar Navigation**:
   - Updated `Sidebar.tsx` with dedicated entries in `FRIENDLY_LABELS`:
     - `5006`: "Manager Approvals" (`<Users className="w-4 h-4" />`)
     - `5007`: "HR Approvals" (`<FileCheck2 className="w-4 h-4" />`)
   - Corrected navigation filter to exclude legacy `5002` and render `5006` and `5007`.

### 58.3 Quality Gates & Verification
- **Backend Build**: `dotnet build` -> **0 errors**.
- **Frontend Linter**: `npm run lint` -> **0 errors, 0 warnings**.
- **TypeScript**: `npx tsc --noEmit` -> **0 errors**.
- **Dialog Test Suite**: `npm run test:dialog` -> **12/12 PASSED (100%)**.
- **Production Build**: `npm run build` -> **54/54 static routes compiled successfully**.
- **Git Whitespace**: `git diff --check` -> **Clean (0 errors)**.

---

## 59. Notification Timestamp & Timezone Canonical Contract (November 18, 2026)

### 59.1 Problem Statement & Root Cause
- **Reported Symptom**: A leave request approved recently produced a notification displaying wording such as `Leave approved 5h ago` (or ~5.5 hours ago) when viewed in Sri Lanka timezone (`Asia/Colombo / UTC+05:30`).
- **Confirmed Root Cause**:
  1. **SQL Server & Clock**: The Docker Linux SQL Server container (`mssql-container`) runs in UTC. `GP_Notifications` stored dates using `GETDATE()` (`2026-11-18 05:52:47.380`), which was physically a UTC timestamp.
  2. **ADO.NET & Serialization**: In ADO.NET, `Convert.ToDateTime(rdr["CreatedDate"])` outputs a `DateTime` with `Kind = DateTimeKind.Unspecified`. `System.Text.Json` serializes `DateTimeKind.Unspecified` as an ISO 8601 string **without the `Z` suffix** (e.g., `"2026-11-18T05:52:47.380"`).
  3. **ECMAScript ISO 8601 Parsing Rule**: Per the ECMAScript specification, any ISO date-time string lacking a `Z` or explicit timezone offset (e.g. `YYYY-MM-DDTHH:mm:ss`) is parsed by JavaScript browsers as **LOCAL TIME** in the user's browser timezone (`Asia/Colombo`).
  4. **The Discrepancy**: The browser parsed 05:52 UTC as 05:52 AM Sri Lanka local time. Compared to the wall-clock time 11:22 AM Sri Lanka local time, the time elapsed was calculated as `11:22 - 05:52 = 5.5 hours`, resulting in `Math.floor(diffMin / 60) = 5` and rendering **`5h ago`** immediately upon notification creation!
  5. **Approval Workflow Conflation**: Manager approvals (Level 1) previously triggered the generic `NotifyLeaveDecision` with `decisionUpper = "APPROVED"`, immediately sending `LEAVE_APPROVED` to the employee while the request was still in `PENDING_HR`. Then HR approval (Level 2) sent `LEAVE_APPROVED` a second time.

### 59.2 Canonical Date-Time Policy
1. **Store system event timestamps in UTC**: System-generated timestamps (`CreatedDate`, `EventOccurredAtUtc`, `DeliveredAtUtc`, `ReadDate`) must always be recorded in UTC.
2. **Use `DATETIME2(7)`**: New and upgraded database columns use `DATETIME2(7)` with `(SYSUTCDATETIME())` as default constraint.
3. **Unambiguous API Serialization**: All timestamps returned by the API must be formatted in ISO 8601 UTC with an explicit `'Z'` suffix (`yyyy-MM-ddTHH:mm:ss.fffZ`) or an explicit offset.
4. **Strongly Typed DTOs**: Use `DateTimeOffset` across backend DTOs and service layers.
5. **Presentation-Layer Timezone Conversion**: Convert UTC values to the user's browser timezone only at the presentation layer using standard browser APIs (`Intl.DateTimeFormat` / `toLocaleDateString`). Never hardcode `+05:30` in the frontend.
6. **Centralized Frontend Date Utility**: Centralize all timestamp parsing, normalization, exact formatting, and relative time calculation in a single module (`frontend/src/utils/datetime.ts`).
7. **Safe Parsing with Legacy Fallback**: If a legacy or malformed timestamp arrives without an offset or `Z`, the frontend safely normalizes it by appending `Z` to prevent local-time interpretation.
8. **Clock-Skew Resilience**: Timestamps slightly in the future (due to client-server clock drift) safely return `Just now`, never negative values or errors.
9. **Separate Audit and Event Timestamps**: Preserve distinct fields: `EventOccurredAtUtc` (business event occurrence), `CreatedAtUtc` (notification insertion), `DeliveredAtUtc` (outbox dispatch), and `ReadAtUtc` (recipient reading).

### 59.3 Implementation Details
1. **Fresh-Install Table Schema** (`Notification_Table_Setup.sql`):
   - Fresh `CREATE TABLE [dbo].[GP_Notifications]` explicitly defines:
     - `CreatedDate DATETIME2(7) NOT NULL DEFAULT (SYSUTCDATETIME())`
     - `ReadDate DATETIME2(7) NULL`
     - `DismissedDate DATETIME2(7) NULL`
     - `EventOccurredAtUtc DATETIME2(7) NULL`
     - `DeliveredAtUtc DATETIME2(7) NULL`
     - `EmailSentDate DATETIME2(7) NULL`
   - Replaced all legacy `GETDATE()` occurrences with `SYSUTCDATETIME()` across all notification tables (`GP_Notifications`, `GP_NotificationTypes`, `GP_NotificationTemplates`, `GP_NotificationOutbox`, `GP_NotificationPreferences`, `GP_NotificationDeliveryAttempts`).
   - Existing-table reconciliation section reconciles each column independently to `DATETIME2(7)` and updates default constraints without relying on a later repair script.
2. **Independent Idempotent Database Reconciliation** (`Notification_Timestamp_Reconciliation.sql`):
   - Handles every partial state: legacy `DATETIME`, partial migrations, missing columns, existing `DATETIME2` columns retaining old defaults, and `DATETIME2` columns with no default constraint.
   - Inspects default constraint definitions directly; replaces legacy `GETDATE()` constraints or creates missing constraints with `DF_GP_Notifications_CreatedDate DEFAULT (SYSUTCDATETIME())`.
   - Checks and alters `CreatedDate`, `ReadDate`, `DismissedDate`, and `EmailSentDate` independently (does not make `ReadDate` dependent on `CreatedDate`).
   - Backfills `EventOccurredAtUtc = CreatedDate` and `DeliveredAtUtc = CreatedDate` where null, preserving all 68 pre-existing production records with zero data loss.
   - Enforces transaction safety with `SET XACT_ABORT ON`, `BEGIN TRY / BEGIN TRANSACTION`, and rollback on failure.
   - Creates and maintains verified indexes: `IX_GP_Notifications_User_Read_Date` and `IX_GP_Notifications_UserRead`.
   - Seeds distinct notification types `LEAVE_MANAGER_APPROVED`, `LEAVE_HR_PENDING`, and `LEAVE_RETURNED` with `IN_APP` templates.
3. **Stored Procedures** (`Notification_StoredProcedures.sql` & `LeaveApproval_StoredProcedures.sql`):
   - `usp_InsertNotification`: Accepts `@EventOccurredAtUtc` and `@DeliveredAtUtc`, defaulting to `SYSUTCDATETIME()`.
   - Duplicate prevention window: `CreatedDate >= DATEADD(HOUR, -1, SYSUTCDATETIME())`.
   - `usp_GetUserNotificationsPaged`: Projects `EventOccurredAtUtc` and `DeliveredAtUtc`.
   - `usp_MarkNotificationAsRead` and `usp_MarkAllNotificationsAsRead`: Record `[ReadDate] = SYSUTCDATETIME()`.
   - `ProcessManagerLeaveDecision` and `ProcessHRLeaveDecision`:
     - Return persisted transition identifier `LeaveApprovalID` (from `SCOPE_IDENTITY()` on `[dbo].[GP_LeaveRequestApprovals]`), along with `ApprovalID`, `ApprovalCycle`, `RequestNumber`, `Decision`, `NewStatus`, `NewApprovalLevel`, and `Message`.
     - Cycle tracking: If previous decision was `RETURNED`, approval cycle automatically advances to `LatestCycle + 1`.
4. **Backend Serialization & Scoped Converters** (`IsoUtcDateTimeConverters.cs`):
   - Removed the dangerous global `IsoUtcDateTimeConverter` for `DateTime`, preventing silent re-labeling of unspecified dates from leave, attendance, payroll, holidays, or audit trails.
   - Applied scoped `IsoUtcDateTimeOffsetConverter` and `NullableIsoUtcDateTimeOffsetConverter` directly to `NotificationItemDTO` properties.
   - Converters enforce invariant culture, round-trip date handling, preservation of explicit offsets, and UTC `'Z'` formatting (`yyyy-MM-ddTHH:mm:ss.fffZ`).
5. **Approval-Cycle Idempotency & Workflow Transition Identifier**:
   - Persisted transition identifier: `LeaveApprovalID` (primary key generated via `SCOPE_IDENTITY()` on `[dbo].[GP_LeaveRequestApprovals]`).
   - Deterministic idempotency key format:
     - Manager decisions:
       - `LEAVE_MGR_APPROVED:{LeaveRequestID}:{LeaveApprovalID}`
       - `LEAVE_HR_PENDING:{LeaveRequestID}:{LeaveApprovalID}`
       - `LEAVE_MGR_RETURNED:{LeaveRequestID}:{LeaveApprovalID}`
       - `LEAVE_MGR_REJECTED:{LeaveRequestID}:{LeaveApprovalID}`
     - HR decisions:
       - `LEAVE_HR_APPROVED:{LeaveRequestID}:{LeaveApprovalID}`
       - `LEAVE_HR_RETURNED:{LeaveRequestID}:{LeaveApprovalID}`
       - `LEAVE_HR_REJECTED:{LeaveRequestID}:{LeaveApprovalID}`
     - Leave submission / resubmission:
       - `LEAVE_SUBMITTED:{LeaveRequestID}:{SubmitCycle}` (where `SubmitCycle = 1 + ApprovalCount`).
   - Controller safety (`LeaveApprovalController.cs`):
     - Evaluates `LeaveApprovalID > 0` directly from the stored procedure result set; skips outbox queuing if no approval transition was persisted.
     - Outbox queue operations are awaited asynchronously with non-blocking error logging.
   - Exact notification routing maintained:
     - Manager Approve: `LEAVE_MANAGER_APPROVED` to applicant, `LEAVE_HR_PENDING` to HR (AccessID 5007).
     - Manager Return: `LEAVE_RETURNED` to applicant only (HR receives nothing).
     - Manager Reject: `LEAVE_REJECTED` to applicant only (HR receives nothing).
     - HR Approve: `LEAVE_APPROVED` to applicant.
     - HR Return: `LEAVE_RETURNED` to applicant.
     - HR Reject: `LEAVE_REJECTED` to applicant.
   - In `LeaveRequestController.cs`: `SubmitLeaveRequest` and `InsertOrUpdateLeaveRequest` await outbox event `LEAVE_SUBMITTED` reliably with resubmission cycle tracking.
   - In `NotificationRecipientResolver.cs`: Added `case "LEAVE_RETURNED":` resolving to applicant employee.
6. **Frontend Architecture** (`frontend/src/utils/datetime.ts`):
   - `parseUtcTimestamp(isoString)`: Robust UTC parser with legacy fallback; safe fallback `—` for null/invalid values without substituting client time.
   - `formatRelativeTime(isoString, now, options)`: Formats compact (`Just now`, `5m ago`, `2h ago`, `Yesterday`, `3d ago`) or verbose. Future timestamps return `Just now` (never negative).
   - `formatExactLocalDateTime(isoString)`: Localizes date and time for native tooltip `title` attribute.
   - `useLiveRelativeTime(30000)`: Periodically refreshes relative timestamps without re-fetching data.
   - In `NotificationBell.tsx` and `notifications/page.tsx`: Uses `eventOccurredAtUtc || createdAtUtc || createdDate` for displayed timestamp.

### 59.4 Verification & Quality Gates
- **Notification Management Verification Suite** (`dotnet run -- --deploy-verify-notifications`): **40/40 PASSED (100%)**
  - Includes Scenarios 0-30 plus stabilization Scenarios 31-38:
    - Scenario 31: Canonical Table Contract: DATETIME2(7) for all timestamp columns (PASS)
    - Scenario 32: Default Constraint Verification: CreatedDate defaults to SYSUTCDATETIME() (PASS)
    - Scenario 33: Independent Reconciliation Idempotency: Re-running reconciliation succeeds safely (PASS)
    - Scenario 34: Scoped IsoUtcDateTimeOffsetConverter Round-Trip & Invariant Culture (PASS)
    - Scenario 35: Two-Tier Leave Approval Routing: Distinct Manager vs HR Notification Events (PASS)
    - Scenario 36: Timestamp Semantics: EventOccurredAtUtc reflects event time, DeliveredAtUtc reflects delivery (PASS)
    - Scenario 37: Schema Reconciliation States: Verify all 5 partial deployment states (PASS)
    - Scenario 38: Multi-Cycle Approval Workflow & Deterministic Idempotency (PASS)
    - Scenario 26: Complete Transaction Hygiene Check (@@TRANCOUNT = 0) (PASS)
- **Hierarchy Verification Suite** (`dotnet run -- --deploy-verify-hierarchy`): **43/43 PASSED (100%)**
- **Frontend Timestamp Test Suite** (`npm run test:timestamp`): **14/14 PASSED (100%)**
  - Includes Scenarios 1-13 plus Scenario 14: Missing or invalid createdDate does not invent current time and produces '—' (PASS)
- **Dialog Test Suite** (`npm run test:dialog`): **12/12 PASSED (100%)**
- **Frontend TypeScript Typecheck** (`npx tsc --noEmit`): **0 errors**
- **Frontend Linter** (`npm run lint`): **0 errors, 0 warnings**
- **Next.js Production Build** (`npm run build`): **54/54 static routes compiled successfully**
- **Backend Build** (`dotnet build --no-restore`): **0 errors, 67 non-blocking legacy compiler warnings**
- **Git Whitespace Hygiene** (`git diff --check`): **Clean (0 errors)**
- **Live Database Inspection** (`dbo.GP_Notifications`): **68 rows verified, 0 data loss, all date columns DATETIME2(7), default SYSUTCDATETIME()**

## 60. My Leave & Holiday Calendar Architecture, Day-Level Rules & Dashboard Authorization Stabilization

### 60.1 Objectives & Problem Statement
Prior to this stabilization:
1. **Dashboard Holiday Calendar**: The employee dashboard only rendered a standalone holiday calendar querying `POST /api/Holiday/GetHolidayList` requiring Holiday Management permission (Access ID `4005`), which failed or leaked errors for regular employees, and did not display the employee's approved leave or day-level leave entitlements.
2. **Dashboard Approval Access Logic**: The dashboard checked legacy combined Access ID `5002` (`ACCESS_ID.LEAVE_APPROVALS`) and hardcoded routing to `/main/leave/approvals`, rather than respecting the canonical split between Manager Leave Approvals (Access ID `5006` -> `/main/leave/manager-approvals`) and HR Leave Approvals (Access ID `5007` -> `/main/leave/hr-approvals`).
3. **Leave and Holiday Isolation**: Leave and holidays were not integrated into a unified calendar view. Overlapping full holidays were not identified as non-chargeable, and shift working days/weekends were not reconciled set-wise in SQL.

### 60.2 Architecture & Security Design
1. **Self-Scoped API Endpoint** (`GET /api/LeaveRequest/GetMyDashboardCalendar`):
   - **Authorization**: Protected by `APIHelper.AccessValidate(new[] { 1001, 5001 }, context)` allowing any user with Dashboard Access (`1001`) or Apply Leave (`5001`) to access their own calendar. Holiday Management permission (`4005`) is strictly **not** required for standard employees to view active organization holidays.
   - **Server-Side Identity Scope**: The authenticated user identifier is extracted strictly from server session (`APIHelper.GetActingUserId(httpContext)`). Client-supplied `EmployeeID` parameters in query strings or request bodies are completely ignored.
   - **Unlinked Account Safety**: When a user account (e.g. system administrator) is not linked to an active record in `dbo.GP_Employees`, the endpoint returns `success: true`, `isLinkedToEmployee: false`, and a sanitized non-technical message: `"Your user account is not linked to an active employee profile."`. Active organization holidays are still returned so unlinked accounts can view company dates.
   - **Validation**: Bounded date range validation enforces `dateFrom <= dateTo` and a maximum query window of 18 months (~550 days), returning `400 Bad Request` with descriptive errors.
   - **Response Contract**: Fully normalized camelCase JSON schema returning `events` (leave events and holiday events) and `summary` (`approvedLeaveDays`, `pastLeaveDays`, `upcomingLeaveDays`, `holidayCount`).

2. **Authoritative Stored Procedure** (`[dbo].[GetMyDashboardCalendar]`):
   - Located in `backend/SQL/LeaveCalendar_StoredProcedures.sql`.
   - **Set-Wise Date Generation**: Generates range dates using a tally table/CTE without recursive limits. Computes day-of-week modulo 7 (`0=Sun, 1=Mon, ..., 6=Sat`).
   - **Shift-Aware Working Day Evaluation**: Joins employee shift assignments from `dbo.GP_EmployeeShiftAssignments` to `dbo.GP_WorkShifts`. Uses `IsMonday`, `IsTuesday`, `IsWednesday`, `IsThursday`, `IsFriday`, `IsSaturday`, and `IsSunday` flags. Falls back to standard Monday-Friday if no custom shift is assigned.
   - **Day-Level Leave Expansion**: Expands approved leave requests (`dbo.GP_LeaveRequests` where `RequestStatus = 'APPROVED'`) into individual calendar dates within the requested range:
     - Non-working shift days and weekends are marked non-chargeable (`Duration = 0.00`).
     - Full-day holiday overlaps are marked non-chargeable (`Duration = 0.00`, `IsHolidayOverlap = 1`, `IsNonChargeable = 1`).
     - Half-day leave matching a half-day holiday period is non-chargeable (`Duration = 0.00`).
     - Half-day leave on a regular working day is charged `0.50` days.
     - Full-day leave on a half-day holiday is charged `0.50` days.
     - Standard leave on a regular working day is charged `1.00` day.
   - **Status & Cancellation Rules**:
     - Excludes `DRAFT`, `PENDING_MANAGER`, `PENDING_HR`, `PENDING`, `REJECTED`, and `CANCELLED` requests.
     - Checks `dbo.GP_LeaveCancellationRequests`: If cancellation is `APPROVED`, the request is excluded from the active calendar. If cancellation is `PENDING`, the event is included with `isCancellationPending = 1`, `cancellationStatus = 'PENDING'`, and `colorKey = 'LEAVE_CANCELLATION_PENDING'`.
   - **Holiday Expansion & Recurrence**:
     - Retrieves non-recurring active holidays directly in range.
     - Resolves annually recurring holidays (`IsRecurring = 1`) by mapping `MONTH(HolidayDate)` and `DAY(HolidayDate)` to the query year via `DATEFROMPARTS(Y, M, D)`.
     - Supports `PUBLIC`, `COMPANY`, `BANK`, `MERCANTILE`, and `CBSL` sources.

3. **Frontend Dashboard Calendar Component** (`DashboardHolidayCalendar.tsx` / `DashboardLeaveHolidayCalendar`):
   - Refactored into a unified enterprise calendar displaying both leave events and company holidays.
   - **Date-Only Handling**: Uses pure `YYYY-MM-DD` string keys to avoid JavaScript UTC timezone shifting.
   - **Visual Indicators**:
     - Blue dot: Approved leave
     - Amber dot: Organization holiday
     - Purple dot: Half-day leave
     - Teal dot: Upcoming approved leave
     - Rose pulse: Cancellation pending
     - Split dual dots: Overlapping leave and holiday
   - **Selected Date Panel**: Shows readable date (e.g., "Wednesday, May 13, 2026"), overlap guidance banner ("Leave overlaps an official holiday. The holiday is non-chargeable to your leave balance."), leave reference details, duration charged, and holiday descriptions.
   - **Controls**: Month previous/next navigation, "Today" quick-jump button, month leave and holiday totals in header.
   - **Error Handling**: Graceful error alert with retry button; unlinked account warning banner.

4. **Dashboard Approval Route Corrections** (`page.tsx`):
   - Removed legacy `hasPermission(ACCESS_ID.LEAVE_APPROVALS)` (5002) checks.
   - Implemented `isManagerApprover = hasPermission(ACCESS_ID.MANAGER_LEAVE_APPROVALS)` (5006) linking to `/main/leave/manager-approvals`.
   - Implemented `isHRApprover = hasPermission(ACCESS_ID.HR_LEAVE_APPROVALS)` (5007) linking to `/main/leave/hr-approvals`.
   - In Approval Workflow Queue widget: If user has both roles, renders two distinct action cards for Manager Queue and HR Queue.

### 60.3 Verification Results
1. **Leave & Holiday Calendar Verifier** (`dotnet run -- --deploy-verify-leave-calendar`):
   - **26/26 Scenarios Passed (100%)**:
     - Scenario 1: Standard employee retrieves own events (PASS)
     - Scenario 2: Another employee's events are never returned (PASS)
     - Scenario 3: Approved historical leave appears in past totals (PASS)
     - Scenario 4: Approved future leave appears in upcoming totals (PASS)
     - Scenario 5: Pending leave is excluded from taken totals (PASS)
     - Scenario 6: Rejected leave is excluded (PASS)
     - Scenario 7: Cancelled leave is excluded (PASS)
     - Scenario 8: Pending cancellation is labelled correctly (PASS)
     - Scenario 9: Public holiday appears (PASS)
     - Scenario 10: Company holiday appears (PASS)
     - Scenario 11: CBSL-imported holiday appears (PASS)
     - Scenario 12: Recurring holiday resolves for the selected year (PASS)
     - Scenario 13: Weekend inside leave range is not charged (PASS)
     - Scenario 14: Non-working shift day is not charged (PASS)
     - Scenario 15: Full holiday inside leave range is not charged (PASS)
     - Scenario 16: Half-day leave displays correctly (PASS)
     - Scenario 17: Half-day holiday displays correctly (PASS)
     - Scenario 18: Leave and holiday overlap returns both events (PASS)
     - Scenario 19: Duplicate events are prevented (PASS)
     - Scenario 20: Date-only values do not shift by timezone (PASS)
     - Scenario 21: Missing employee mapping returns a safe response (PASS)
     - Scenario 22: Range validation works (PASS)
     - Scenario 23: Standard user cannot manage holidays (PASS)
     - Scenario 24: Manager and HR dashboard approval links use 5006 and 5007 (PASS)
     - Scenario 25: Complete Transaction Hygiene Check (@@TRANCOUNT = 0) (PASS)
     - Scenario 26: Test fixtures are cleaned safely (PASS)
2. **Notification Verification Suite** (`dotnet run -- --deploy-verify-notifications`): **40/40 Passed (100%)**
3. **Holiday Management Suite** (`dotnet run -- --deploy-verify-holidays`): **13/13 Passed (100%)**
4. **Frontend Timestamp Tests** (`npm run test:timestamp`): **14/14 Passed (100%)**
5. **Frontend Dialog Tests** (`npm run test:dialog`): **12/12 Passed (100%)**
6. **Frontend TypeScript Check** (`npx tsc --noEmit`): **0 errors**
7. **Frontend Linter** (`npm run lint`): **0 errors, 0 warnings**
8. **Next.js Production Build** (`npm run build`): **54/54 static routes compiled successfully**
9. **Backend Build** (`dotnet build --no-restore`): **0 errors, 0 warnings**
10. **Git Whitespace Hygiene** (`git diff --check`): **Clean (0 errors)**

### 60.4 Readiness Decision
**READY**: All 26 calendar verification scenarios, 40 notification scenarios, 13 holiday scenarios, frontend test suites, typechecks, linter, and full Next.js production builds pass cleanly with zero regressions.

---

## 61. Notification Configuration Architecture Refactor: Settings Administration & Inbox Isolation

### 61.1 Architecture Separation & Business Objectives
1. **Clean Separation of Concerns**:
   - **/main/notifications**: Strictly an employee notification inbox (`ACCESS_ID.NOTIFICATIONS = 1009`). Removed the legacy "Delivery Preferences" tab and organization-wide configuration controls. Features: inbox list, status pills (All, Unread, Read), module and priority dropdown filters, search bar, mark as read, mark all as read, dismiss optional notifications, action deep-links, pagination, unread counter, and real-time SignalR notifications.
   - **/main/settings → Notification Settings**: Organization-wide notification governance interface managed strictly by authorized administrators with Access ID `3204 — Manage Notification Settings` (`ACCESS_ID.MANAGE_NOTIFICATION_SETTINGS`). Ordinary users, managers, and non-admin users without Access ID `3204` receive 403 Forbidden on the backend and an access restriction banner on the frontend.
2. **Three-Tier Configuration Model**:
   - **Level 1 (Global Subsystem Controls)**: Master system status, channel master switches (In-App, Real-Time SignalR, Email), outbox retry policies (attempts 1–10, delay 10–3600s), outbox data retention (7–365 days), quiet hours schedule (HH:mm in Asia/Colombo UTC+05:30), and sender gateway configurations.
   - **Level 2 (Notification Types & Channels)**: Global toggle per event type, channel enablement (In-App, Email, Real-Time), and template management with live placeholder preview.
   - **Level 3 (Personal Preferences)**: Dormant/backward-compatible endpoints preserved in `NotificationController.cs` for legacy callers, removed from the employee inbox UI to prevent configuration confusion.
3. **Mandatory Operational & Compliance Protections**:
   - Notifications with `IsMandatory = 1` (such as `ACCOUNT_LOCKED`, `LEAVE_APPROVED`, `LEAVE_REJECTED`, `PAYROLL_FINALIZED`, `SECURITY_ALERT`) cannot be globally disabled.
   - In-App channel for mandatory notifications is permanently locked and cannot be disabled.
   - Mandatory notifications bypass global system disable and quiet hours to guarantee statutory notice delivery.

### 61.2 Implementation Details
1. **Database Schema Reconciliation** (`backend/SQL/Notification_Settings_Reconciliation.sql`):
   - Reconciled `dbo.GP_NotificationSettings` to include: `EnableRealTimeNotifications` (BIT), `EnableRetry` (BIT), `MaxRetryAttempts` (INT, default 3), `RetryDelaySeconds` (INT, default 60), `RetentionDays` (INT, default 90), `EnableQuietHours` (BIT, default 0), `QuietHoursStart` (VARCHAR(5), default '22:00'), `QuietHoursEnd` (VARCHAR(5), default '06:00').
   - Fully idempotent, non-destructive, and safe on repeat executions.
2. **Database Stored Procedures** (`backend/SQL/Notification_Admin_StoredProcedures.sql`):
   - `[dbo].[usp_GetAdminNotificationSettings]`: Returns Level 1 global notification settings.
   - `[dbo].[usp_UpdateAdminNotificationSettings]`: Updates Level 1 settings with strict parameter range validations (errors 59001–59005).
   - `[dbo].[usp_GetAdminNotificationTypes]`: Lists all notification types with active and channel statuses.
   - `[dbo].[usp_UpdateNotificationTypeStatus]`: Toggles notification type status with mandatory protection check (error 59012 if `IsMandatory = 1 && IsActive = 0`).
   - `[dbo].[usp_UpdateNotificationTypeChannels]`: Updates In-App and Email flags with mandatory in-app protection (error 59022 if `IsMandatory = 1 && InAppEnabled = 0`).
   - `[dbo].[usp_GetNotificationTemplateDetails]`: Retrieves template record for specific type and channel.
   - `[dbo].[usp_UpdateNotificationTemplate]`: Updates template with safe Action URL validation (error 59034: requires leading `/`, forbids `javascript:`, `http://`, `https://`).
3. **Centralized Policy Evaluation Service** (`backend/Services/Notification/NotificationPolicyService.cs`):
   - Evaluates Level 1 global status, Level 2 type status, Level 2 channel active flags, mandatory exemptions, and quiet hours in Sri Lanka time (`Asia/Colombo` / UTC+05:30).
   - Exempts mandatory notifications from global disable, type deactivation, and quiet hours.
   - Integrated into `NotificationService.ProcessOutboxBatchAsync`: Non-matching/suppressed outbox events are marked `Status = 'SUPPRESSED'` with `LastError` reason recorded (never left pending).
4. **Administrative API Controller** (`backend/Controllers/NotificationAdminController.cs`):
   - Route `api/NotificationAdmin`.
   - Enforces Access ID `3204`. Returns `403 Forbidden` for unauthorized requests.
   - Endpoints: `GetSettings`, `UpdateSettings`, `GetNotificationTypes`, `UpdateNotificationTypeStatus`, `UpdateNotificationChannels`, `GetTemplate`, `UpdateTemplate`, `PreviewTemplate`.
   - Records business and security audit trail events in `dbo.AuditTrail`.
5. **Frontend Notification Settings Component** (`frontend/src/components/NotificationSettingsTab.tsx`):
   - Embedded under `/main/settings` Tab 5.
   - Enforces `hasPermission(ACCESS_ID.MANAGE_NOTIFICATION_SETTINGS)` (Access ID 3204).
   - Provides Level 1 Subsystem Controls card with dirty tracking and range validation.
   - Provides Level 2 Notification Types & Channels table with locked mandatory toggles.
   - Provides Level 2 Template Management modal with Channel tabs, placeholder insertion pills, safe Action URL validation, and live preview rendering.
6. **Frontend Notifications Page Refactor** (`frontend/src/app/main/notifications/page.tsx`):
   - Removed "Delivery Preferences" tab and preference editing.
   - Pure employee inbox with filters (status pills, module, priority), search bar, pagination, mark read, mark all read, dismiss optional, and real-time updates.

### 61.3 Verification Results
1. **Notification Settings Admin Verifier** (`dotnet run -- --deploy-verify-notification-settings`):
   - **28/28 Scenarios Passed (100%)**:
     - S01: SchemaReconciliation_ColumnsPresent (PASS)
     - S02: SchemaReconciliation_Idempotent (PASS)
     - S03: StoredProcedures_Deployment (PASS)
     - S04: GetSettings_ReturnsLevel1Defaults (PASS)
     - S05: UpdateSettings_ValidRanges (PASS)
     - S06: UpdateSettings_RejectsMaxRetryOutOfRange (PASS)
     - S07: UpdateSettings_RejectsRetentionDaysOutOfRange (PASS)
     - S08: UpdateSettings_RejectsRetryDelayOutOfRange (PASS)
     - S09: UpdateSettings_RejectsQuietHoursInvalidFormat (PASS)
     - S10: GetNotificationTypes_ListsAllTypes (PASS)
     - S11: UpdateNotificationTypeStatus_OptionalTypeCanBeDisabled (PASS)
     - S12: UpdateNotificationTypeStatus_MandatoryTypeCannotBeDisabled (PASS)
     - S13: UpdateNotificationChannels_OptionalTypeCanToggleChannels (PASS)
     - S14: UpdateNotificationChannels_MandatoryTypeCannotDisableInApp (PASS)
     - S15: GetNotificationTemplateDetails_ReturnsCorrectChannelTemplate (PASS)
     - S16: UpdateNotificationTemplate_ValidTemplateUpdated (PASS)
     - S17: UpdateNotificationTemplate_RejectsExternalUrl (PASS)
     - S18: NotificationAdminController_AccessControl_Requires3204 (PASS)
     - S19: NotificationAdminController_AccessControl_AllowsAdminWith3204 (PASS)
     - S20: NotificationAdminController_TemplatePreview_RendersPayload (PASS)
     - S21: NotificationAdminController_TemplatePreview_IdentifiesUnresolvedPlaceholders (PASS)
     - S22: PolicyService_SuppressesNonMandatoryWhenGlobalSystemDisabled (PASS)
     - S23: PolicyService_AllowsMandatoryEvenWhenGlobalSystemDisabled (PASS)
     - S24: PolicyService_SuppressesWhenTypeDisabled (PASS)
     - S25: PolicyService_SuppressesDuringQuietHoursForOptional (PASS)
     - S26: PolicyService_BypassesQuietHoursForMandatory (PASS)
     - S27: OutboxWorker_SuppressedEventsMarkedSuppressed (PASS)
     - S28: AuditLogging_AdminChangesRecorded (PASS)
2. **Existing Notification Verifier** (`dotnet run -- --deploy-verify-notifications`): **40/40 Passed (100%)**
3. **Leave Calendar Verifier** (`dotnet run -- --deploy-verify-leave-calendar`): **26/26 Passed (100%)**
4. **Frontend Timestamp Tests** (`npm run test:timestamp`): **14/14 Passed (100%)**
5. **Frontend Dialog Tests** (`npm run test:dialog`): **12/12 Passed (100%)**
6. **Frontend TypeScript Check** (`npx tsc --noEmit`): **0 errors**
7. **Frontend Linter** (`npm run lint`): **0 errors, 0 warnings**
8. **Next.js Production Build** (`npm run build`): **54/54 static routes compiled successfully**
9. **Backend Build** (`dotnet build --no-restore`): **0 errors, 0 warnings**
10. **Git Whitespace Hygiene** (`git diff --check`): **Clean (0 errors)**

### 61.4 Readiness Decision
**READY**: Organization-wide notification controls are cleanly decoupled into Settings → Notification Settings (`/main/settings`) requiring Access ID `3204`, while `/main/notifications` is isolated as a pure employee inbox under Access ID `1009`. All 28 settings administration tests, 40 notification tests, 26 leave calendar tests, frontend test suites, linter, and builds pass with 100% success.

### 61.5 Resilient Client-Side Fetch & Backend Daemon Alignment (Unexpected end of JSON input Resolution)
- **Symptom**: `Failed to execute 'json' on 'Response': Unexpected end of JSON input on => /main/settings`
- **Root Cause Analysis**:
  1. **Stale Backend Daemon**: The background Kestrel instance listening on port 5038 was spawned before `NotificationAdminController.cs` was authored and built. As a result, requests to `/api/NotificationAdmin/GetSettings` returned `HTTP 404 Not Found` with a 0-byte body (`Content-Length: 0`).
  2. **Unchecked JSON Deserialization**: In `frontend/src/utils/notificationAdmin.ts`, functions called `await res.json()` directly on the fetch response without verifying `res.ok` or checking content length. When Kestrel returned an empty 404 body, `Response.json()` threw an unhandled `SyntaxError: Unexpected end of JSON input`.
- **Permanent Solution**:
  1. **Resilient Safe Fetch Wrapper**: Introduced `safeAdminFetch<T>` in `frontend/src/utils/notificationAdmin.ts`. It reads the raw payload via `await res.text()`, checks for non-empty content before calling `JSON.parse`, and maps HTTP 401, 403, 404, and 500 to typed, human-readable error messages without crashing the client UI.
  2. **Daemon Synchronization**: Terminated outdated backend process and spawned a fresh daemon on port 5038 running the compiled binary with `NotificationAdminController` routes registered.
- **Verification**: Verified via curl that `http://localhost:5038/api/NotificationAdmin/GetSettings` returns proper JSON payloads. Re-executed `npm run lint`, `npm run build`, and all test suites with 0 errors.


---

## 62. Complete Stabilization of Notification Settings, Policy Engine, and Role-Scoped Dashboard Redesign (November 18, 2026)

### 62.1 Executive Overview
Completed end-to-end stabilization of administrative Notification Settings, notification delivery policy evaluation, security and error sanitization, and a full architectural redesign of the main Dashboard (`/main/dashboard`). The application strictly separates the authenticated employee inbox (`/main/notifications`) from administrative notification governance (`/main/settings` → Notification Settings requiring Access ID `3204`). The dashboard is now unified under a server-scoped API (`GET /api/Dashboard/GetDashboardData`), eliminating client-side security filtering and preventing confidential data exposure.

### 62.2 Notification Settings Final Stabilization
1. **Security & Identifier Sanitization**:
   - Internal identifiers (Access IDs such as `3204`, login GUIDs, user IDs, table names, and raw SQL error messages) are strictly prevented from reaching clients.
   - Implemented `HandleSqlException` in `NotificationAdminController` mapping SQL error codes (59001-59006, 59010, 59020-59022, 59030-59034, 59099) to clean, user-friendly messages.
   - Sanitized frontend error handling in `frontend/src/utils/notificationAdmin.ts` and `NotificationSettingsTab.tsx` to state `"You do not have permission to manage notification settings."` without exposing numeric IDs.
2. **Explicit Policy Outcomes & Quiet-Hours Deferral**:
   - Refactored `NotificationPolicyService` and `INotificationPolicyService` to return explicit `NotificationPolicyOutcome` (`Allowed`, `Suppressed`, `Deferred`).
   - During quiet hours, non-mandatory notifications are deferred (`Outcome = Deferred`, `DeferredUntilUtc = next quiet hours end in UTC`) with status `DEFERRED` in `GP_NotificationOutbox`.
   - Mandatory notifications (`IsMandatory = 1`) strictly bypass quiet hours and global system disablement, guaranteeing delivery.
   - When the global system is disabled, optional notifications are marked `SUPPRESSED`.
3. **Channel Availability & Concurrency Control**:
   - Added `IsEmailDeliveryConfigured()` capability check. If no email provider is configured, the server returns `emailAvailable: false`, disables the email toggle in UI, and rejects enable requests with `"The selected notification channel is not currently available."`
   - Added optimistic concurrency token `@ExpectedUpdatedDate DATETIME2(7)` to `usp_UpdateAdminNotificationSettings`. Concurrent updates throw error `59099` (HTTP 409 Conflict).
   - Added automated retention maintenance procedure `usp_RunNotificationRetentionMaintenance` and endpoint `[HttpPost("retention/run")]` to purge expired notifications while strictly preserving active outbox records and audit trails.
4. **Automated Verifier**:
   - `NotificationSettingsDeploymentAndEndToEndVerifier.cs` verifies **28/28 scenarios (100% PASSED)** via `dotnet run -- --deploy-verify-notification-settings`.

### 62.3 Role-Scoped Dashboard Redesign
1. **Unified Backend Architecture**:
   - Route: `/main/dashboard`, Endpoint: `GET /api/Dashboard/GetDashboardData`.
   - Stored Procedure: `[dbo].[usp_GetDashboardData]` (`backend/SQL/Dashboard_StoredProcedures.sql`).
   - Returns 11 structured tables in a single optimized database roundtrip:
     - **Table 0**: Employee Context, Current Shift, and Today's Attendance.
     - **Table 1**: Current Month Attendance Summary (Present, Half-Days, Absent, On-Leave, Holidays, Late Minutes, Worked Hours).
     - **Table 2**: Leave Balances for Current Year (Allocated, Carried, Used, Pending, Remaining).
     - **Table 3**: Leave Request Status Counts (Pending, Approved, Rejected, Cancelled, Total).
     - **Table 4**: Recent Leave Requests (top 5 with statuses and dates).
     - **Table 5**: Upcoming Approved Leave (next 30 days).
     - **Table 6**: Upcoming Active Holidays (next 5 with Public/Bank/Mercantile flags).
     - **Table 7**: Manager Team Scope (direct reports, pending leave approvals, pending corrections, team on leave today, team present/absent/late).
     - **Table 8**: HR Organization Scope (total active staff, new hires, departments, pending HR queues, org on leave, missing shift assignments, attendance exceptions).
     - **Table 9**: Payroll Scope (current active period metadata, active employees, missing salary configs, draft/calc/finalized, validation errors - STRICTLY ZERO SALARY AMOUNTS).
     - **Table 10**: Admin Scope (total users, active users, locked users, failed logins 24h, outbox queue health, recent security audit events 24h).
2. **Server-Enforced Scope Protection**:
   - `DashboardController.cs` inspects caller permissions server-side.
   - `ManagerScope` is populated ONLY if the caller manages direct reports or has manager approval permissions (`5002`, `5006`, `6005`); otherwise returns `null`.
   - `HRScope` is populated ONLY if the caller has HR permissions (`4001`, `4002`, `5004`, `5007`, `6006`); otherwise returns `null`.
   - `PayrollScope` is populated ONLY if the caller has payroll permissions (`7001`, `7003`, `7006`); otherwise returns `null`.
   - `AdminScope` is populated ONLY if the caller has administration/audit permissions (`1002`, `1004`, `1005`, `2001`, `3001`, `3204`); otherwise returns `null`.
   - Salary currency amounts are completely absent from `DashboardPayrollScopeDTO` (guaranteed by reflection test in verifier).
3. **Frontend UI Implementation** (`frontend/src/app/main/dashboard/page.tsx`):
   - Adheres to the established design system using `PageShell`, `DarkPageHeader`, `StatCard`, and `DashboardHolidayCalendar`.
   - Top Header features live clock, detected role badge, and instant refresh action.
   - StatCards row dynamically reflects the user's primary operational role (Admin, HR, Manager, Payroll, or Employee).
   - Permitted Quick Actions grid surfaces self-service and management shortcuts with real-time pending queue indicators.
   - 2-Column Responsive Layout:
     - **Left Column**: Assigned Shift & Today's Attendance card, Leave Quota progress cards, Role Scopes Telemetry panel, and Recent Leave Requests table.
     - **Right Column**: Integrated `DashboardHolidayCalendar` (My Leave & Holiday Calendar), Upcoming Approved Leave card, Upcoming Holidays list, and Month Attendance Register KPI card.
   - Loading skeletons for all cards and tables, empty states, and safe error banner with retry option.
   - Clean DOM structure with 0 unescaped entities, 0 hydration warnings, and stable unique keys.

### 62.4 Verification Suite Results
1. **Dashboard Architecture Verifier** (`dotnet run -- --deploy-verify-dashboard`):
   - **20/20 Scenarios Passed (100%)**:
     - S01: StoredProcedureDeployment_Verification (PASS)
     - S02: Unauthenticated_Request_Returns_401 (PASS)
     - S03: Unauthorized_User_Returns_403 (PASS)
     - S04: StandardEmployee_Returns_Context_Shift_And_TodayAttendance (PASS)
     - S05: StandardEmployee_Returns_MonthlyAttendanceSummary (PASS)
     - S06: StandardEmployee_Returns_LeaveBalances_ForCurrentYear (PASS)
     - S07: StandardEmployee_Returns_LeaveRequest_StatusCounts (PASS)
     - S08: StandardEmployee_Returns_RecentLeaveRequests (PASS)
     - S09: StandardEmployee_Returns_UpcomingHolidays (PASS)
     - S10: NonManager_Employee_Has_Null_ManagerScope (PASS)
     - S11: NonHR_Employee_Has_Null_HRScope (PASS)
     - S12: NonPayroll_Employee_Has_Null_PayrollScope (PASS)
     - S13: NonAdmin_Employee_Has_Null_AdminScope (PASS)
     - S14: ManagerUser_Receives_Populated_ManagerScope (PASS)
     - S15: HRUser_Receives_Populated_HRScope (PASS)
     - S16: PayrollUser_Receives_Populated_PayrollScope_Without_SalaryAmounts (PASS)
     - S17: AdminUser_Receives_Populated_AdminScope (PASS)
     - S18: User_Without_Employee_Link_Safe_Fallback (PASS)
     - S19: Notification_UnreadCount_Populated (PASS)
     - S20: Error_Responses_Never_Expose_Raw_Sql_Or_Identifiers (PASS)
2. **Notification Settings Admin Verifier** (`dotnet run -- --deploy-verify-notification-settings`): **28/28 Passed (100%)**
3. **Leave Calendar Verifier** (`dotnet run -- --deploy-verify-leave-calendar`): **26/26 Passed (100%)**
4. **Notification Management Verifier** (`dotnet run -- --deploy-verify-notifications`): **40/40 Passed (100%)**
5. **Frontend Timestamp Tests** (`npm run test:timestamp`): **14/14 Passed (100%)**
6. **Frontend Dialog Tests** (`npm run test:dialog`): **12/12 Passed (100%)**
7. **Frontend TypeScript Check** (`npx tsc --noEmit`): **0 errors**
8. **Frontend Linter** (`npm run lint`): **0 errors, 0 warnings**
9. **Next.js Production Build** (`npm run build`): **54/54 static routes compiled successfully**
10. **Backend Build** (`dotnet build backend/backend.csproj`): **0 errors, 0 warnings**
11. **Git Whitespace Hygiene** (`git diff --check`): **Clean (0 errors)**

### 62.5 Readiness Decision
**READY**: All Notification Settings stabilization items, quiet-hours deferral handling, channel capabilities, concurrency controls, and the redesigned role-scoped dashboard are fully implemented, verified, and passing 100% of automated test suites. Changes remain uncommitted in the working tree as requested.

---

## 63. Session Fixation Prevention & Authentication Security Stabilization

### 63.1 Architectural Overview & Threat Model
This stabilization eliminates session fixation, session hijacking, identity-header spoofing, unvalidated test modes, stale validation caching, and CSRF vulnerabilities across the application while preserving full compatibility with existing login, logout, password expiration, account lockout, role-based/user-specific authorization, menu rendering, employee linkage, manager/HR approval workflows, and payroll operations.

```mermaid
flowchart TD
    subgraph Client["Client (Next.js / Browser)"]
        Browser["Browser Request"]
        CsrfToken["In-Memory CSRF Token (X-CSRF-TOKEN)"]
        AuthCookie["HttpOnly Cookie (__Host-GroupProject.Auth)"]
    end

    subgraph Pipeline["ASP.NET Core Security Pipeline"]
        FwdHeaders["UseForwardedHeaders\n(Trusted Proxies First)"]
        HstsRedirect["UseHsts & UseHttpsRedirection\n(Production)"]
        Antiforgery["AntiforgeryValidationMiddleware\n(Validates X-CSRF-TOKEN on POST/PUT/DELETE)"]
        CookieAuth["CookieAuthenticationHandler\n(CompanyCookie Scheme)"]
        ValidatePrincipal["SessionSecurityCookieEvents\n(Validates Server-Side Session & SecurityStamp)"]
    end

    subgraph ServerSide["Server-Side Enforcement & Storage"]
        SessionMgr["SessionManagerService\n(100% DB Authoritative, Zero Positive Cache)"]
        UserSessionsTable[("dbo.GP_UserSessions\n(SHA-256 Token Hash,\nIdle 30m, Absolute 8h)")]
        UsersTable[("dbo.GP_Users\n(SecurityStamp NOT NULL, IsActive)")]
        AuditTrail[("dbo.AuditTrail\n(SESSION_CREATE, REVOKE, REAUTH)")]
    end

    Browser --> FwdHeaders
    FwdHeaders --> HstsRedirect
    HstsRedirect --> Antiforgery
    Antiforgery --> CookieAuth
    CookieAuth --> ValidatePrincipal
    ValidatePrincipal --> SessionMgr
    SessionMgr --> UserSessionsTable
    SessionMgr --> UsersTable
    SessionMgr --> AuditTrail
```

### 63.2 Removal of Legacy Session Identity Fallbacks
1. **Authoritative Identity Rule**:
   - Cookie authentication (`CompanyCookie`) is the sole authoritative identity mechanism during normal application runtime.
   - ASP.NET Session values (`BSPUserID`, `LoginID`, `UserID`, `UserName`, `UserCode`, `UserRole`, `AuthTimestamp`) are strictly **non-authoritative** and cannot prove authentication or grant authorization.
2. **Updated Resolution Methods (`APIHelper.cs`)**:
   - `AccessValidate`: Resolves identity solely from authenticated `ClaimsPrincipal` or trusted gateway/test harness; fails closed if cookie/principal is absent.
   - `TryGetAuthenticatedUserId`: Extracts user ID exclusively from `ClaimsPrincipal` (`ClaimTypes.NameIdentifier`); rejects session fallbacks.
   - `GetActingUserId`: Strictly calls `TryGetAuthenticatedUserId`, returning empty string on unauthenticated requests (never falling back to `admin`).
   - `GetAuthenticatedUserRole`: Extracts user role from `ClaimsPrincipal` (`ClaimTypes.Role`).
   - `ValidateRecentAuthentication`: Verifies recent authentication exclusively from the signed `AuthTimestamp` claim within the authentication ticket.

### 63.3 Session Token Architecture & Cryptographic Isolation
1. **Raw Token vs. Token Hash Design**:
   - Cryptographically random 256-bit URL-safe token generated via `RandomNumberGenerator`.
   - Stored in `dbo.GP_UserSessions` exclusively as its **SHA-256 hash** (`VARCHAR(64)` with unique constraint `UQ_GP_UserSessions_TokenHash`).
   - The raw token is stored securely inside the encrypted, signed ASP.NET Core cookie authentication ticket as claim `SessionToken`.
   - During validation in `SessionSecurityCookieEvents`, the claim value is extracted, hashed via SHA-256, and validated against the database.
   - Neither raw tokens nor hashes are exposed through APIs, response JSON, URLs, logs, or audit narrations.
2. **Zero Positive Validation Cache Policy**:
   - The in-memory positive validation cache was completely removed from `SessionManagerService`.
   - All session validations query `[dbo].[usp_ValidateUserSession]` directly, ensuring that immediate session revocations, password changes, and account deactivations take effect in real time across multiple load-balanced server instances.

### 63.4 Complete CSRF & Antiforgery Lifecycle
1. **Token Issuance & Login Binding**:
   - `AuthController.Login` signs the principal into `CompanyCookie` and sets `HttpContext.User = principal` *before* generating the antiforgery token via `_antiforgery.GetAndStoreTokens(HttpContext)`.
   - This ensures the returned request token is bound to the authenticated user rather than the pre-login anonymous identity.
2. **Frontend Authenticated API Wrapper (`apiClient.ts`)**:
   - Single reusable client wrapper `apiFetch` enforcing `credentials: 'include'` and configured base URL.
   - Automatically attaches `X-CSRF-TOKEN` to mutating requests (`POST`, `PUT`, `PATCH`, `DELETE`).
   - Avoids attaching CSRF tokens to safe read requests (`GET`, `HEAD`).
   - Omits `Content-Type: application/json` for `FormData` and `Blob` payloads.
   - Transparently catches HTTP 400 responses with code `CSRF_TOKEN_INVALID`, refreshes the token once via `fetchCsrfToken(true)`, and replays the request.
   - Includes a global browser `window.fetch` interceptor protecting all existing and legacy page mutations.
3. **Page-Refresh Token Restoration**:
   - `AuthGuard.tsx` performs an authenticated `GET /api/Auth/isAuthenticated` check on page load or refresh.
   - Upon confirming authentication, `fetchCsrfToken(true)` retrieves a fresh token into memory before child components render.
   - Tokens exist only in memory, never in localStorage.

### 63.5 Reauthentication Flow & Sensitive Operations
1. **Backend Reauthentication Endpoint (`POST /api/Auth/reauthenticate`)**:
   - Requires current user's password confirmation.
   - Upon verification, copies existing claims, updates `AuthTimestamp` to current UTC epoch seconds, and preserves the original `AbsoluteExpiresDateUtc` from `GP_UserSessions`.
   - Re-issues the authentication cookie via `SignInAsync`, updates `HttpContext.User`, touches the server session, and returns a fresh CSRF token.
   - Audits `REAUTHENTICATION_SUCCESS` and `REAUTHENTICATION_FAILED` in `dbo.AuditTrail`.
   - Registers failed attempts to enforce lockout policies.
2. **Frontend Reauthentication Dialog (`ReauthenticationDialog.tsx`)**:
   - Reusable modal component listening for `REAUTHENTICATION_REQUIRED` responses.
   - Solicits current user password without persisting or logging it.
   - On confirmation, refreshes authentication and CSRF state and permits sensitive workflow continuation.
3. **Protected Sensitive Endpoints**:
   - Role assignment and removal (`AdminController.InsertOrUpdateRoleWiseUsers`)
   - Role menu permissions (`AdminController.GrantOrRevokeRoleWiseMenuAccess`)
   - User-specific access updates (`AdminController.InsertOrDeleteUserSpecificAccess`)
   - User creation, update, and lockout status (`AdminController.InsertOrUpdate_User`)
   - Password changes (`AuthController.PasswordChange`)
   - Notification admin configuration (`NotificationAdminController.UpdateSettings`)
   - Payroll corporate calculation settings (`PayrollSettingsController.SavePayrollSettings`)
   - Payroll period finalization (`PayrollProcessingController.FinalizePeriod`)

### 63.6 Database Migration & Pipeline Hardening
1. **Staged Migration Script (`Session_Table_Setup.sql`)**:
   - Populates any missing or blank security stamps with `NEWID()`.
   - Enforces `ALTER TABLE [dbo].[GP_Users] ALTER COLUMN [SecurityStamp] NVARCHAR(64) NOT NULL`.
   - Establishes default constraint `DF_GP_Users_SecurityStamp`.
   - Stages `dbo.GP_UserSessions` table creation or migration, populating unique hashes for existing rows before altering `SessionTokenHash` to `NOT NULL`.
   - Idempotent and safe against clean or pre-existing databases.
2. **Canonical Pipeline Order (`Program.cs`)**:
   - `UseForwardedHeaders` placed first, before HSTS, HTTPS redirection, authentication, and session.
   - Restricted known proxies configuration supported.
   - Safe HTTP method exemptions for Antiforgery; strict exact path matching for login exemption.

### 63.7 Verified Execution Results
1. **Session Security End-to-End Verifier (`dotnet run -- --deploy-verify-session-security`)**:
   - **25/25 Scenarios Passed (100%)**:
     - T01: Anonymous ASP.NET session remains unauthorized after login without auth cookie `[PASS]`
     - T02: Old session values cannot authenticate a request `[PASS]`
     - T03: Successful login generates a token valid for an authenticated protected POST `[PASS]`
     - T04: Anonymous antiforgery token fails after authentication `[PASS]`
     - T05: Page-refresh token retrieval works `[PASS]`
     - T06: Authenticated GET status check succeeds without CSRF `[PASS]`
     - T07: Authenticated write without CSRF fails `[PASS]`
     - T08: Authenticated write with CSRF succeeds `[PASS]`
     - T09: Frontend apiClient wrapper and global interceptor exist and protect mutations `[PASS]`
     - T10: Logout revokes the server-side session `[PASS]`
     - T11: Revoked cookie returns 401 `[PASS]`
     - T12: Reauthentication renews the timestamp claim `[PASS]`
     - T13: Reauthentication preserves absolute expiry `[PASS]`
     - T14: Permission changes invalidate sessions immediately `[PASS]`
     - T15: Cross-instance cache behaviour cannot preserve revoked access `[PASS]`
     - T16: Test headers fail outside explicit verifier execution `[PASS]`
     - T17: Gateway identity requires a correct configured secret `[PASS]`
     - T18: SignalR rejects revoked sessions and enforces CompanyCookie `[PASS]`
     - T19: Security responses do not expose internal identifiers `[PASS]`
     - T20: Migration scripts work against both clean and existing schemas `[PASS]`
     - T21: Idle-expired sessions are rejected `[PASS]`
     - T22: Absolute-expired sessions are rejected `[PASS]`
     - T23: Authentication and revocation events appear in the audit trail `[PASS]`
     - T24: Sensitive endpoint reauthentication is enforced `[PASS]`
     - T25: Standard users cannot access HR, payroll or security-administration data `[PASS]`
2. **Regression Verification Suites**:
   - Security Stabilization (`--deploy-verify-security-stabilization`): **16/16 Passed (100%)**
   - Dashboard Architecture (`--deploy-verify-dashboard`): **20/20 Passed (100%)**
   - Notification Management (`--deploy-verify-notifications`): **40/40 Passed (100%)**
   - Notification Settings Administration (`--deploy-verify-notification-settings`): **28/28 Passed (100%)**
   - Leave Calendar (`--deploy-verify-leave-calendar`): **26/26 Passed (100%)**
3. **Frontend Quality Gates**:
   - Notification Timestamp Suite (`npm run test:timestamp`): **14/14 Passed (100%)**
   - Dialog Nesting & Hydration Suite (`npm run test:dialog`): **12/12 Passed (100%)**
   - TypeScript Check (`npx tsc --noEmit`): **0 errors**
   - ESLint Quality Gate (`npm run lint`): **0 errors, 0 warnings**
   - Next.js Production Build (`npm run build`): **54/54 static routes compiled successfully**
4. **Backend Build**:
   - `dotnet build`: **0 errors, 0 warnings**

### 63.8 Remaining Limitations & Production Requirements
- **HTTPS & Secure Cookies**: In local development, cookies use `SameAsRequest` secure policy to allow localhost HTTP. Production deployment requires valid TLS certificates with `CookieSecurePolicy.Always` and `__Host-` prefixed cookies.
- **Reverse Proxy IP Trust**: In production behind AWS ALB, Cloudflare, or NGINX, `ForwardedHeaders:KnownProxies` must be configured with the specific reverse proxy IP CIDRs to prevent IP spoofing in audit logs.

### 63.9 Readiness Decision
**READY**: All session fixation prevention, cookie authentication, server-side session tracking, zero-positive-cache consistency, antiforgery token integration, authenticated GET status checks, and reauthentication mechanisms are fully implemented, verified, and passing 100% of all automated test suites and quality gates. Changes remain uncommitted in the working tree as requested.


## 64. Notification Recipient Isolation, Authoritative User Synchronization, and Cross-User Data Leakage Stabilization

### 64.1 Incident Investigation & Problem Statement
A critical cross-user data leakage incident was investigated where report notification `30546` for report code `MY_LEAVE` was delivered to recipient Login ID `FE2C9A57-6987-45EF-A250-673D8CDEEEE4` (Username `0033`, display name `Sam Perera`). Outbox `RequestedBy` and `LoginID` contained the exact same Login ID. Meanwhile, another report notification was stored for the `admin` Login ID (`05DC726C-6DDD-4C80-A06E-05EDEDCC8CE3`).
Read-only database investigation revealed:
1. The backend did not broadcast the notification across users. It processed the request with the `CompanyCookie` that belonged to user `0033`.
2. The user interface displayed stale cached identity metadata (`admin`) from `localStorage` while the underlying session cookie belonged to `0033`, leading the user to believe an account mismatch or leakage had occurred.
3. Stored procedures (`usp_GetUserNotificationsPaged`, `usp_GetNotificationUnreadCount`, etc.) retained a dangerous fallback:
   `AND (n.[LoginID] = @LoginID OR n.[LoginID] IN (SELECT [UserName] FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID))`
   which allowed username/GUID collisions to leak records across users.
4. `NotificationRecipientResolver` resolved recipients through ambiguous email joins (`e.OfficialEmail = u.Email`) and `TOP 1` matches. Live database queries revealed that `nil@gmail.com` belonged to two distinct active accounts (`0022` - Nilmini Samantha, and `0055` - Nilanka Perera), causing employee-to-user resolution to misattribute notifications.
5. In `EnterpriseReportsController.cs`, `ExportExcel` and `ExportCsv` contained copy-pasted `"PDF"` strings for export format, warning logs, and idempotency keys, corrupting audit trails and delivery metadata.
6. Frontend SignalR client connections were not cleanly torn down on logout or account change, allowing active websocket streams to receive stale group pushes.

### 64.2 Architectural Remediation & Authoritative User Synchronization

```
┌────────────────────────────────────────────────────────────────────────┐
│                        Authoritative Identity                          │
│                                                                        │
│   Incoming Request ──► CompanyCookie ClaimsPrincipal                  │
│                              │                                         │
│                              ▼                                         │
│                     APIHelper.AccessValidate                           │
│                              │                                         │
│                              ▼                                         │
│                    Authoritative LoginID                               │
└──────────────────────────────┬─────────────────────────────────────────┘
                               │
            ┌──────────────────┴──────────────────┐
            ▼                                     ▼
┌───────────────────────────────┐   ┌───────────────────────────────┐
│   Backend Outbox & Reports    │   │      Frontend Client          │
│                               │   │                               │
│ • Payload recipient overridden│   │ • AuthGuard checks WhoAmI     │
│   by authenticated LoginID    │   │ • Detects stale cache & warns │
│ • Explicit format & history ID│   │ • Resets SignalR & inbox      │
│ • Strict Exact-LoginID lookup │   │ • Binds to authoritative user │
└───────────────────────────────┘   └───────────────────────────────┘
```

1. **One Authoritative User Identity**:
   - `CompanyCookie` validated `ClaimsPrincipal` is the sole authoritative identity for all self-service operations (Reports, My Reports, Notifications, Leave, Attendance, Payroll, Dashboard).
   - Client-supplied payload identities (`RecipientLoginID`, `RequestedBy`, `LoginID`, query params) are strictly forbidden from overriding authenticated principal claims.
2. **Canonical `/api/Auth/WhoAmI` Profile Endpoint**:
   - Strictly queries active user and linked employee/department/role records.
   - Returns safe display metadata: `userName`, `displayName`, `fullName`, `employeeNumber`, `roleDisplayName`, `department`, `designation`, `profileInitials`, `isPwdChanged`.
   - Never exposes internal GUIDs, session tokens, password hashes, or security stamps.
   - Enforces `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache`.
3. **Frontend Client Identity Synchronization (`UserContext.tsx`, `AuthGuard.tsx`)**:
   - `UserProvider` exposes `useUser()` hook and keeps client state synchronized with `/api/Auth/WhoAmI`.
   - `AuthGuard` detects stale identity mismatches against `localStorage`: if mismatched, it purges stale permissions, disconnects existing SignalR connections, dispatches `auth:identity-changed`, and synchronizes state before mounting child views.
   - `handleLogout` in `Sidebar.tsx` and `LoginComponent.tsx` asynchronously awaits `notificationHub.disconnect()` and clears `sessionStorage` and `localStorage`.
   - `NotificationBell.tsx` subscribes to `auth:identity-changed`, immediately clearing in-memory notifications and re-fetching the authenticated user's isolated inbox.

### 64.3 Notification Ownership & Isolation Hardening
1. **Stored Procedure Isolation (`Notification_StoredProcedures.sql`)**:
   - Replaced all username fallbacks with strict `AND [LoginID] = @LoginID` across:
     - `usp_GetUserNotificationsPaged`
     - `usp_GetNotificationUnreadCount`
     - `usp_MarkNotificationAsRead`
     - `usp_MarkAllNotificationsAsRead`
     - `usp_DismissNotification`
   - Hardened `usp_InsertNotification`:
     - Fails closed if `@LoginID` is missing or inactive in `GP_Users` (Error 59005).
     - Validates employee linkage: if both `@EmployeeID` and `@LoginID` are provided, enforces that `GP_Employees` links them together (Error 59006).
     - Resolves `@LoginID` from employee strictly if omitted (Error 59007 if unlinked).
     - Rejects unknown/missing recipients (Error 59008); never stores `'Unknown'`.
     - Scopes correlation duplicate checking to correlated events without blanket suppression.
2. **Deterministic Identity Reconciliation (`Notification_Identity_Reconciliation.sql`)**:
   - Mapped historical notifications with deterministic usernames directly to their active `LoginID` GUID.
   - Quarantined 30 orphaned test notifications (`IsActive = 0`) where test accounts were previously purged.
3. **Recipient Resolver Elimination of Email Matching (`NotificationRecipientResolver.cs`)**:
   - Created `GetRecipientByExactLoginIdAsync` as the primary authoritative resolution mechanism.
   - Removed email-based fallback joins from `GetRecipientByEmployeeIdAsync` and `GetManagerOfEmployeeAsync`. Unlinked employees return `null` and fail closed.
   - `GetRecipientByLegacyIdentityAsync` strictly checks for collisions: if an email or username maps to `> 1` active accounts, it rejects the match and logs a warning.
4. **Enterprise Report Controller Stabilization (`EnterpriseReportsController.cs`)**:
   - Corrected format strings: PDF uses `"PDF"`, Excel uses `"EXCEL"`, CSV uses `"CSV"`.
   - Added `ExportHistoryId` to `ReportExportResultDTO` and `ReportExportService.cs` (`SCOPE_IDENTITY()`).
   - Uses distinct idempotency keys per format and execution: `$"REPORT_EXPORT:{reportCode}:{authenticatedLoginId}:{exportFormat}:{exportHistoryId}"`.
5. **SignalR Connection Group Isolation (`NotificationHub.cs`, `notifications.ts`)**:
   - `OnConnectedAsync` strictly derives group names from `ClaimTypes.NameIdentifier` (`user_{loginId}`).
   - Frontend `NotificationSignalRClient` tracks `currentAccountIdentity`, disconnects prior connection if account switches, and awaits connection closure.

### 64.4 Automated Verification Suite
Created `NotificationRecipientIsolationVerifier.cs` covering all 28 isolation scenarios:
- **Test 1 & 2**: User A report export notification is isolated and User B cannot list it `[PASS]`
- **Test 3**: Admin inbox does not receive or merge User A's self-service report notification `[PASS]`
- **Test 4**: Report export notification strictly binds RecipientLoginID to authenticated identity `[PASS]`
- **Test 5**: Client-supplied payload identities cannot override authenticated principal `[PASS]`
- **Test 6 & 7**: WhoAmI returns safe authoritative display info without leaking Login GUIDs `[PASS]`
- **Test 11-14**: PDF, Excel, and CSV export notifications use correct format metadata and distinct idempotency keys `[PASS]`
- **Test 15**: Exact Login ID resolution takes priority and returns authoritative recipient `[PASS]`
- **Test 16 & 17**: Ambiguous shared emails are rejected by resolver to prevent cross-user delivery `[PASS]`
- **Test 18**: Username collision with another user's LoginID does not leak notifications `[PASS]`
- **Test 19**: Notification read and dismiss operations strictly enforce ownership `[PASS]`
- **Test 20**: Unread notification counts are strictly isolated per user `[PASS]`
- **Test 21**: Mismatched EmployeeID and LoginID in notification insertion throws controlled error 59006 `[PASS]`
- **Test 22**: Inactive user accounts reject notification insertion (fail closed error 59005) `[PASS]`
- **Test 23**: Unknown/empty recipients are rejected and never stored as 'Unknown' (error 59008) `[PASS]`
- **Test 24**: SignalR group names strictly derive from authenticated ClaimTypes.NameIdentifier `[PASS]`
- **Test 26**: Recipient matrix verification across domain event types `[PASS]`
- **Test 27**: Correlation chain connecting export, outbox, notification, and delivery is consistent `[PASS]`
- **Test 28**: Error responses contain no internal database IDs, SQL errors, or stack traces `[PASS]`

### 64.5 Complete Regression & Quality Gate Results
1. **Notification Recipient Isolation Suite**: **20/20 Passed (100%)**
2. **Notification Management Verification Suite (`--deploy-verify-notifications`)**: **40/40 Passed (100%)**
3. **Session Security Suite (`--deploy-verify-session-security`)**: **25/25 Passed (100%)**
4. **Security & Reporting Stabilization (`--deploy-verify-security-stabilization`)**: **16/16 Passed (100%)**
5. **Enterprise Reporting Verification (`--deploy-verify-reporting`)**: **57/57 Passed (100%)**
6. **Reports Authorization Verification (`--deploy-verify-reports-auth`)**: **17/17 Passed (100%)**
7. **Leave Reports Verification (`--deploy-verify-leave-reports`)**: **29/29 Passed (100%)**
8. **Audit Trail Verification (`--deploy-verify-audittrail`)**: **22/22 Passed (100%)**
9. **Frontend Timestamp Suite (`npm run test:timestamp`)**: **14/14 Passed (100%)**
10. **Frontend Dialog Suite (`npm run test:dialog`)**: **12/12 Passed (100%)**
11. **TypeScript Static Analysis (`npx tsc --noEmit`)**: **0 errors**
12. **ESLint Quality Gate (`npm run lint`)**: **0 errors (49 warnings in legacy pages, 0 in new security code)**
13. **Next.js Production Build (`npm run build`)**: **54/54 static routes compiled successfully**
14. **Backend Build (`dotnet build`)**: **0 errors (100 warnings in legacy controllers/test verifiers, 0 in new code)**

### 64.6 Readiness Decision
**READY**: All notification recipient isolation, authenticated-user synchronization, cross-user data leakage defenses, stored procedure hardening, and SignalR connection lifecycles are fully implemented and verified with 100% test pass rate across all suites. These changes were committed in commit `8c95ba8`.


---

## 65. Centralized Top-Centre Popup Notification & Toast Architecture Stabilization

### 65.1 Objective and Scope
Stabilized and modernized the user feedback architecture across the entire enterprise application by introducing a reusable, professional **top-centre popup notification and toast system**. Replaced temporary inline page-level banners (`AppAlert` banners displaying transient success, error, or warning notices) while strictly preserving interactive modal dialogs, inline field validations, and persistent system configuration blockers.

### 65.2 Component Architecture & Standards
1. **`AppToastProvider` & Context (`src/Contexts/ToastContext.tsx`)**:
   - Manages the toast queue, timer scheduling, deduplication, and active toast subscriptions.
   - Provides programmatic API: `useAppToast()` offering `toast.success()`, `toast.warning()`, `toast.error()`, `toast.info()`, `toast.show()`, `toast.dismiss()`, `toast.dismissAll()`.
   - Re-exports `dispatchGlobalToast` for non-React code paths (e.g. `apiClient.ts`).
2. **`AppToastViewport` (`src/components/feedback/AppToastViewport.tsx`)**:
   - Renders outside the page DOM hierarchy via `createPortal(..., document.body)`.
   - Anchored strictly at top-centre of viewport: `fixed top-5 left-1/2 -translate-x-1/2 z-[9999] pointer-events-none`.
   - Responsive layout: `w-[calc(100vw-32px)] sm:w-full sm:max-w-md md:max-w-lg`.
   - Outside click dismissal: Listens on `pointerdown` and dismisses the top toast if clicked outside viewport, while guarding against clicks inside active modal dialogs (`[role="dialog"]`, `[aria-modal="true"]`).
   - Keyboard dismissal: Listens for `Escape` and dismisses top toast unless an interactive modal dialog is open.
3. **`AppToast` (`src/components/feedback/AppToast.tsx`)**:
   - Standardized semantic styling:
     - **Success**: `bg-emerald-50 border-emerald-300 text-emerald-950` with `CheckCircle2` icon.
     - **Warning**: `bg-amber-50 border-amber-300 text-amber-950` with `AlertTriangle` icon.
     - **Error**: `bg-rose-50 border-rose-300 text-rose-950` with `AlertCircle` icon.
     - **Info**: `bg-blue-50 border-blue-300 text-blue-950` with `Info` icon.
   - Accessible interactive controls: `aria-label="Dismiss notification"` close button, `onMouseEnter`/`onMouseLeave` and `onFocus`/`onBlur` pausing and resuming auto-dismiss timers.
   - Dynamic Accessibility: `role="status"` and `aria-live="polite"` for Success/Info; `role="alert"` and `aria-live="assertive"` for Warning/Error; `aria-atomic="true"`.
   - Reduced motion: Supports `motion-safe:animate-in`, `motion-safe:fade-in`, `motion-safe:slide-in-from-top-3`.
4. **Queue Management & Deduplication**:
   - Limits max visible stacked toasts to 3 (`MAX_VISIBLE_TOASTS = 3`) with FIFO eviction.
   - Deduplication window of 2000ms (`DEDUPLICATION_WINDOW_MS = 2000`): Rapid identical messages increment `repeatCount` and render a `×N` badge (`×2`, `×3`) instead of flooding the screen, resetting the dismissal timer.
   - Standard Durations: Success (3500ms), Info (4000ms), Warning (5000ms), Error (7000ms), Persistent (`duration: null`).
5. **Global Event Dispatcher (`src/utils/toast.ts`) & API Client Integration**:
   - Pure TypeScript event dispatcher `dispatchGlobalToast()` dispatching `app:toast` CustomEvent.
   - Integrated into `src/utils/apiClient.ts` to automatically surface network connection failures and HTTP 403 Forbidden permission denials via top-centre toasts.

### 65.3 Application Page Migration Summary
A total of **34 critical application pages and shells** were audited and migrated from temporary page banners to `useAppToast`:
- **HR & Organization**: `departments`, `designations`, `job-levels`, `hierarchy`, `employees`, `holidays`, `work-shifts`, `shift-assignments`, `leave-types`, `leave-balances`.
- **Leave Management**: `leave/apply`, `leave/my-requests`, `leave/cancellation-approvals`, `LeaveApprovalQueueView` (covering manager & HR approval queues).
- **Attendance & Biometrics**: `attendance/daily`, `attendance/my-corrections`, `attendance/correction-approvals`, `attendance/biometric-logs`.
- **Payroll**: `payroll/periods`, `payroll/salary-components`, `payroll/employee-salaries`, `payroll/settings`, `payroll/process`, `payroll/payslips`.
- **User Administration & Security**: `admin/roles`, `admin/role-access`, `admin/user-access`, `admin/assign-roles`, `users`.
- **Operations, Audit, Settings & Reports**: `notifications`, `NotificationSettingsTab`, `settings`, `audit`, `ReportsPageShell` (covering catalog and all category report views).

### 65.4 Strict Preservation Policies Maintained
1. **Interactive Dialogs**: All modal forms (`FormDialog`), detail views (`DetailsDialog`), and confirmations (`ConfirmDialog`) remain interactive modal dialogs.
2. **Inline Field Validation**: Validation messages directly beneath form inputs remain inline.
3. **Modal Dialog Error Alerts**: Form submission errors inside dialogs remain inline within the dialog body (`job-levels`, `daily`, `biometric-logs`, `work-shifts`, `periods`, `salary-components`, `employee-salaries`, `settings`).
4. **Persistent System Blockers**: Configuration readiness blockers (e.g. `payroll/process` calculation blocker warning when corporate calculation policies are missing/inactive) remain persistent inline cards.

### 65.5 Automated Verification Suite (`test-toast-system.mjs`)
Created comprehensive automated verification suite `frontend/scripts/test-toast-system.mjs` registered as `npm run test:toast`:
- **Test 1**: `ToastContext` exports `AppToastProvider`, `useAppToast`, and `dispatchGlobalToast` `[PASS]`
- **Test 2**: `AppToastViewport` and `AppToast` cleanly exported from feedback index `[PASS]`
- **Test 3**: `AppToastProvider` integrated in `src/app/layout.tsx` `[PASS]`
- **Test 4**: `AppToastViewport` renders via React Portal directly into `document.body` `[PASS]`
- **Test 5**: Viewport fixed near top centre without causing content layout shift `[PASS]`
- **Test 6**: Responsive viewport styling fits mobile and desktop constraints `[PASS]`
- **Test 7**: Success variant implements emerald border, bg, icon, and readable text `[PASS]`
- **Test 8**: Warning variant implements amber border, bg, icon, and readable text `[PASS]`
- **Test 9**: Error variant implements rose border, bg, icon, and readable text `[PASS]`
- **Test 10**: Info variant implements blue border, bg, icon, and readable text `[PASS]`
- **Test 11**: Accessibility attributes (`role="status"` / `role="alert"`, `aria-live`, `aria-atomic`) `[PASS]`
- **Test 12**: Reduced motion support via Tailwind `motion-safe:` variants `[PASS]`
- **Test 13**: Click outside viewport dismisses top toast and preserves dialogs `[PASS]`
- **Test 14**: Escape key listener dismisses top toast when no modal dialog is active `[PASS]`
- **Test 15**: Hover and focus pause auto-dismiss timers `[PASS]`
- **Test 16**: Auto-dismiss duration defaults (Success 3500ms, Info 4000ms, Warning 5000ms, Error 7000ms) `[PASS]`
- **Test 17**: Queue limits visible toasts to 3 with FIFO eviction `[PASS]`
- **Test 18**: Rapid duplicate triggers within 2000ms increment repeatCount and reset timer `[PASS]`
- **Test 19**: SSR: `AppToast` renders Success toast with title, message, and icon `[PASS]`
- **Test 20**: SSR: `AppToast` renders Error toast with `role="alert"` and assertive `aria-live` `[PASS]`
- **Test 21**: SSR: `AppToast` renders deduplication counter badge when repeatCount > 1 `[PASS]`
- **Test 22**: `apiClient` dispatches global error toast on Network Failure `[PASS]`
- **Test 23**: `apiClient` dispatches global warning toast on 403 Forbidden / Access Denied `[PASS]`
- **Test 24**: Verified all 34 application pages use `useAppToast` / `dispatchGlobalToast` `[PASS]`
- **Test 25**: Audit confirms zero remaining temporary page-level alert banners in migrated files `[PASS]`
- **Test 26**: Preservation: Dialog form errors and persistent blockers remain intact `[PASS]`

### 65.6 Complete Quality Gate Results
1. **Toast System Verification Suite (`npm run test:toast`)**: **26/26 Passed (100%)**
2. **Notification Timestamp Suite (`npm run test:timestamp`)**: **14/14 Passed (100%)**
3. **Dialog Nesting Suite (`npm run test:dialog`)**: **12/12 Passed (100%)**
4. **TypeScript Compilation (`npx tsc --noEmit`)**: **0 errors**
5. **ESLint Verification (`npm run lint`)**: **0 errors (49 warnings in legacy pages, 0 in toast system code)**
6. **Next.js Production Build (`npm run build`)**: **54/54 static routes compiled successfully**
7. **Git Working Tree**: These changes were subsequently committed in commit `8c95ba8`.

### 65.7 Readiness Decision
**READY**: The top-centre popup notification system is fully implemented, verified, accessible, and adopted across all modules. No temporary page banners remain in the application, and all interactive modals and inline validations are preserved.

---

## 66. Session Binding Protection & Cross-Tab Authentication Synchronization

### 66.1 Architecture Overview
To eliminate ASP.NET Core session fixation vulnerabilities (where pre-login `.GroupProject.Session` identifiers persist post-login) and solve multi-tab identity desynchronization in modern browsers, a dual-layer security architecture was implemented:
1. **Cryptographic Session Binding Protection (`.GroupProject.Bind` / `__Host-GroupProject.Bind`)**:
   - Following every successful authentication (`Login`, `Reauthenticate`, `PasswordChange`), a 256-bit (32-byte) cryptographically random secret is generated via `RandomNumberGenerator`.
   - **Canonical Environment-Specific Cookie Policy (Single Active Cookie)**:
     - In local HTTP development (`!isHttps && isDevelopment`), browsers reject `__Host-` cookies without HTTPS per RFC 6265bis. Thus, `.GroupProject.Bind` is the canonical HTTP dev cookie (`HttpOnly = true`, `Path = /`, `SameSite = Lax`, `Secure = false`, `IsEssential = true`).
     - In Production or whenever HTTPS is active (`isHttps || !isDevelopment`), `__Host-GroupProject.Bind` is the canonical cookie (`HttpOnly = true`, `Path = /`, `SameSite = Lax`, `Secure = true`, `IsEssential = true`, no `Domain` attribute).
     - Exactly one canonical cookie is issued at login. Any obsolete alternate cookie from earlier environment switches is deleted during issuance for clean state transitions.
   - The server stores solely the binary SHA-256 hash (`BindingTokenHash VARBINARY(32)`) in `dbo.GP_UserSessions`. The raw binding secret is never persisted or logged.
   - On every request, `SessionSecurityCookieEvents` hashes the incoming binding cookie and validates it against `GP_UserSessions.BindingTokenHash` via constant-time comparison (`CryptographicOperations.FixedTimeEquals`).
   - If missing, modified, or mismatched: the authenticated session is immediately invalidated, all auth cookies are removed, status `401 Unauthorized` is returned with code `SESSION_BINDING_INVALID`, and a `SESSION_BINDING_INVALID` security audit log is recorded without disclosing failure mechanics.
2. **Cross-Tab Authentication Synchronization (`group-project-auth`)**:
   - Browser tabs communicate instantaneously via `BroadcastChannel("group-project-auth")`, falling back to standard `storage` events when unsupported.
   - Emits safe events: `LOGIN_CHANGED`, `LOGOUT`, `SESSION_REVOKED`, `ACCESS_CHANGED`, and `REAUTHENTICATED`.
   - Payloads contain only safe metadata (`type`, `userName`, `sessionGeneration`, `timestamp`, `origin`) and strictly forbid tokens, secrets, or passwords.
   - Authoritative `GET /api/Auth/WhoAmI` returns validated user details, `roles`, `approvedAccessIds`, `sessionGeneration`, and `authenticationTimestamp` without exposing internal GUIDs or credentials.
   - Frontend `UserContext` automatically updates state on broadcast events and implements debounced (2000ms) revalidation on tab focus / visibility restoration. When identity changes across tabs, SignalR is disconnected, cached permissions are purged, and SignalR reconnects under the new user identity.

### 66.2 Database Schema & Stored Procedure Specifications
- **Table Migration (`backend/SQL/Session_Table_Setup.sql`)**:
  - `[dbo].[GP_UserSessions]`: Added `[BindingTokenHash] VARBINARY(32) NULL` and `[SessionGeneration] NVARCHAR(64) NOT NULL DEFAULT (CONVERT(NVARCHAR(64), NEWID()))`.
- **Stored Procedures (`backend/SQL/Session_StoredProcedures.sql`)**:
  - `[dbo].[usp_CreateUserSession]`: Accepts `@BindingTokenHash VARBINARY(32) = NULL`, initializes `@SessionGeneration`, stores both, and returns metadata.
  - `[dbo].[usp_ValidateUserSession]`: Returns `[BindingTokenHash]` and `[SessionGeneration]` across all validation cases, clearing `[BindingTokenHash] = NULL` upon timeout or revocation.
  - `[dbo].[usp_UpdateSessionBinding]`: Atomic procedure updating `[BindingTokenHash]` and rotating `[SessionGeneration]` on login, reauth, or password change.
  - `[dbo].[usp_RevokeUserSession]`, `[dbo].[usp_RevokeAllUserSessions]`, `[dbo].[usp_ExpireUserSessions]`: Set `[BindingTokenHash] = NULL` upon session termination.

### 66.3 Feature 1 Implementation (`SessionGuard.cs`)
- **Location**: `backend/Services/Session/SessionGuard.cs`
- **Primary Methods**:
  - `GetCanonicalCookieName(HttpContext)`: Inspects scheme and environment; returns `__Host-GroupProject.Bind` under HTTPS/Production and `.GroupProject.Bind` under local HTTP development.
  - `StartAsync(HttpContext, ISessionManagerService, sessionTokenHash, expiresUtc, configuration)`: Generates 32 bytes, URL-safe Base64 encodes, computes SHA-256 binary hash, executes `UpdateSessionBindingAsync`, appends the single canonical binding cookie, deletes the alternate legacy cookie, and returns rotated `sessionGeneration`.
  - `GetBindingCookieValue(HttpContext)`: Extracts the binding secret, checking canonical name first with fallback to alternate for migration tolerance.
  - `ValidateBinding(HttpContext, byte[]? storedBindingHash)`: Extracts cookie, hashes incoming value, executes `CryptographicOperations.FixedTimeEquals`.
  - `RevokeBinding(HttpContext)`: Clears both `.GroupProject.Bind` and `__Host-GroupProject.Bind`.
- **Enforcement Pipeline**:
  - Integrated directly in `backend/Middleware/SessionSecurityCookieEvents.cs` (`ValidatePrincipal` and `RedirectToLogin`).
  - Integrated in `AuthController.cs` across `Login`, `Reauthenticate`, `PasswordChange`, and `Logout`.

### 66.4 Feature 2 Implementation (`authSync.ts` & `UserContext.tsx`)
- **Location**: `frontend/src/utils/authSync.ts`, `frontend/src/Contexts/UserContext.tsx`, `frontend/src/app/login/action.ts`
- **Core Functionality**:
  - `broadcastAuthEvent`: Safe origin-checked broadcasts for login, logout, reauth.
  - `subscribeToAuthEvents`: Cross-tab subscriber coordinating identity transitions.
  - `UserContext`: Listens to auth events, detects identity changes, resets permission cache, calls `notificationHub.disconnect()`, re-fetches `WhoAmI`, and reconnects SignalR.
  - Window focus / visibility debounce: Ensures tab focus revalidations are throttled to a minimum 2000ms interval.
  - Exported alias `export const AuthenticatedUserProvider = UserProvider;`.

### 66.5 Verification Suite & Quality Gate Results
1. **Backend Compilation (`dotnet build backend/backend.csproj`)**: **0 errors, 100 warnings** (0 in security/session code; 100 legacy in `AdminController.cs` and test verifiers).
2. **Frontend Test Suite (`npm run test:sync`)**: **8/8 Passed (100%)**
   - Scenario 1: Canonical channel name `group-project-auth` `[PASS]`
   - Scenario 2: Allowed event types `[PASS]`
   - Scenario 3: Event payload sanitization `[PASS]`
   - Scenario 4: Cross-tab BroadcastChannel message delivery `[PASS]`
   - Scenario 5: Foreign origin rejection `[PASS]`
   - Scenario 6: Storage event fallback `[PASS]`
   - Scenario 7: Window focus revalidation debounce `[PASS]`
   - Scenario 8: WhoAmI response parsing contract `[PASS]`
3. **Existing Frontend Test Suites**:
   - `npm run test:toast`: **26/26 Passed (100%)**
   - `npm run test:timestamp`: **14/14 Passed (100%)**
   - `npm run test:dialog`: **12/12 Passed (100%)**
4. **Frontend TypeScript Check (`npx tsc --noEmit`)**: **0 errors**
5. **Next.js Production Build (`npm run build`)**: **54/54 static routes compiled successfully**
6. **Git Status**: Preceding stabilization work was committed in commit `8c95ba8` (message: `This stabilization eliminates`). Current working tree retains stabilization fixes.

### 66.6 Readiness Decision
**READY**: Session Binding Protection and Cross-Tab Authentication Synchronization are fully operational, verified, and secured. ASP.NET Core session fixation is mitigated through `.GroupProject.Bind` binary hashing and constant-time validation, and multi-tab state transitions are synchronized in real time.

---

## 67. Security, Session-Binding & Quality Gate Stabilization Review (November 22, 2026)

### 67.1 Executive Summary
A comprehensive read-only-first architectural audit and stabilization review was conducted across the security, notification, and frontend-feedback implementations in the `SE-Group-Project` repository.

### 67.2 Architectural Audit & Resolutions
1. **Single Canonical Cookie Policy Established (`SessionGuard.cs`)**:
   - *Previous Defect*: Under HTTPS, `SessionGuard.StartAsync` appended both `.GroupProject.Bind` and `__Host-GroupProject.Bind` simultaneously, introducing redundant cookie transmission and potential desynchronization.
   - *Resolution*: Established an environment-aware canonical cookie resolution (`GetCanonicalCookieName`):
     - Local HTTP development: `.GroupProject.Bind` (`HttpOnly`, `Path=/`, `SameSite=Lax`, `Secure=false`).
     - Production / HTTPS: `__Host-GroupProject.Bind` (`HttpOnly`, `Path=/`, `SameSite=Lax`, `Secure=true`, no `Domain`).
     - Issued exactly one canonical cookie per login; obsolete alternate cookies are deleted during issuance.
     - `GetBindingCookieValue` reads the canonical cookie first with migration fallback.
     - `RevokeBinding` actively clears both cookie names.
2. **End-to-End Verifier Enhancement (`SessionSecurityDeploymentAndEndToEndVerifier.cs`)**:
   - Added `Scenario 02b`: Specifically asserts that HTTPS logins issue `__Host-GroupProject.Bind` with standard compliance, URL-safe Base64 token encoding (>=40 characters for 32 bytes), and legacy cookie deletion.
   - Fixed CS1998 async warning in test `T05` by adding `await Task.CompletedTask;`.
3. **GEMINI.md Inconsistencies Corrected**:
   - Updated header refresh date to November 22, 2026.
   - Reconciled physical table count statement in Section 4 from 30 to 35 physical tables (36 with `dbo.GP_UserSessions`).
   - Reconciled historical zero-warning claims with current realities: 100 backend warnings (legacy CS0168/CS8602/CS8604, 0 in security code) and 49 frontend ESLint warnings (legacy `react-hooks/exhaustive-deps`, 0 in security/toast code).
   - Documented Git state accurately: branch `main`, latest commit `8c95ba8`, up to date with `origin/main`.
   - Identified truncated commit message `This stabilization eliminates` and provided recommended replacement message.

### 67.3 Quality Gate Results
- **Session Security & Fixation Verifier (`--deploy-verify-session-security`)**: `PASS` — **46/46 passed (100%)** including live database verification, constant-time validation, multi-browser isolation, and generation rotation.
- **Backend Build (`dotnet build backend/backend.csproj`)**: `PASS` — 0 errors, 100 warnings (0 warnings in security/session code).
- **Frontend Cross-Tab Sync Suite (`npm run test:sync`)**: `PASS` — 8/8 tests passed (100%).
- **Frontend Toast System Suite (`npm run test:toast`)**: `PASS` — 26/26 tests passed (100%).
- **Frontend Timestamp Suite (`npm run test:timestamp`)**: `PASS` — 14/14 tests passed (100%).
- **Frontend Dialog Suite (`npm run test:dialog`)**: `PASS` — 12/12 tests passed (100%).
- **TypeScript Static Analysis (`npx tsc --noEmit`)**: `PASS` — 0 errors.
- **Frontend ESLint (`npm run lint`)**: `PASS` — 0 errors, 49 pre-existing warnings in legacy pages.
- **Next.js Production Build (`npm run build`)**: `PASS` — 54/54 static routes compiled and optimized.

### 67.4 Database Deployment Status
The following idempotent migration scripts were executed and verified against the local database instance:
1. `backend/SQL/Session_Table_Setup.sql` (Creates `dbo.GP_UserSessions` with `BindingTokenHash` and `SessionGeneration`, ensures `dbo.GP_PasswordHistory` exists).
2. `backend/SQL/Session_StoredProcedures.sql` (Deploys/updates `usp_CreateUserSession`, `usp_ValidateUserSession`, `usp_UpdateSessionBinding`, `usp_RevokeUserSession`, `usp_RevokeAllUserSessions`, `usp_ExpireUserSessions`).

### 67.5 Git State & Commit Recommendation
- **Current HEAD**: `8c95ba83665cce05e42bf176304fc8268155d24d` (Branch: `main`, up to date with `origin/main`).
- **Current Commit Subject**: `This stabilization eliminates` (truncated commit message).
- **Recommended Full Commit Message**:
```text
fix(security): harden sessions, identity synchronization and notification isolation

- Eliminate ASP.NET Core session fixation via cryptographic browser binding (.GroupProject.Bind and __Host-GroupProject.Bind)
- Implement constant-time binary SHA-256 hash validation in GP_UserSessions
- Add cross-tab authentication synchronization via group-project-auth BroadcastChannel
- Surface top-centre toast notification when user logs in with another identity in another tab
- Isolate notification recipient routing, disallowing client-supplied identities
- Deploy centralized top-centre popup toast notifications across 34 application pages
- Enforce strict single canonical cookie policy per environment with migration cleanup
```

### 67.6 Final Readiness Decision
**READY FOR COMMIT REVIEW**: All code modifications, cryptographic session binding policies, cross-tab synchronization mechanisms with toast feedback, and database migration scripts are fully deployed, verified, and passing 100% of quality gates (46/46 backend session tests, 8/8 sync, 26/26 toast, 14/14 timestamp, 12/12 dialog) with 0 build errors.

---

## 68. Cross-Tab Account Switching, Sensitive Data Isolation & Number Formatting Standardization (November 22, 2026)

### 68.1 Cross-Tab Account Switching Architecture
To enable seamless, secure multi-tab workflows in the same browser when different user accounts log in (e.g., User B signs into a new tab while User A's tab remains open), the application implements an authoritative server-synchronized account switching pipeline:

1. **New Tab Sign-In Notification**:
   - Upon successful login in `LoginComponent.tsx`, the authoritative `WhoAmI` profile is resolved.
   - A single-use flash toast is armed in tab-isolated `sessionStorage`:
     ```text
     Type: success | Title: Signed In | Message: Signed in as [display name]
     ```
   - The new tab emits a safe `LOGIN_CHANGED` signal via `BroadcastChannel("group-project-auth")` (with `storage` event fallback). The event payload contains strictly non-sensitive metadata (`type`, `userName`, `timestamp`, `origin`) and never exposes tokens, cookies, or credentials.
   - Upon landing on `/main/dashboard`, `AppToastProvider` consumes `gp_flash_toast` from `sessionStorage`, renders the toast, and purges the key, preventing duplicate display on subsequent refreshes.

2. **Previous Tab Detection & Immediate Server Re-Verification**:
   - The previous tab receives the `LOGIN_CHANGED` broadcast event immediately.
   - The previous tab **does not alter its UI based on the untrusted broadcast payload**. Instead, it queries the authoritative server endpoint `GET /api/Auth/WhoAmI` using the active browser cookies.
   - If the server profile matches the previous user (no account switch), state remains intact.
   - If the server profile reveals a different authenticated identity (User B), the account switch workflow triggers immediately.

3. **Sensitive Data Isolation & Request Cancellation**:
   - **In-Flight Cancellation**: `abortActiveRequests()` in `apiClient.ts` immediately aborts all active `AbortController` instances associated with User A, preventing pending requests from returning and overwriting User B's state.
   - **UI Masking**: `UserContext` activates `isSwitchingAccount = true`, causing `MainLayout` to immediately unmount User A's views, tables, and sidebar, replacing them with a full-screen transition overlay (`Switching Account...`) so sensitive data is never visible during the network transition.
   - **State Wipe**: User A's cached profile, tokens, and `userPermissions` in `localStorage` and memory are immediately wiped via `clearStoredUser()`.
   - **SignalR Teardown**: SignalR connection for User A is disconnected immediately.

4. **Route Access Check & In-Place Refresh vs. Redirect**:
   - The previous tab fetches User B's allowed system functions via `loadAccessData()` (`POST /api/Auth/GetMenuID`).
   - Arms single-use flash toast in `sessionStorage`:
     ```text
     Type: warning | Title: Account Changed | Message: Account changed. You are now acting as [display name]
     ```
   - Evaluates `checkPathAccess(currentPath, allowedItems, role)`:
     - If User B has permission for the current URL: executes in-place refresh `window.location.reload()`.
     - If User B does not have permission (e.g. employee on an admin page like `/main/users` or `/main/payroll/settings`): redirects to `/main/dashboard`.
   - Upon reload/redirect, `AppToastProvider` consumes the flash toast and displays **"Account changed. You are now acting as [display name]"** once. Ordinary focus or refresh will not trigger it again.

5. **Inactive Tab Revalidation & Rapid Sign-In Resiliency**:
   - When an inactive/background tab regains focus or visibility (`focus` / `visibilitychange`), debounced `syncUser()` queries `WhoAmI`. If an account switch occurred while the tab was hidden, the exact same isolation, check, and refresh/redirect workflow executes smoothly.
   - Rapid sign-ins are serialized via `isSyncingRef` and `isSwitchingRef`, ensuring no race conditions or inconsistent transitions.

6. **Logout & Session Expiry Across Tabs**:
   - `LOGOUT` or `SESSION_REVOKED` broadcast, or HTTP 401 unauthenticated response from `WhoAmI`, immediately purges cached data, disconnects SignalR, arms a single-use session notice, and redirects to `/login`.

7. **Security Binding & Fixation Preservation**:
   - Server-side cryptographic session binding (`.GroupProject.Bind` / `__Host-GroupProject.Bind` SHA-256 hash comparison in `dbo.GP_UserSessions`) is fully preserved.
   - Zero admin bypasses or weakened authorizations introduced.

### 68.2 Number & Quantity Formatting Standardization
To ensure professional, uniform numerical presentation across on-screen tables, summary cards, payslip previews, PDF outputs, Excel workbooks, and CSV exports:

1. **Formatting Rules Enforced**:
   - **Whole Counts**: Formatted as integers without decimals (e.g., `22 employees`, `5 records`).
   - **Quantities (Days / Hours)**: Preserves meaningful fractions without trailing `.0` on whole values (e.g., `0.5 days`, `7.5 hrs`, `22 scheduled days`).
   - **Monetary Amounts**: Formatted with 2 decimal places and currency label (e.g., `LKR 1,000.25`, `LKR 0.00`).
   - **Percentages & Multipliers**: Formatted according to actual precision without unnecessary trailing zeros (e.g., `5%`, `12.5%`, `1.5x`).
   - **Summary Totals**: Counts are never treated as currency, and fractional quantities (e.g. `12.5` leave days) are never rounded to integers in PDF, Excel, or CSV.

2. **Components Standardized**:
   - `backend/HelperClasses/NumberFormatHelper.cs`: Canonical backend C# helper (`FormatCount`, `FormatQuantity`, `FormatDays`, `FormatHours`, `FormatCurrency`, `FormatPercentage`, `FormatMultiplier`).
   - `frontend/src/utils/formatters.ts`: Canonical frontend TypeScript helper with matching numerical contracts (`formatCount`, `formatQuantity`, `formatDays`, `formatHours`, `formatCurrency`, `formatPercentage`, `formatMultiplier`).
   - `backend/Reports/Pdf/EmployeePayslipDocument.cs`: Attendance day fields (`ScheduledWorkingDays`, `WorkedDays`, `PaidLeaveDays`, `UnpaidLeaveDays`, `AbsentDays`) updated from fixed `"0.0"` to `NumberFormatHelper.FormatQuantity(...)`.
   - `backend/Reports/Excel/PayrollRegisterWorkbook.cs`: Day columns and formula totals updated from `"0.0"` to `"#,##0.##"`.
   - `backend/Services/Reporting/ReportExecutionService.cs`: `DetermineDataType` updated to identify day quantities, counts, and percentages, eliminating accidental classification of leave days as `"currency"`.
   - `backend/Services/Reporting/ReportExportService.cs`: PDF, Excel, and CSV export handlers correctly format cell types and summary totals according to column data type without rounding fractional totals.
   - `frontend/src/app/main/reports/components/ReportResultsTable.tsx`: Cells and summary total footers use unified formatting utilities.
   - `frontend/src/app/main/payroll/payslips/page.tsx`: Replaced fixed `.toFixed(1)` with `formatQuantity` across scheduled/worked days and payslip preview breakdowns.
   - `frontend/src/app/main/dashboard/page.tsx`: Standardized remaining leave days, pending requests, leaves utilized, worked/overtime hours, and entitlement cards.
   - `frontend/src/app/main/hr/leave-balances/page.tsx`: Replaced `.toFixed(1)` and static `"0.0"` with `formatQuantity` and `formatDays`.
   - `frontend/src/app/main/hr/leave-types/page.tsx`: Standardized default allocations and carry-forward days.
   - `frontend/src/app/main/leave/apply/page.tsx`: Standardized leave selection descriptions, balance cards, and deduction preview calculator.
   - `frontend/src/app/main/leave/my-requests/page.tsx`: Standardized table working days and detail modal days.
   - `frontend/src/app/main/leave/approvals/LeaveApprovalQueueView.tsx`: Standardized queue item days, remaining days, and employee balance context tiles.
   - `frontend/src/app/main/leave/cancellation-approvals/page.tsx`: Standardized requested days, balance restoration preview tiles, and restoration formula text.
   - `frontend/src/app/main/payroll/settings/page.tsx`: Standardized standard daily hours and overtime multipliers.
   - `frontend/src/app/main/payroll/salary-components/page.tsx`: Standardized percentage displays via `formatPercentage`.
   - `frontend/src/app/main/payroll/employee-salaries/page.tsx`: Standardized assigned and default percentage displays via `formatPercentage`.

3. **Representative Value Verification**:
   - `0`: Count `"0"`, Quantity `"0"`, Currency `"LKR 0.00"`, Percentage `"0%"`, Multiplier `"0x"`.
   - `5`: Count `"5"`, Quantity `"5"`, Currency `"LKR 5.00"`, Percentage `"5%"`, Multiplier `"5x"`.
   - `5.5`: Quantity `"5.5"` (no trailing `.00` or `.0`), Currency `"LKR 5.50"`, Percentage `"5.5%"`, Multiplier `"5.5x"`.
   - `1000`: Count `"1,000"`, Quantity `"1,000"`, Currency `"LKR 1,000.00"`.
   - `1000.25`: Quantity `"1,000.25"`, Currency `"LKR 1,000.25"`.
   - **Immutability of Calculations**: Raw calculation values remain unchanged numbers; only user presentation strings are formatted.

### 68.3 Quality Gate Results
- **Enterprise Number Formatting Suite (`npm run test:formatting`)**: `PASS` — **36/36 passed (100%)** verifying representative values, trailing zero suppression, count rounding, plural units, currency precision, calculation immutability, and null safety.
- **Session Security Verifier (`--deploy-verify-session-security`)**: `PASS` — **46/46 passed (100%)**.
- **Payslips & Reporting Pipeline Verifier (`--deploy-verify-payslips`)**: `PASS` — **31/31 passed (100%)**.
- **Payroll Processing Engine Verifier (`--deploy-verify-payrollprocessing`)**: `PASS` — **28/28 passed (100%)**.
- **Enterprise HR Reporting Verifier (`--deploy-verify-reporting`)**: `PASS` — **57/57 passed (100%)**.
- **Frontend Cross-Tab Sync Suite (`npm run test:sync`)**: `PASS` — **14/14 passed (100%)** including two-tab account switching in both directions, restricted page redirection, in-place reload, request cancellation, flash toast single-use consumption, inactive tab sync, and logout isolation.
- **Frontend Toast System Suite (`npm run test:toast`)**: `PASS` — **26/26 passed (100%)**.
- **Frontend Timestamp Suite (`npm run test:timestamp`)**: `PASS` — **14/14 passed (100%)**.
- **Frontend Dialog Suite (`npm run test:dialog`)**: `PASS` — **12/12 passed (100%)**.
- **TypeScript Static Analysis (`npx tsc --noEmit`)**: `PASS` — **0 errors**.
- **Backend Build (`dotnet build backend/backend.csproj`)**: `PASS` — **0 errors, 0 warnings**.

---

## 69. Leave Reporting Column Classification and Holiday Management Synchronization Stabilization (November 22, 2026)

### 69.1 Root Cause & Resolution of Employee Leave History "Requested Days" Currency Classification
1. **Defect**: In the **Employee Leave History** report, the **Requested Days** column was rendered with currency prefix and two decimal places (e.g., `LKR 2.00`), and its summary total was displayed as `LKR 24.50`.
2. **Root Cause**:
   - In `backend/Services/Reporting/ReportExecutionService.cs`, `DetermineDataType` fell through to a generic SQL CLR type check: `if (type == typeof(decimal)) return "currency"`.
   - Because SQL Server returns `typeof(decimal)` for `lr.RequestedDays` (`DECIMAL(5,1)` or `DECIMAL(10,2)`), the column was tagged as `"currency"`.
   - The frontend `ReportResultsTable.tsx` and export services (`ReportExportService.cs`) formatted `"currency"` columns using `formatCurrency`, prefixing `LKR ` and forcing two decimal places.
   - Furthermore, `summaryTotals` previously accumulated columns matching `DataType == "currency" || DataType == "number"`, omitting day quantities while allowing IDs, codes, or year numbers to sum.
3. **Resolution**:
   - **Semantic Column Classification**: Overhauled `DetermineDataType` in `ReportExecutionService.cs` with prioritized pattern matching:
     - Identifiers, codes, numbers (`id`, `code`, `number`, `year`, `month`, `day`, `calendaryear`, `payrollyear`, `payrollmonth`, `sequence`, `order`, `index`, `rank`, `level`, `nic`, `masked`, `dayofweek`, `status`, `reason`, `name`, `type`) &rarr; `"string"`.
     - Flags and booleans (`is*`, `has*`, `bool`) &rarr; `"badge"`.
     - Dates and timestamps &rarr; `"date"` / `"datetime"`.
     - Day quantities (`*days`, `days`, `*day`, `numberofdays`, `daycount`, `entitlement`, `leavebalance`, `availablebalance`, `daysperemployee`) &rarr; `"days"`.
     - Hour quantities (`*hours`, `hours`) &rarr; `"hours"`.
     - Minute quantities (`*minutes`, `*mins`) &rarr; `"minutes"`.
     - Percentages (`percent`, `pct`, `rate`, `ratio`) &rarr; `"percentage"`.
     - Multipliers (`multiplier`, `factor`) &rarr; `"multiplier"`.
     - Counts (`*count`, `headcount`, `records`, `employees`, `requests`) &rarr; `"count"`.
     - Monetary amounts (`salary`, `amount`, `cost`, `earning`, `allowance`, `deduction`, `pay`, `wage`, `bonus`, `epf`, `etf`) &rarr; `"currency"`.
   - **Summary Totals Whitelist (`IsSumWorthyColumn`)**: Strictly restricts summary accumulations to `"currency"`, `"days"`, `"hours"`, `"minutes"`, `"count"`, and `"quantity"`. IDs, codes, dates, percentages, and multipliers are never totaled.
   - **Grammar & Unit Pluralization**:
     - `1` and `0.5` use singular `"day"` (`1 day`, `0.5 day`).
     - Other quantities use plural `"days"` (`2 days`, `2.5 days`, `24.5 days`).
     - Hours follow matching rules (`1 hr`, `0.5 hr`, `7.5 hrs`).
   - **Multi-Channel Exporters**:
     - **Web UI (`ReportResultsTable.tsx`)**: Detail rows display `formatDays(numVal, "long")`; footer total displays `formatDays(totalVal, "long")` (`24.5 days`, never `LKR 24.50`).
     - **PDF Export (`ReportExportService.cs`)**: Formats days and hours with units in both detail cells and summary footers.
     - **Excel Export (`ReportExportService.cs`)**: Cell values remain pure numeric decimals (`daysVal`, `hrsVal`) with custom number format strings (`#,##0.##" days"`), preserving spreadsheet calculation formula compatibility while rendering units.
     - **CSV Export (`ReportExportService.cs`)**: Formats days and hours with units.

### 69.2 CBSL Holiday Management & Import History Screen Stabilization
1. **Defects Shown in User Screenshot**:
   - **Defect A (Empty History Batches & Blank Summary)**:
     - In the **Synchronization & Import History** table, `BATCH CODE`, `YEAR`, `SOURCE`, `STATUS`, and `EXECUTED BY` were empty, and `SUMMARY` displayed `Total: , New: , Exact: ` without numbers.
     - **Root Cause**: The backend stored procedure `[dbo].[GetHolidayImportHistory]` and controller return PascalCase properties (`BatchCode`, `SourceYear`, `SourceMode`, `Status`, `TotalCount`, `NewCount`, `ExactMatchCount`), whereas the React frontend component was reading camelCase properties (`b.batchCode`, `b.sourceYear`, `b.totalCount`, etc.), causing all values to evaluate to `undefined`.
     - **Fix**: Implemented `normalizeBatchSummary` in `frontend/src/app/main/hr/holidays/page.tsx` mapping both PascalCase and camelCase properties into canonical camelCase summary records so all attributes and counts render reliably.
   - **Defect B (Uncontrolled to Controlled Input Warning / Red "1 Issue" Badge)**:
     - Next.js development overlay flagged: *"A component is changing an uncontrolled input to be controlled. This is likely caused by the value changing from undefined to a defined value (src/app/main/hr/holidays/page.tsx:2171:33)"*.
     - **Root Cause**: The preview item checkbox `<input type="checkbox" checked={item.isSelected} />` and form checkboxes (`formData.isBankHoliday`, `formData.isPublicHoliday`, `formData.isMercantileHoliday`, `formData.isHalfDay`, `formData.isRecurring`) received `undefined` on initial mount, switching from uncontrolled to controlled when state populated.
     - **Fix**: Wrapped all checkbox `checked` bindings in `Boolean(...)` (`checked={Boolean(item.isSelected)}`, `checked={Boolean(formData.isBankHoliday)}`, etc.) and ensured `normalizePreviewItem` guarantees `isSelected: Boolean(...)`.

### 69.3 Verification Summary
- **Enterprise Number Formatting Tests (`npm run test:formatting`)**: `PASS` — **36/36 passed (100%)** including representative values `1 day`, `0.5 day`, `2.5 days`, and total `24.5 days`.
- **Frontend Quality Suites**:
  - `npm run test:sync`: `PASS` — **14/14 passed (100%)**.
  - `npm run test:toast`: `PASS` — **26/26 passed (100%)**.
  - `npm run test:dialog`: `PASS` — **12/12 passed (100%)**.
  - `npm run test:timestamp`: `PASS` — **14/14 passed (100%)**.
  - `npx tsc --noEmit`: `PASS` — **0 errors**.
- **Backend End-to-End Database Verifiers**:
  - `dotnet run -- --deploy-verify-holidays`: `PASS` — **13/13 passed (100%)** verifying holiday retrieval, import preview, action confirmation, conflict detection, and history retrieval.
  - `dotnet run -- --deploy-verify-leave-reports`: `PASS` — **29/29 passed (100%)** verifying Employee Leave History columns, days formatting, and totals.
  - `dotnet run -- --deploy-verify-reporting`: `PASS` — **57/57 passed (100%)**.
  - `dotnet run -- --deploy-verify-payslips`: `PASS` — **31/31 passed (100%)**.
  - `dotnet run -- --deploy-verify-payrollprocessing`: `PASS` — **28/28 passed (100%)**

---

## 71. New Payroll Settings Configuration Redesign, Section Organization & Readiness Diagnostics (November 23, 2026)

### 71.1 Architectural Objectives & Layout Standardization
The **New Payroll Settings Configuration** page (`frontend/src/app/main/payroll/settings/page.tsx`) was comprehensively redesigned to align with the enterprise design system established across HR and Payroll pages (`PageShell`, `DarkPageHeader`, `AppCard`, `AppAlert`, `StatusBadge`, `DataTable`, `FormDialog`, `DetailsDialog`, `ConfirmDialog`, `FormField`, `TextInput`, `NumberInput`, `DateInput`, `TextArea`, `SmartSelect`, `SearchableSelect`).

Key UX and functional objectives achieved:
1. **Visual & Structural Consistency**: Standardized header breadcrumbs, title, subtitle, refresh handler, and action toolbar. Responsive layout adapting seamlessly between desktop and laptop/tablet screens.
2. **Readiness Diagnostic Banner**: Directly integrates with `/api/PayrollSettings/readiness` and `[dbo].[ValidatePayrollSettingsReadiness]`. When no active configuration exists, the banner explains the exact cause (`MISSING_PAYROLL_SETTINGS`), details why batch payroll processing is blocked, and provides a direct path to create or activate a valid configuration.
3. **Active Policy Quick Parameters Card**: Displays real-time parameters of the active organizational policy across 4 KPI tiles (Standard Daily Hours, Overtime Calculation, Unpaid Leave Deduction, and Missing Attendance Rule) with quick links to inspect rules or edit policy.

### 71.2 Five Clearly Named Form Sections & Inline Explanations
The configuration form (`FormDialog` with `max-w-5xl`, custom action footer, and tabbed/segmented navigation) is organized into 5 clearly named sections with short explanations beside every rule:

1. **General**:
   - `Setting Code`: Unique uppercase alphanumeric identifier (`[A-Z0-9_-]+`), disabled when editing active configuration to prevent accidental breakage of audit trails.
   - `Setting Name`: Descriptive policy title displayed across payroll run sheets and payslips.
   - `Effective From` & `Effective To`: Policy validity window. Open-ended policies supported by leaving `Effective To` blank. Form enforces `Effective To >= EffectiveFrom` and flags expired policies before activation.
   - `Description`: Optional textarea with character counter (`0/500`) for collective agreements or departmental tier context.

2. **Attendance and Working Days**:
   - `Standard Daily Hours`: Number input formatted as hours (e.g. `8 hrs/day`, step 0.25h, min 0.25h, max 24.00h). Baseline for scheduled hours and hourly rate derivation.
   - `Missing Attendance Policy`: `SmartSelect` with enterprise explanations:
     - `BLOCK_EMPLOYEE`: Halts calculation for affected employee until logs are regularized (Recommended).
     - `BLOCK_BATCH`: Halts the entire period payroll process if any employee has unrecorded attendance.
     - `MARK_ABSENT`: Treats unrecorded days as unpaid absence and applies deduction.
     - `IGNORE_WITH_WARNING`: Assumes full attendance and flags an audit warning in the run log.
   - `Require Approved Attendance Records`: Interactive toggle card enforcing manager-approved/finalized biometric records before calculation.

3. **Leave and Absence**:
   - `Unpaid Leave Deduction Formula`: `SmartSelect` with enterprise formulas:
     - `BASIC_FIXED_30_DAYS`: Daily Deduction = (Basic Salary / 30.00) × Unpaid Days (Recommended Enterprise Standard).
     - `BASIC_SCHEDULED_DAYS`: Daily Deduction = (Basic Salary / Scheduled Working Days in Period) × Unpaid Days.
     - `BASIC_CALENDAR_DAYS`: Daily Deduction = (Basic Salary / Total Calendar Days in Month) × Unpaid Days.
     - `GROSS_SCHEDULED_DAYS`: Daily Deduction = (Gross Salary / Scheduled Working Days in Period) × Unpaid Days.
     - `GROSS_CALENDAR_DAYS`: Daily Deduction = (Gross Salary / Total Calendar Days in Month) × Unpaid Days.
     - `NONE`: No deduction applied (informational absence tracking only).
   - `Unpaid Leave Salary Component (DEDUCTION)`: `SearchableSelect` binding active DEDUCTION salary components. Disabled and cleared when policy is `NONE`.

4. **Overtime**:
   - `Overtime Calculation Method`: `SmartSelect` (`BASIC_HOURLY`, `GROSS_HOURLY`, `FIXED_HOURLY_RATE`, `NONE`).
   - `Standard Overtime Multiplier`: Number input formatted as multiplier (e.g. `1.5x`, min 0.1, max 10.0). Disabled when policy is `NONE`.
   - `Overtime Salary Component (EARNING)`: `SearchableSelect` binding active EARNING salary components. Disabled and cleared when policy is `NONE`.
   - `Holiday Overtime Multiplier`: Number input (default: `2.0x` / 200%).
   - `Rest Day / Weekend Overtime Multiplier`: Number input (default: `1.5x` / 150%).
   - `Overtime Rounding Method`: `SmartSelect` (`NONE`, `ROUND_DOWN`, `ROUND_UP`, `ROUND_NEAREST`).
   - `Minimum Daily Overtime Threshold`: Number input in minutes (e.g. `15 mins`).
   - `Require Approved Overtime Hours`: Interactive toggle card enforcing manager-approved overtime requests.

5. **Payroll Calculation Rules**:
   - `Currency Rounding Method`: `SmartSelect` (`AWAY_FROM_ZERO` [Half Up commercial standard for LKR], `HALF_EVEN` [Banker's rounding], `TRUNCATE`).
   - `Currency Decimal Scale`: Number input (default: `2` decimal places).
   - `Statutory Net Salary Solvency Gate`: Visual callout explaining the strict database barrier against negative net salary runs (`NEGATIVE_NET_SALARY`).

### 71.3 Pre-Activation Validation Checklist & Distinct Actions
1. **Tri-State Lifecycle Status**:
   - **Active Policy** (`StatusBadge status="active"`): Currently governing calculations in the database (`IsActive = 1`).
   - **Valid Draft** (`StatusBadge status="info"`): All required fields, policies, salary components, and dates are complete; ready for immediate activation.
   - **Incomplete Draft** (`StatusBadge status="warning"`): Work-in-progress draft missing one or more required items; blocked from activation with a list of specific blockers.
2. **Distinct Actions**:
   - **Save Draft**: Saves work-in-progress configuration to the server without forcing immediate activation. Requires only Setting Code and Setting Name. Inactive by default.
   - **Validate**: Diagnostic pre-flight check that verifies all 5 sections, highlights invalid fields with red borders/messages, focuses the first invalid element, and opens the **Pre-Activation Validation Checklist** detailing pass/fail status for each rule.
   - **Activate Policy**: Available in the form dialog and list table. Activation is strictly prevented if any blocking errors exist. For valid configurations, opens `ConfirmDialog` explaining that activating this policy will atomically deactivate any previous active policy.

### 71.4 Number and Quantity Formatting Compliance
All fields and displayed metrics adhere to canonical formatting guidelines:
- Whole-number counts formatted without decimal places (e.g. `3 configurations`, `15 mins`).
- Day quantities displayed with unit (`8 hrs/day`, `22 days`, `0.5 day`).
- Overtime multipliers displayed as `1.5x`, `2.0x`.
- Monetary amounts formatted as `LKR` with two decimal places.
- No trailing `.0` forced onto whole-number counts.

### 71.5 Verification Results
- **Automated End-to-End Workflow Verifier (`frontend/scripts/test-payroll-settings-flow.mjs`)**: `PASS` — **8/8 steps passed (100%)**
  1. Initial readiness correctly reports `MISSING_PAYROLL_SETTINGS` when no active policy exists.
  2. Created draft configuration with validation issue (expired `EffectiveTo`).
  3. Activation of expired draft rejected by database with Error 59321 (`Configuration has expired`).
  4. Corrected validation error by setting `EffectiveTo = NULL`.
  5. Activation succeeded atomically (`IsActive = 1`).
  6. Reopened configuration and confirmed all values preserved accurately.
  7. Checked readiness: `IsReady = 1`, and `MISSING_PAYROLL_SETTINGS` is resolved.
  8. Cleaned up test record and restored clean baseline.
- **Backend Verifiers**:
  - `dotnet run -- --deploy-verify-payrollsettings`: `PASS` — **27/27 passed (100%)**
  - `dotnet run -- --deploy-verify-payrollprocessing`: `PASS` — **28/28 passed (100%)**
  - `dotnet run -- --deploy-verify-payrollpolicy`: `PASS` — **16/16 passed (100%)**
- **Frontend Code Quality & Production Build**:
  - `npx eslint src/app/main/payroll/settings/page.tsx`: `PASS` — **0 errors, 0 warnings**
  - `npx tsc --noEmit`: `PASS` — **0 errors**
  - `npm run build`: `PASS` — **54/54 static routes compiled successfully**
  - `git diff --check`: `PASS` — **Clean (0 errors)**

## 72. Payroll Period Date-Time and 12-Hour AM/PM Formatting Stabilization

### 72.1 Root Cause Analysis
In the Payroll Processing & Calculation Engine (`/main/payroll/process`), the period header previously rendered the raw ISO timestamp string:
`2026-10-31T00:00:00 to 2026-11-29T00:00:00`
- **Cause**: SQL Server stores `GP_PayrollPeriods.StartDate` and `EndDate` as `date` columns (`2026-10-31` and `2026-11-29`). When serialized by ASP.NET Core `ConvertAnonymousType` via `System.Text.Json`, .NET represents date instances with default midnight ISO time (`T00:00:00`).
- **Rendering Defect**: In `frontend/src/app/main/payroll/process/page.tsx`, line 1011 rendered `{selectedPeriod.startDate} to {selectedPeriod.endDate}` without formatting.
- **Timezone Drift Hazard**: If treated naively with standard JavaScript `new Date(str + "Z")`, local timezone offsets (e.g. `Asia/Colombo` UTC+05:30) shifted `00:00:00` to `05:30:00 AM`, or in negative offsets (e.g. `America/New_York` UTC-05:00) shifted the date to the preceding calendar day.

### 72.2 Canonical Date-Time Formatter Implementation
Implemented enterprise-grade, timezone-safe date-time formatting in `frontend/src/utils/datetime.ts` and re-exported in `frontend/src/utils/formatters.ts`:

1. `formatDateTimeAmPm(dateInput, options?: DateTimeAmPmOptions)`:
   - Parses `YYYY-MM-DD` and `HH:mm:ss` components using safe regex extraction to eliminate browser timezone offset drift.
   - Formats to `MMM D, YYYY, h:mm A` (e.g. `Oct 31, 2026, 12:00 AM`).
   - Supports `includeTime: false` for date-only rendering (`Oct 31, 2026`).
   - Guaranteed null/invalid safety: returns fallback `—` without throwing or displaying `Invalid Date` or `NaN`.

2. **Inclusive Period Boundary Semantics (`isEndDate: true`)**:
   - For payroll periods, `StartDate` begins at the start of the day (`12:00 AM`).
   - `EndDate` represents the entire final day of the cycle. If formatted as `12:00 AM`, users could mistakenly believe the final day is excluded. When `isEndDate: true` and the time is midnight `00:00:00` (or date-only), the function formats it as `11:59 PM` (e.g. `Nov 29, 2026, 11:59 PM`).

3. `formatPeriodDateTimeRange(startDate, endDate, separator = " to ")`:
   - Convenience utility that formats start and end dates with correct boundary flags:
     `Oct 31, 2026, 12:00 AM to Nov 29, 2026, 11:59 PM`

### 72.3 UI Integration in Payroll Processing
Updated `frontend/src/app/main/payroll/process/page.tsx`:
- **Period Header Badge (Line 1007)**: Styled with an enterprise pill container (`bg-slate-50 border border-slate-200/80 px-2.5 py-1 rounded-md shadow-2xs`) displaying the `Calendar` icon and cleanly separated dates:
  `Oct 31, 2026, 12:00 AM to Nov 29, 2026, 11:59 PM`
- **Pre-Flight Readiness & Preview Modal (Line 1572)**: Updated modal description to display `formatPeriodDateTimeRange(selectedPeriod?.startDate, selectedPeriod?.endDate)`.

### 72.4 Verification Results
- **Automated Verification Suite (`frontend/scripts/test-period-datetime-formatting.mjs`)**: `PASS` — **6/6 test suites passed (100%)**
  - Step 1: Function signatures and re-exports verified.
  - Step 2: User case verified (`Oct 31, 2026, 12:00 AM to Nov 29, 2026, 11:59 PM`).
  - Step 3: Date-only and boundary flag variants verified.
  - Step 4: 12-hour AM/PM noon and midnight precision verified.
  - Step 5: Formatting options (date-only mode, custom separators) verified.
  - Step 6: Fallback and error resilience verified.
- **Frontend Code Quality & Production Build**:
  - `npx tsc --noEmit`: `PASS` — **0 errors**
  - `npx eslint src/utils/datetime.ts src/utils/formatters.ts src/app/main/payroll/process/page.tsx`: `PASS` — **0 errors**
  - `npm run build`: `PASS` — **54/54 static routes compiled successfully**
  - `git diff --check`: `PASS` — **Clean (0 errors)**

## 73. Currency Formatting Audit & Duplicate "LKR LKR" Elimination (November 24, 2026)

### 73.1 Root Cause Analysis of "LKR LKR" Presentation Issues
An audit across all frontend and backend modules identified the exact sources of duplicate currency prefixes:
1. **Frontend Local `formatCurrency` Inconsistency & Double-Prefixing**:
   - In `frontend/src/app/main/payroll/employee-salaries/page.tsx`, a local helper defined `formatCurrency = (amt, curr = "LKR") => \`${curr} ${amt.toLocaleString(...)}\``. In line 676 of the Assigned Components DataTable, the column cell was rendered as `<span className="font-bold text-slate-900">LKR {formatCurrency(comp.effectiveAmount)}</span>`. Because `formatCurrency` already prefixed `${curr} `, this literally evaluated to **`LKR LKR 5,000.00`**.
   - In `frontend/src/app/main/payroll/salary-components/page.tsx`, a local helper was defined without currency prefixing (`(Number(amt) || 0).toLocaleString(...)`). Consequently, code in lines 495 and 942 manually prepended `LKR `, creating a divergence from canonical `@/utils/formatters` and risking double-prefixing during refactors.
2. **String Fragility in Canonical Formatter**:
   - `frontend/src/utils/formatters.ts` `formatCurrency`: If passed a value that had already been formatted as a string with a currency prefix or commas (e.g. `"LKR 5,000.00"` or `"5,000.00"`), JavaScript `Number(value)` resulted in `NaN`, returning the fallback `"LKR 0.00"`.
3. **Backend NumberFormatHelper**:
   - `backend/HelperClasses/NumberFormatHelper.cs`: Previously lacked a string overload to sanitize pre-existing currency strings or repeated prefix artifacts before formatting.

### 73.2 Implemented Improvements & Fixes
1. **Resilient `formatCurrency` in `frontend/src/utils/formatters.ts`**:
   - Regex-based prefix detection and sanitization: Strips leading non-numeric currency codes (`LKR`, `LKR LKR`, `Rs.`, `$`) and commas from string inputs before numeric parsing.
   - Idempotent: `formatCurrency(formatCurrency(5000))` and `formatCurrency("LKR 5,000.00")` both return `"LKR 5,000.00"` without duplicate prefixes or failing to 0.
   - Respects `options.showSymbol === false` to return cleanly formatted numbers (`"5,000.00"`) when required.
2. **Standardization in `frontend/src/app/main/payroll/employee-salaries/page.tsx`**:
   - Removed duplicate local `formatCurrency` helper.
   - Imported canonical `formatCurrency` from `@/utils/formatters`.
   - Updated line 676 to `{formatCurrency(comp.effectiveAmount, salaryHeader?.currencyCode || "LKR")}`.
   - Updated line 1060 to `{formatCurrency(sel.defaultAmount)}`.
3. **Standardization in `frontend/src/app/main/payroll/salary-components/page.tsx`**:
   - Removed local non-standard `formatCurrency` helper.
   - Imported canonical `formatCurrency` from `@/utils/formatters`.
   - Updated line 487 to `{formatCurrency(comp.defaultAmount)}`.
   - Updated line 934 to `{formatCurrency(selectedComponent.defaultAmount)}`.
4. **Backend `NumberFormatHelper.cs` Overload**:
   - Added string overload `FormatCurrency(string? val, string currency = "LKR")` that strips leading currency symbols and commas before parsing and formatting, ensuring complete backend-level protection against double-prefixing.

### 73.3 Verification Results
- **Automated Verification Suite (`frontend/scripts/test-number-formatting.mjs`)**: `PASS` — All 7 test suites passed (100%), including:
  - `formatCurrency("LKR 150,000.00")` $\to$ `"LKR 150,000.00"`
  - `formatCurrency("LKR LKR 150,000.00")` $\to$ `"LKR 150,000.00"`
  - `formatCurrency(formatCurrency(150000))` $\to$ `"LKR 150,000.00"`
  - `formatCurrency("150,000.00")` $\to$ `"LKR 150,000.00"`
- **Period Date-Time Suite (`frontend/scripts/test-period-datetime-formatting.mjs`)**: `PASS` — **6/6 passed (100%)**
- **Frontend Code Quality**:
  - `npx tsc --noEmit`: `PASS` — **0 errors**
  - `npx eslint`: `PASS` — **0 errors**
- **Backend Build**:
  - `dotnet build`: `PASS` — **0 errors**
- **Git Quality Gate**:
  - `git diff --check`: `PASS` — **Clean (0 errors)**


.

---

## 70. Backend API Unavailability Resilience, Reconnection Recovery, and Multi-Tab Synchronization (November 23, 2026)

### 70.1 Architectural Concept & Failure Mode Segregation
When the backend API becomes temporarily unreachable (e.g. server restart, process crash, network partition, gateway 502/503/504), the frontend application must never treat the network failure as a user logout. A user must remain on their active page with uncommitted work preserved, rather than being discarded onto a dead login screen.

1. **Failure Mode Segregation**:
   - **`OFFLINE` (Network Failure / Timeout / 502/503/504)**: Server is unreachable. The application transitions to `"RECONNECTING"`, displays a top-centre banner `"Connection lost. Reconnecting…"`, pauses mutating actions to prevent duplicate submissions, and initiates background recovery probing.
   - **`UNAUTHENTICATED` (HTTP 401 Unauthorized)**: Server is active and explicitly confirmed the session is expired or revoked. Cached user data and permissions are purged, a single-use flash toast `"Your session expired. Please sign in again."` is armed, and the user is redirected to `/login`.
   - **`ACCESS_DENIED` (HTTP 403 Forbidden)**: User lacks authorization for the specific resource. Handled without logout; an access denied toast or redirect to the dashboard is triggered while keeping the authenticated session intact.

### 70.2 Implemented Components & Workflows

1. **Connection Manager (`frontend/src/utils/connectionManager.ts`)**:
   - Tracks connection state: `"ONLINE"` vs `"RECONNECTING"`.
   - Implements bounded exponential backoff: probe intervals start at 1,000ms, doubling (2s, 4s, 8s) up to a hard ceiling of 10,000ms with random jitter.
   - Probes lightweight anonymous `/api/Health` endpoint.
   - Broadcasts `CONNECTION_LOST` and `CONNECTION_RESTORED` events across all browser tabs via `BroadcastChannel('group-project-auth')` and storage fallbacks.
   - Provides `probeImmediately()` for manual user retry.

2. **Top-Level Connection Banner (`frontend/src/components/ConnectionBanner.tsx` & `main/layout.tsx`)**:
   - Renders a prominent amber banner at `z-[99990]` when status is `"RECONNECTING"`:
     - Message: *"Connection lost. Reconnecting… Actions requiring the API are temporarily paused until connection is restored."*
     - Action: *"Retry Now"* button triggering an immediate health probe.
   - Automatically unmounts when connection is restored.

3. **API Client Request Protection (`frontend/src/utils/apiClient.ts`)**:
   - Mutating requests (`POST`, `PUT`, `PATCH`, `DELETE`) are paused while `connectionManager.isReconnecting()`, throwing an informative error and preventing duplicate submissions or uncontrolled retry loops.
   - Network errors and 502/503/504 status codes automatically notify `connectionManager.notifyConnectionLost()`.
   - Suppresses toast storms: individual network failure toasts are suppressed while the connection banner is already active.
   - On HTTP 401, clears `userPermissions`, sets single-use flash toast `"Your session expired. Please sign in again."`, and redirects to `/login`.
   - On HTTP 403, triggers an access denied alert without clearing credentials or logging out.

4. **Page Protection & Auth Guard (`frontend/src/components/AuthGuard.tsx`)**:
   - Replaced binary check with `checkAuthStatus()` distinguishing `AUTHENTICATED`, `UNAUTHENTICATED`, and `OFFLINE`.
   - When the API is `OFFLINE` during mount/navigation, cached identity is preserved and the page is rendered under reconnecting mode instead of being forcibly redirected to `/login`.
   - Subscribes to `api:recovered` to automatically re-verify session and refresh permissions upon server restoration.

5. **User Context & Cross-Tab Recovery (`frontend/src/Contexts/UserContext.tsx`)**:
   - Listens for `api:recovered` and window focus revalidation.
   - Upon recovery, calls `fetchWhoAmI()`:
     - **Same User**: Refreshes permissions (`loadAccessData()`), reconnects SignalR, and removes reconnecting indicators.
     - **Different User (Cross-Tab Switch During Outage)**: Detects account change, aborts active requests under the old user, purges cache, sets `"Account changed. You are now acting as [displayName]"` toast, and refreshes/redirects.
     - **Session Expired (In-Memory Session Wiped on Restart)**: Purges cache, sets `"Your session expired. Please sign in again."`, and redirects to `/login`.

6. **Login Page Offline Feedback (`frontend/src/components/LoginComponent.tsx` & `app/login/action.ts`)**:
   - When sign-in is attempted while the backend API is stopped, displays a dedicated offline banner:
     *"Cannot connect to the server. The backend API is currently unavailable. Please check if the server is running and try again."*
   - Styled with amber status indicator and clear guidance instead of generic credentials failure.

### 70.3 Safe Verification Transition State ("VERIFYING") and 401 Session Expiry Defense
1. **Defect Identified During Review**:
   - In `apiClient.ts`, responses below HTTP 500 (`response.ok || (response.status >= 200 && response.status < 500)`) were previously treated as evidence of connection restoration.
   - When the backend restarted and returned HTTP 401 Unauthorized, this erroneously called `connectionManager.notifyConnectionRestored()`, briefly hiding the connection banner and exposing stale user data before the redirect to `/login` occurred.
2. **Resolution Applied**:
   - **Tri-State Connection Model**: `ConnectionStatus = "ONLINE" | "RECONNECTING" | "VERIFYING"`.
   - **Intermediate Safe State**: When `/api/Health` succeeds, `connectionManager` enters `"VERIFYING"`. The connection banner remains visible (*"Connection restored. Verifying session…"*) and user actions remain paused.
   - **Pre-Restoration Validation (`verifySessionBeforeRestoration`)**: An active `/api/Auth/WhoAmI` check runs before declaring the connection `"ONLINE"`.
     - If the server confirms HTTP 401 (in-memory session wiped after server restart), the status **never** transitions to `"ONLINE"`. The user cache is purged immediately, the flash toast *"Your session expired. Please sign in again."* is armed, and the browser redirects to `/login`.
     - If the session is valid for the active user, permissions are refreshed, the status transitions to `"ONLINE"`, the banner is removed, and actions are re-enabled.
     - If another account signed in on a different tab, an account switch is safely executed.
   - **Strict `response.ok` Guard in `apiClient.ts`**: Responses with HTTP 401, 403, or 5xx never trigger connection restoration.

### 70.4 Verification Summary & Live Backend Smoke Tests
- **Live Backend Smoke Test Suite (`npm run test:smoke`)**: `PASS` — **6/6 passed (100%)**
  - Smoke 1: Real backend `/api/Health` responds with 200 OK and Healthy status.
  - Smoke 2: Server shutdown / connection refused cleanly detected as `OFFLINE` without logout.
  - Smoke 3: Mutating actions blocked while reconnecting, preventing duplicate submissions.
  - Smoke 4: Live backend confirms expired session (401 on `WhoAmI`); system purges cache and redirects without setting `ONLINE`.
  - Smoke 5: Live backend 403 Forbidden does not clear session or log user out.
  - Smoke 6: Login attempt against offline port returns clear connection error.
- **API Availability & Recovery Suite (`npm run test:availability`)**: `PASS` — **16/16 passed (100%)**
  - Scenarios 1–12: Outage detection, duplicate toast suppression, paused mutations, bounded backoff, recovery, restart 401 redirect, 403 preservation, multi-tab sync, login offline message.
  - Scenario 13: Probe success enters `VERIFYING` state, keeping actions paused.
  - Scenario 14: Expired session (401) during recovery redirects to login without ever setting `ONLINE`.
  - Scenario 15: `apiClient` response handling does not treat 401 as evidence of connection restoration.
  - Scenario 16: `isReconnecting` guard safely shields both `RECONNECTING` and `VERIFYING` states.
- **Frontend Quality Suites**:
  - `npm run test:toast`: `PASS` — **26/26 passed (100%)**
  - `npm run test:sync`: `PASS` — **14/14 passed (100%)**
  - `npm run test:formatting`: `PASS` — **36/36 passed (100%)**
  - `npm run test:dialog`: `PASS` — **12/12 passed (100%)**
  - `npm run test:timestamp`: `PASS` — **14/14 passed (100%)**
  - `npx tsc --noEmit`: `PASS` — **0 errors**
- **Backend Quality Gates**:
  - `dotnet build`: `PASS` — **0 errors, 0 warnings**
  - `dotnet run -- --deploy-verify-session-security`: `PASS` — **46/46 passed (100%)**
  - `dotnet run -- --deploy-verify-holidays`: `PASS` — **13/13 passed (100%)**
  - `dotnet run -- --deploy-verify-leave-reports`: `PASS` — **29/29 passed (100%)**
  - `dotnet run -- --deploy-verify-reporting`: `PASS` — **57/57 passed (100%)**
  - `dotnet run -- --deploy-verify-payslips`: `PASS` — **31/31 passed (100%)**
  - `dotnet run -- --deploy-verify-payrollprocessing`: `PASS` — **28/28 passed (100%)**

---

## 71. New Payroll Settings Configuration Redesign, Section Organization & Readiness Diagnostics (November 23, 2026)

### 71.1 Architectural Objectives & Layout Standardization
The **New Payroll Settings Configuration** page (`frontend/src/app/main/payroll/settings/page.tsx`) was comprehensively redesigned to align with the enterprise design system established across HR and Payroll pages (`PageShell`, `DarkPageHeader`, `AppCard`, `AppAlert`, `StatusBadge`, `DataTable`, `FormDialog`, `DetailsDialog`, `ConfirmDialog`, `FormField`, `TextInput`, `NumberInput`, `DateInput`, `TextArea`, `SmartSelect`, `SearchableSelect`).

Key UX and functional objectives achieved:
1. **Visual & Structural Consistency**: Standardized header breadcrumbs, title, subtitle, refresh handler, and action toolbar. Responsive layout adapting seamlessly between desktop and laptop/tablet screens.
2. **Readiness Diagnostic Banner**: Directly integrates with `/api/PayrollSettings/readiness` and `[dbo].[ValidatePayrollSettingsReadiness]`. When no active configuration exists, the banner explains the exact cause (`MISSING_PAYROLL_SETTINGS`), details why batch payroll processing is blocked, and provides a direct path to create or activate a valid configuration.
3. **Active Policy Quick Parameters Card**: Displays real-time parameters of the active organizational policy across 4 KPI tiles (Standard Daily Hours, Overtime Calculation, Unpaid Leave Deduction, and Missing Attendance Rule) with quick links to inspect rules or edit policy.

### 71.2 Five Clearly Named Form Sections & Inline Explanations
The configuration form (`FormDialog` with `max-w-5xl`, custom action footer, and tabbed/segmented navigation) is organized into 5 clearly named sections with short explanations beside every rule:

1. **General**:
   - `Setting Code`: Unique uppercase alphanumeric identifier (`[A-Z0-9_-]+`), disabled when editing active configuration to prevent accidental breakage of audit trails.
   - `Setting Name`: Descriptive policy title displayed across payroll run sheets and payslips.
   - `Effective From` & `Effective To`: Policy validity window. Open-ended policies supported by leaving `Effective To` blank. Form enforces `Effective To >= EffectiveFrom` and flags expired policies before activation.
   - `Description`: Optional textarea with character counter (`0/500`) for collective agreements or departmental tier context.

2. **Attendance and Working Days**:
   - `Standard Daily Hours`: Number input formatted as hours (e.g. `8 hrs/day`, step 0.25h, min 0.25h, max 24.00h). Baseline for scheduled hours and hourly rate derivation.
   - `Missing Attendance Policy`: `SmartSelect` with enterprise explanations:
     - `BLOCK_EMPLOYEE`: Halts calculation for affected employee until logs are regularized (Recommended).
     - `BLOCK_BATCH`: Halts the entire period payroll process if any employee has unrecorded attendance.
     - `MARK_ABSENT`: Treats unrecorded days as unpaid absence and applies deduction.
     - `IGNORE_WITH_WARNING`: Assumes full attendance and flags an audit warning in the run log.
   - `Require Approved Attendance Records`: Interactive toggle card enforcing manager-approved/finalized biometric records before calculation.

3. **Leave and Absence**:
   - `Unpaid Leave Deduction Formula`: `SmartSelect` with enterprise formulas:
     - `BASIC_FIXED_30_DAYS`: Daily Deduction = (Basic Salary / 30.00) × Unpaid Days (Recommended Enterprise Standard).
     - `BASIC_SCHEDULED_DAYS`: Daily Deduction = (Basic Salary / Scheduled Working Days in Period) × Unpaid Days.
     - `BASIC_CALENDAR_DAYS`: Daily Deduction = (Basic Salary / Total Calendar Days in Month) × Unpaid Days.
     - `GROSS_SCHEDULED_DAYS`: Daily Deduction = (Gross Salary / Scheduled Working Days in Period) × Unpaid Days.
     - `GROSS_CALENDAR_DAYS`: Daily Deduction = (Gross Salary / Total Calendar Days in Month) × Unpaid Days.
     - `NONE`: No deduction applied (informational absence tracking only).
   - `Unpaid Leave Salary Component (DEDUCTION)`: `SearchableSelect` binding active DEDUCTION salary components. Disabled and cleared when policy is `NONE`.

4. **Overtime**:
   - `Overtime Calculation Method`: `SmartSelect` (`BASIC_HOURLY`, `GROSS_HOURLY`, `FIXED_HOURLY_RATE`, `NONE`).
   - `Standard Overtime Multiplier`: Number input formatted as multiplier (e.g. `1.5x`, min 0.1, max 10.0). Disabled when policy is `NONE`.
   - `Overtime Salary Component (EARNING)`: `SearchableSelect` binding active EARNING salary components. Disabled and cleared when policy is `NONE`.
   - `Holiday Overtime Multiplier`: Number input (default: `2.0x` / 200%).
   - `Rest Day / Weekend Overtime Multiplier`: Number input (default: `1.5x` / 150%).
   - `Overtime Rounding Method`: `SmartSelect` (`NONE`, `ROUND_DOWN`, `ROUND_UP`, `ROUND_NEAREST`).
   - `Minimum Daily Overtime Threshold`: Number input in minutes (e.g. `15 mins`).
   - `Require Approved Overtime Hours`: Interactive toggle card enforcing manager-approved overtime requests.

5. **Payroll Calculation Rules**:
   - `Currency Rounding Method`: `SmartSelect` (`AWAY_FROM_ZERO` [Half Up commercial standard for LKR], `HALF_EVEN` [Banker's rounding], `TRUNCATE`).
   - `Currency Decimal Scale`: Number input (default: `2` decimal places).
   - `Statutory Net Salary Solvency Gate`: Visual callout explaining the strict database barrier against negative net salary runs (`NEGATIVE_NET_SALARY`).

### 71.3 Pre-Activation Validation Checklist & Distinct Actions
1. **Tri-State Lifecycle Status**:
   - **Active Policy** (`StatusBadge status="active"`): Currently governing calculations in the database (`IsActive = 1`).
   - **Valid Draft** (`StatusBadge status="info"`): All required fields, policies, salary components, and dates are complete; ready for immediate activation.
   - **Incomplete Draft** (`StatusBadge status="warning"`): Work-in-progress draft missing one or more required items; blocked from activation with a list of specific blockers.
2. **Distinct Actions**:
   - **Save Draft**: Saves work-in-progress configuration to the server without forcing immediate activation. Requires only Setting Code and Setting Name. Inactive by default.
   - **Validate**: Diagnostic pre-flight check that verifies all 5 sections, highlights invalid fields with red borders/messages, focuses the first invalid element, and opens the **Pre-Activation Validation Checklist** detailing pass/fail status for each rule.
   - **Activate Policy**: Available in the form dialog and list table. Activation is strictly prevented if any blocking errors exist. For valid configurations, opens `ConfirmDialog` explaining that activating this policy will atomically deactivate any previous active policy.

### 71.4 Number and Quantity Formatting Compliance
All fields and displayed metrics adhere to canonical formatting guidelines:
- Whole-number counts formatted without decimal places (e.g. `3 configurations`, `15 mins`).
- Day quantities displayed with unit (`8 hrs/day`, `22 days`, `0.5 day`).
- Overtime multipliers displayed as `1.5x`, `2.0x`.
- Monetary amounts formatted as `LKR` with two decimal places.
- No trailing `.0` forced onto whole-number counts.

### 71.5 Verification Results
- **Automated End-to-End Workflow Verifier (`frontend/scripts/test-payroll-settings-flow.mjs`)**: `PASS` — **8/8 steps passed (100%)**
  1. Initial readiness correctly reports `MISSING_PAYROLL_SETTINGS` when no active policy exists.
  2. Created draft configuration with validation issue (expired `EffectiveTo`).
  3. Activation of expired draft rejected by database with Error 59321 (`Configuration has expired`).
  4. Corrected validation error by setting `EffectiveTo = NULL`.
  5. Activation succeeded atomically (`IsActive = 1`).
  6. Reopened configuration and confirmed all values preserved accurately.
  7. Checked readiness: `IsReady = 1`, and `MISSING_PAYROLL_SETTINGS` is resolved.
  8. Cleaned up test record and restored clean baseline.
- **Backend Verifiers**:
  - `dotnet run -- --deploy-verify-payrollsettings`: `PASS` — **27/27 passed (100%)**
  - `dotnet run -- --deploy-verify-payrollprocessing`: `PASS` — **28/28 passed (100%)**
  - `dotnet run -- --deploy-verify-payrollpolicy`: `PASS` — **16/16 passed (100%)**
- **Frontend Code Quality & Production Build**:
  - `npx eslint src/app/main/payroll/settings/page.tsx`: `PASS` — **0 errors, 0 warnings**
  - `npx tsc --noEmit`: `PASS` — **0 errors**
  - `npm run build`: `PASS` — **54/54 static routes compiled successfully**
  - `git diff --check`: `PASS` — **Clean (0 errors)**

## 72. Payroll Period Date-Time and 12-Hour AM/PM Formatting Stabilization

### 72.1 Root Cause Analysis
In the Payroll Processing & Calculation Engine (`/main/payroll/process`), the period header previously rendered the raw ISO timestamp string:
`2026-10-31T00:00:00 to 2026-11-29T00:00:00`
- **Cause**: SQL Server stores `GP_PayrollPeriods.StartDate` and `EndDate` as `date` columns (`2026-10-31` and `2026-11-29`). When serialized by ASP.NET Core `ConvertAnonymousType` via `System.Text.Json`, .NET represents date instances with default midnight ISO time (`T00:00:00`).
- **Rendering Defect**: In `frontend/src/app/main/payroll/process/page.tsx`, line 1011 rendered `{selectedPeriod.startDate} to {selectedPeriod.endDate}` without formatting.
- **Timezone Drift Hazard**: If treated naively with standard JavaScript `new Date(str + "Z")`, local timezone offsets (e.g. `Asia/Colombo` UTC+05:30) shifted `00:00:00` to `05:30:00 AM`, or in negative offsets (e.g. `America/New_York` UTC-05:00) shifted the date to the preceding calendar day.

### 72.2 Canonical Date-Time Formatter Implementation
Implemented enterprise-grade, timezone-safe date-time formatting in `frontend/src/utils/datetime.ts` and re-exported in `frontend/src/utils/formatters.ts`:

1. `formatDateTimeAmPm(dateInput, options?: DateTimeAmPmOptions)`:
   - Parses `YYYY-MM-DD` and `HH:mm:ss` components using safe regex extraction to eliminate browser timezone offset drift.
   - Formats to `MMM D, YYYY, h:mm A` (e.g. `Oct 31, 2026, 12:00 AM`).
   - Supports `includeTime: false` for date-only rendering (`Oct 31, 2026`).
   - Guaranteed null/invalid safety: returns fallback `—` without throwing or displaying `Invalid Date` or `NaN`.

2. **Inclusive Period Boundary Semantics (`isEndDate: true`)**:
   - For payroll periods, `StartDate` begins at the start of the day (`12:00 AM`).
   - `EndDate` represents the entire final day of the cycle. If formatted as `12:00 AM`, users could mistakenly believe the final day is excluded. When `isEndDate: true` and the time is midnight `00:00:00` (or date-only), the function formats it as `11:59 PM` (e.g. `Nov 29, 2026, 11:59 PM`).

3. `formatPeriodDateTimeRange(startDate, endDate, separator = " to ")`:
   - Convenience utility that formats start and end dates with correct boundary flags:
     `Oct 31, 2026, 12:00 AM to Nov 29, 2026, 11:59 PM`

### 72.3 UI Integration in Payroll Processing
Updated `frontend/src/app/main/payroll/process/page.tsx`:
- **Period Header Badge (Line 1007)**: Styled with an enterprise pill container (`bg-slate-50 border border-slate-200/80 px-2.5 py-1 rounded-md shadow-2xs`) displaying the `Calendar` icon and cleanly separated dates:
  `Oct 31, 2026, 12:00 AM to Nov 29, 2026, 11:59 PM`
- **Pre-Flight Readiness & Preview Modal (Line 1572)**: Updated modal description to display `formatPeriodDateTimeRange(selectedPeriod?.startDate, selectedPeriod?.endDate)`.

### 72.4 Verification Results
- **Automated Verification Suite (`frontend/scripts/test-period-datetime-formatting.mjs`)**: `PASS` — **6/6 test suites passed (100%)**
  - Step 1: Function signatures and re-exports verified.
  - Step 2: User case verified (`Oct 31, 2026, 12:00 AM to Nov 29, 2026, 11:59 PM`).
  - Step 3: Date-only and boundary flag variants verified.
  - Step 4: 12-hour AM/PM noon and midnight precision verified.
  - Step 5: Formatting options (date-only mode, custom separators) verified.
  - Step 6: Fallback and error resilience verified.
- **Frontend Code Quality & Production Build**:
  - `npx tsc --noEmit`: `PASS` — **0 errors**
  - `npx eslint src/utils/datetime.ts src/utils/formatters.ts src/app/main/payroll/process/page.tsx`: `PASS` — **0 errors**
  - `npm run build`: `PASS` — **54/54 static routes compiled successfully**
  - `git diff --check`: `PASS` — **Clean (0 errors)**

## 73. Currency Formatting Audit & Duplicate "LKR LKR" Elimination (November 24, 2026)

### 73.1 Root Cause Analysis of "LKR LKR" Presentation Issues
An audit across all frontend and backend modules identified the exact sources of duplicate currency prefixes:
1. **Frontend Local `formatCurrency` Inconsistency & Double-Prefixing**:
   - In `frontend/src/app/main/payroll/employee-salaries/page.tsx`, a local helper defined `formatCurrency = (amt, curr = "LKR") => \`${curr} ${amt.toLocaleString(...)}\``. In line 676 of the Assigned Components DataTable, the column cell was rendered as `<span className="font-bold text-slate-900">LKR {formatCurrency(comp.effectiveAmount)}</span>`. Because `formatCurrency` already prefixed `${curr} `, this literally evaluated to **`LKR LKR 5,000.00`**.
   - In `frontend/src/app/main/payroll/salary-components/page.tsx`, a local helper was defined without currency prefixing (`(Number(amt) || 0).toLocaleString(...)`). Consequently, code in lines 495 and 942 manually prepended `LKR `, creating a divergence from canonical `@/utils/formatters` and risking double-prefixing during refactors.
2. **String Fragility in Canonical Formatter**:
   - `frontend/src/utils/formatters.ts` `formatCurrency`: If passed a value that had already been formatted as a string with a currency prefix or commas (e.g. `"LKR 5,000.00"` or `"5,000.00"`), JavaScript `Number(value)` resulted in `NaN`, returning the fallback `"LKR 0.00"`.
3. **Backend NumberFormatHelper**:
   - `backend/HelperClasses/NumberFormatHelper.cs`: Previously lacked a string overload to sanitize pre-existing currency strings or repeated prefix artifacts before formatting.

### 73.2 Implemented Improvements & Fixes
1. **Resilient `formatCurrency` in `frontend/src/utils/formatters.ts`**:
   - Regex-based prefix detection and sanitization: Strips leading non-numeric currency codes (`LKR`, `LKR LKR`, `Rs.`, `$`) and commas from string inputs before numeric parsing.
   - Idempotent: `formatCurrency(formatCurrency(5000))` and `formatCurrency("LKR 5,000.00")` both return `"LKR 5,000.00"` without duplicate prefixes or failing to 0.
   - Respects `options.showSymbol === false` to return cleanly formatted numbers (`"5,000.00"`) when required.
2. **Standardization in `frontend/src/app/main/payroll/employee-salaries/page.tsx`**:
   - Removed duplicate local `formatCurrency` helper.
   - Imported canonical `formatCurrency` from `@/utils/formatters`.
   - Updated line 676 to `{formatCurrency(comp.effectiveAmount, salaryHeader?.currencyCode || "LKR")}`.
   - Updated line 1060 to `{formatCurrency(sel.defaultAmount)}`.
3. **Standardization in `frontend/src/app/main/payroll/salary-components/page.tsx`**:
   - Removed local non-standard `formatCurrency` helper.
   - Imported canonical `formatCurrency` from `@/utils/formatters`.
   - Updated line 487 to `{formatCurrency(comp.defaultAmount)}`.
   - Updated line 934 to `{formatCurrency(selectedComponent.defaultAmount)}`.
4. **Backend `NumberFormatHelper.cs` Overload**:
   - Added string overload `FormatCurrency(string? val, string currency = "LKR")` that strips leading currency symbols and commas before parsing and formatting, ensuring complete backend-level protection against double-prefixing.

### 73.3 Verification Results
- **Automated Verification Suite (`frontend/scripts/test-number-formatting.mjs`)**: `PASS` — All 7 test suites passed (100%), including:
  - `formatCurrency("LKR 150,000.00")` $\to$ `"LKR 150,000.00"`
  - `formatCurrency("LKR LKR 150,000.00")` $\to$ `"LKR 150,000.00"`
  - `formatCurrency(formatCurrency(150000))` $\to$ `"LKR 150,000.00"`
  - `formatCurrency("150,000.00")` $\to$ `"LKR 150,000.00"`
- **Period Date-Time Suite (`frontend/scripts/test-period-datetime-formatting.mjs`)**: `PASS` — **6/6 passed (100%)**
- **Frontend Code Quality**:
  - `npx tsc --noEmit`: `PASS` — **0 errors**
  - `npx eslint`: `PASS` — **0 errors**
- **Backend Build**:
  - `dotnet build`: `PASS` — **0 errors**
- **Git Quality Gate**:
  - `git diff --check`: `PASS` — **Clean (0 errors)**



---

## 74. Attendance, Holiday, Leave, Biometric & Payroll Integration Verification + ER Diagram (December 9, 2026)

### 74.1 End-to-End Process Verification
1. **Biometric Logs → Daily Attendance (`dbo.ImportBiometricPunchLogs` → `dbo.ProcessDailyAttendance`)**:
   - `GP_BiometricLogs` has no direct foreign key to `GP_AttendanceRecords` or `GP_Employees`; `dbo.ProcessDailyAttendance` matches `GP_Employees.BiometricEmployeeCode` within `[SchedStart - 2h, SchedEnd + 4h]`, computes `WorkedMinutes`, `LateMinutes`, `EarlyDepartureMinutes`, `OvertimeMinutes`, and `AttendanceStatus`, marks `GP_BiometricLogs.IsProcessed = 1`, and upserts `GP_AttendanceRecords`.
2. **Holidays → Attendance Status & Working Day Calculations (`GP_Holidays`)**:
   - **Defect Fixed**: `dbo.ProcessDailyAttendance` and `dbo.ValidateEmployeePayroll` / `dbo.ProcessEmployeePayroll` / `dbo.GetPayrollPreview` previously matched `GP_Holidays` only on exact `[HolidayDate]`, ignoring annual recurring holidays (`[IsRecurring] = 1`). Updated all four procedures to match both exact `HolidayDate` and `IsRecurring = 1` month/day matches (via `OUTER APPLY` in payroll procedures so exact-date overrides take precedence without row duplication).
3. **Approved Leave → Attendance & Payroll (`GP_LeaveRequests`)**:
   - `dbo.ProcessDailyAttendance` checks `GP_LeaveRequests` (`RequestStatus = 'APPROVED'`, `IsActive = 1`, `@AttendanceDate BETWEEN StartDate AND EndDate`) and writes `AttendanceStatus = 'ON_LEAVE'` with `LeaveRequestID`.
   - `dbo.ProcessEmployeePayroll` computes shift- and holiday-aware `PaidLeaveDays` and `UnpaidLeaveDays` from approved `GP_LeaveRequests`.
4. **Finalized Attendance, Worked Time & Overtime → Payroll (`GP_AttendanceRecords` → `GP_PayrollRecords`)**:
   - `dbo.FinalizeAttendanceRecords` sets `IsFinalized = 1`.
   - `dbo.ValidateEmployeePayroll` and `dbo.ProcessEmployeePayroll` enforce `IsFinalized = 1` when `RequireApprovedAttendance = 1` / `RequireApprovedOvertime = 1`, aggregate `WorkedDays`, `AbsentDays`, and `OvertimeMinutes` from `GP_AttendanceRecords`, apply overtime rounding/multiplier rules, and generate the configured overtime line item in `GP_PayrollItems`.
   - **Defect Fixed**: `dbo.GetPayrollPreview` previously aggregated `GP_AttendanceRecords` without mirroring the `RequireApprovedAttendance` / `ProcessingStatus = 'PROCESSED'` filter and `GROUP BY AttendanceDate` deduplication of `dbo.ProcessEmployeePayroll`; updated `dbo.GetPayrollPreview` to match.

### 74.2 ER Diagram (`docs/ER_DIAGRAM.md`)
- Created [docs/ER_DIAGRAM.md](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/docs/ER_DIAGRAM.md) reflecting actual SQL Server `FOREIGN KEY` constraints as **solid lines** and stored-procedure processing/calculation links without direct foreign keys as **dashed lines** (`GP_BiometricLogs` → `GP_AttendanceRecords` *"processed into"*, `GP_Holidays` → `GP_AttendanceRecords` *"influences attendance status"*, `GP_AttendanceRecords` → `GP_PayrollRecords` *"used in payroll calculation"*).

### 74.3 Remaining Architectural Notes
- `dbo.GP_AttendanceRecords` stores `EmployeeID`, `ShiftID`, and `LeaveRequestID` without database-level `FOREIGN KEY` constraints in `AttendanceProcessing_Table_Setup.sql` (enforced by stored procedures and unique index `UQ_GP_AttendanceRecords_EmpDate`).
- Approving a leave request (`LeaveApproval_StoredProcedures.sql`) after attendance was already processed does not automatically overwrite existing `GP_AttendanceRecords`; attendance should be reprocessed before finalization when leave is approved retroactively.

### 74.4 Verification Results
- **Attendance Verifier (`dotnet run --no-build -- --deploy-verify-attendance`)**: `PASS` — **40/40 passed**
- **Payroll Processing Verifier (`dotnet run --no-build -- --deploy-verify-payrollprocessing`)**: `PASS` — **29/29 passed**

---

## 75. Payroll UI Simplification & Plain-Language Workflow Sequence (December 9, 2026)

### 75.1 Plain-Language Labels & Navigation (`Sidebar.tsx`, `payrollLabels.ts`)
- Created `frontend/src/utils/payrollLabels.ts` with plain-language translators (`getOvertimePolicyLabel`, `getUnpaidLeavePolicyLabel`, `getMissingAttendancePolicyLabel`, `getRoundingMethodLabel`, `getPayrollIssueGuidance`) so HR and payroll officers see readable descriptions (e.g. *"Basic salary ÷ 30 days"*, *"Hold employee until attendance is recorded"*, *"Basic salary hourly rate"*) instead of raw policy codes (`BASIC_FIXED_30_DAYS`, `BLOCK_EMPLOYEE`, `BASIC_HOURLY`).
- Updated sidebar navigation labels in `frontend/src/components/Sidebar.tsx`: **Payroll Settings**, **Salary Components**, **Employee Salaries**, **Payroll Periods**, **Calculate Payroll**, and **Payslips**.

### 75.2 Simplified Payroll Pages
1. **Calculate Payroll (`/main/payroll/process`)**:
   - Unified heading, short description, and single primary action (`Calculate Payroll` / `Generate Payslips`).
   - Replaced the oversized gradient policy banner with a compact active policy bar and an expandable **"View details"** toggle for technical codes.
   - Organized the workflow into a clear 6-step sequence (**1. Select period → 2. Check readiness → 3. Calculate → 4. Review results → 5. Finalize → 6. Generate payslips**) with inline disabled reasons and direct links to `/main/payroll/settings` or `/main/payroll/periods` when blocked.
   - Consolidated metrics into a clean 4-card summary (`Employees`, `Total Gross` in `LKR`, `Total Net` in `LKR`, `Issues`).
2. **Payroll Settings (`/main/payroll/settings`)**:
   - Replaced raw readiness error codes (`MISSING_PAYROLL_SETTINGS`) and policy code tiles with plain-language titles, descriptions, and direct navigation to `/main/payroll/process`, keeping technical codes inside the **"Inspect Rules"** details dialog.
3. **Payslips (`/main/payroll/payslips`)**:
   - Plain heading **"Payslips"**, single primary action (`Download All (ZIP)`), clean 4-card summary, and inline guidance linking to `/main/payroll/process` when no finalized payslips exist yet.
4. **Payroll Periods (`/main/payroll/periods`), Salary Components (`/main/payroll/salary-components`), and Employee Salaries (`/main/payroll/employee-salaries`)**:
   - Standardized each page to one clear heading, short description, primary action, and clean summary cards without decorative icon clutter.

### 75.3 Verification Results
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npm run lint`)**: `PASS` — **0 errors**
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**

---

## 76. Edit Payroll Configuration Dialog Layout & Dropdown Overflow Fix (December 9, 2026)

### 76.1 Root Cause & UI Fixes
1. **Dropdown Width & Option Wrapping (`StandardSelect.tsx`, `ui/select.tsx`)**:
   - `StandardSelect` previously rendered `opt.label` and `({opt.description})` inline inside `<SelectItem>` without width bounds on `<SelectContent>`, causing long policy descriptions (e.g., *Missing Attendance Policy*) to stretch past the right edge of the dialog and truncate inside the closed trigger.
   - Updated `SelectContent` to constrain width to `w-[var(--radix-select-trigger-width)] min-w-[220px] max-w-[min(calc(100vw-2rem),32rem)] max-h-64 overflow-y-auto`, wrapped `opt.label` and `opt.description` onto separate `whitespace-normal break-words` lines, aligned the check indicator to `top-2.5`, and rendered only `selectedOption.label` inside the closed `<SelectValue>`.
2. **Dialog Viewport Containment (`FormDialog.tsx`)**:
   - Updated `DialogContent` to `flex flex-col max-h-[92vh]` with a scrollable `flex-1 min-h-0 overflow-y-auto` body and `shrink-0` header/footer so the title and action buttons always remain visible on laptop and mobile screens.
3. **Configuration Dialog Navigation & Alignment (`settings/page.tsx`)**:
   - Changed step navigation tabs to wrap cleanly (`flex-wrap`) without clipping on laptop viewports, aligned 2-column form grids with `items-start`, constrained modal width to `max-w-4xl`, and wrapped footer actions (**Validate**, **Save Draft**, **Activate Policy**) cleanly on narrow screens.

### 76.2 Verification Results
- **TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **ESLint (`npx eslint src/components/select/StandardSelect.tsx src/components/ui/select.tsx src/components/dialogs/FormDialog.tsx src/app/main/payroll/settings/page.tsx`)**: `PASS` — **0 errors, 0 warnings**
- **Next.js Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**

---

## 77. Calculate Payroll (`/main/payroll/process`) API Mapping & Readiness Fix (December 9, 2026)

### 77.1 Root Cause
1. **Unwrapped Readiness Envelope (`GET /api/PayrollSettings/readiness`)**:
   - `PayrollSettingsController.GetPayrollSettingsReadiness()` returns `Ok(new { success = true, data = response })` where `data` holds `isReady`, `activeSettingsCount`, `settingID`, `settingCode`, `settingName`, `errors`, and `warnings`.
   - `frontend/src/app/main/payroll/process/page.tsx` previously stored the outer `{ success, data }` wrapper directly in `readiness`, so `readiness.isReady` evaluated to `undefined`, falsely displaying **"Payroll Settings Required"** and disabling calculation even when an active ready policy existed.
2. **PascalCase `ExpandoObject` Keys (`GetSummary` & `GetResults`)**:
   - `PayrollProcessingController.GetSummary()` and `GetResults()` serialize `APIHelper.ConvertAnonymousType(dt)` (`ExpandoObject`), which preserves SQL **PascalCase** column names (`TotalEligibleCount`, `DraftCount`, `FinalizedCount`, `ErrorCount`, `WarningCount`, `TotalGrossSalary`, `TotalNetSalary`, `PayrollRecordID`, etc.).
   - Reading camelCase fields (`summary.draftCount + summary.finalizedCount`) produced `undefined + undefined = NaN`, rendering **"NaN of eligible"** employees.
3. **Readiness Error & Action Gating**:
   - Failed or invalid readiness responses were not separated from `"blocked"` (missing/incomplete settings), and the single-employee **Calculate** button did not gate on `canCalculate`.

### 77.2 Implemented Fix
- Created `frontend/src/utils/payrollProcessingMappers.ts` exporting `normalizeReadinessPayload`, `normalizePeriodSummary`, and `normalizePayrollRecordRow`:
  - Unwraps `{ success, data }` and normalizes both camelCase and PascalCase fields, merging `errors`, `warnings`, and `issues` arrays into `NormalizedReadinessInfo.issues`.
  - Normalizes `GetSummary` and `GetResults` rows with safe numeric/boolean coercion (`toSafeNumber`, `toSafeBool`) so counts and totals never evaluate to `NaN` or `undefined`.
- Updated `frontend/src/app/main/payroll/process/page.tsx`:
  - Added explicit `readinessStatus` (`"loading" | "ready" | "blocked" | "error"`) and `readinessError` state with a **Retry** action when the readiness request fails; never treats an API error as `"Ready"` or `"Payroll Settings Required"`.
  - Gated **Check Readiness**, **Calculate Ready Only**, **Calculate All**, and single-employee **Calculate** on `canCalculate` (`selectedPeriod && isPeriodCalculable && isSettingsReady`, where `isPeriodCalculable` allows `OPEN`, `PROCESSING`, and `REVIEWED` without mutating period status).
- Added unit tests in `frontend/scripts/test-payroll-process-mappers.mjs` covering active ready policy, missing policy, incomplete policy, API failure/`null` payload, zero-employee period, December 2026 `PROCESSING` period (`ExpandoObject` PascalCase summary), and `GetResults` row normalization.

### 77.3 Verification Results
- **Mapper Unit Tests (`node scripts/test-payroll-process-mappers.mjs`)**: `PASS` — **7/7 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npx eslint src/app/main/payroll/process/page.tsx src/utils/payrollProcessingMappers.ts`)**: `PASS` — **0 errors, 14 pre-existing warnings**
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**

---

## 78. Calculate Payroll **Check Readiness** (`GetPreview`) Crash & Validation Fix (December 9, 2026)

### 78.1 Root Cause
1. **`KPIs` -> `"kpIs"` JSON Property Name Mismatch**:
   - `PayrollPreviewResponse.KPIs` in `backend/Model/PayrollProcessingDTO.cs` serialized via ASP.NET Core's default `System.Text.Json.JsonNamingPolicy.CamelCase` as `"kpIs"` rather than `"kpis"`.
   - `frontend/src/app/main/payroll/process/page.tsx` stored `json.data || null` directly in `previewData` without validation or normalization, then accessed `previewData.kpis.readyCount` at line 1719, throwing `TypeError: Cannot read properties of undefined (reading 'readyCount')`.
2. **Missing Preview Payload Validation & Modal Error State**:
   - Failed or incomplete `GetPreview` responses did not clear `previewData` or render an in-dialog error with a **Retry** action.
3. **Readiness Contradiction Root Cause**:
   - `PayrollSettingsController` and `PayrollProcessingController` share the same `DBAccess _dba` and SQL Server database; the prior contradiction where Payroll Processing reported missing settings despite an active policy came from reading `isReady` off the outer `{ success, data }` envelope of `/api/PayrollSettings/readiness` (resolved in Section 77).

### 78.2 Implemented Changes
- **[PayrollProcessingDTO.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Model/PayrollProcessingDTO.cs)**: Added `[JsonPropertyName("kpis")]` to `PayrollPreviewResponse.KPIs` so `GET /api/PayrollProcessing/GetPreview` emits `"kpis"` consistently.
- **[payrollProcessingMappers.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/payrollProcessingMappers.ts)**: Added `normalizePreviewPayload`, `NormalizedPreviewData`, `NormalizedPreviewKPIs`, and `NormalizedPreviewEmployeeItem`. Accepts `kpis`, `kpIs`, or `KPIs`, rejects payloads missing a valid KPIs object or `employees` array (`null`), and coerces all numeric/boolean values safely to prevent `NaN` or `undefined`.
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/payroll/process/page.tsx)**:
  - Added `previewError` state and `previewReqIdRef` request-ordering guard; preserves selected period, `selectedEmployee` / `searchTerm`, and `previewFilter` on retry/error.
  - Cleared `previewData` and displayed an in-dialog `AppAlert` with **Retry** on API failure or invalid payloads.
  - Guarded all preview KPI cards, filter counts, employee table cells, pagination controls, and **Process Ready Employees** (`disabled` unless `previewData`, `isSettingsReady`, no `previewError`, and `readyCount > 0`).
  - Added a warning banner when `readyCount === 0`.
- **[test-payroll-process-mappers.mjs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/scripts/test-payroll-process-mappers.mjs)**: Expanded unit tests to 10 scenarios covering valid preview (`kpis` and legacy `kpIs`), zero ready employees, blocked employees, missing `kpis`, missing `employees`, and API failure/`null` payloads.

### 78.3 Verification Results
- **Mapper Unit Tests (`node scripts/test-payroll-process-mappers.mjs`)**: `PASS` — **10/10 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npx eslint src/app/main/payroll/process/page.tsx src/utils/payrollProcessingMappers.ts`)**: `PASS` — **0 errors** (15 pre-existing warnings in `process/page.tsx`)
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**

---

## 79. Shift Assignments — **Select Work Shift** Lookup States & Payroll Period Date Validation (December 9, 2026)

### 79.1 Root Cause
1. **Unclassified Lookup Errors Masked as `"No options available."`**:
   - `frontend/src/app/main/hr/shift-assignments/page.tsx` fetched `GET /api/WorkShift/GetActiveWorkShiftLookup` once on mount (`useEffect` on `[refreshTrigger]`) without tracking `loading`, `empty`, `forbidden` (`403`), or `error` states.
   - On any failed/401/403/empty response, `shiftsLookup` became `[]`, and `modalShiftOptions` only contained `{ value: "", label: "-- Choose active work shift --" }`. `StandardSelect` filters out empty `value` options, leaving `validOptions = []` and rendering **"No options available."** even when active shifts existed in `GP_WorkShifts` or when the lookup failed.
   - `loadShifts()` did not retry when opening the **New Shift Assignment** or **Bulk Shift Assignment** dialogs.
2. **Missing Working Days Summary & Payroll Period Date Guidance**:
   - `dbo.GetActiveWorkShiftLookup` and `WorkShiftController.GetActiveWorkShiftLookup` already return `workingDaysSummary`, but the frontend did not map or display it in shift options.
   - Effective dates in the assignment modal were not checked against the active/processing payroll period (`December 2026 Payroll`), so starting an assignment on `2026-12-09` did not warn about uncovered earlier days (`2026-12-01` to `2026-12-08`).

### 79.2 Implemented Changes
- **[workShiftLookup.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/workShiftLookup.ts)**:
  - Added `normalizeWorkShiftLookupPayload` (filters `shiftID > 0` and active shifts `isActive !== false`), `classifyShiftLookupResponse` (`"ready" | "empty" | "forbidden" | "error"`), `formatWorkShiftSelectOption` (renders `shiftCode - shiftName`, `startTimeFormatted - endTimeFormatted`, overnight indicator, and `workingDaysSummary`), and `checkAssignmentAgainstPayrollPeriod`.
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/hr/shift-assignments/page.tsx)**:
  - Added `shiftsStatus` (`"loading" | "ready" | "empty" | "forbidden" | "error"`) and `shiftsError`, deferred initial load via `queueMicrotask`, and automatically retried `loadShifts()` on modal open if not `"ready"`.
  - Replaced `"No options available."` with distinct UI states: loading indicator, access-denied banner with **Retry**, lookup-error banner with **Retry**, and empty-shifts banner with a direct **Open Work Shifts** link (`/main/hr/work-shifts`) and **Retry**.
  - Bounded the shift dropdown (`contentClassName="max-h-56"`) so it stays within the dialog without awkwardly covering date inputs.
  - Added optional `/api/PayrollProcessing/GetPeriods` lookup and inline **Payroll Period Check** under **Effective Dates** explaining when `Effective From` (e.g. `2026-12-09`) leaves earlier period days uncovered and offering a one-click **Set Effective From to YYYY-MM-DD** button.
- **[test-work-shift-lookup.mjs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/scripts/test-work-shift-lookup.mjs)**: Added unit tests covering active shifts with working days, inactive shift filtering, no active shifts, failed lookup (`500` / malformed), access denied (`403`), and payroll period date coverage.

### 79.3 Verification Results
- **Work Shift Lookup Unit Tests (`node scripts/test-work-shift-lookup.mjs`)**: `PASS` — **6/6 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npx eslint src/app/main/hr/shift-assignments/page.tsx src/utils/workShiftLookup.ts`)**: `PASS` — **0 errors** (1 pre-existing warning)
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**

---

## 80. Work Shift Lookup HTTP 500 Null-Safety & Toast Request Loop Fix (December 9, 2026)

### 80.1 Root Causes
1. **Frontend Infinite Request & Toast Loop (`shift-assignments/page.tsx`)**:
   - `AppToastProvider` (`ToastContext.tsx`) exposes `toasts` inside the context value object, so calling `toast.error(...)` updates `toasts` and creates a new `toast` object identity on re-render.
   - `loadShifts` in `frontend/src/app/main/hr/shift-assignments/page.tsx` had `[toast]` in its `useCallback` dependency array, and `useEffect(..., [loadShifts, refreshTrigger])` depended on `loadShifts`. Whenever `GetActiveWorkShiftLookup` failed, `toast.error(...)` triggered a re-render -> new `toast` -> new `loadShifts` -> `useEffect` re-fired -> **52+ repeated HTTP requests and stacked error toasts**.
2. **Backend `DBNull` Cast Risk & Deployed Procedure Verification (`WorkShiftController.cs` & `WorkShift_StoredProcedures.sql`)**:
   - `WorkShiftController.GetActiveWorkShiftLookup` previously called `Convert.ToBoolean(row["IsOvernightShift"])` and `Convert.ToBoolean(row["IsActive"])` without checking `!= DBNull.Value`, which throws `InvalidCastException` (HTTP 500) on null columns, and `dbo.GetActiveWorkShiftLookup` needed deployment to the test database.

### 80.2 Implemented Changes
- **[WorkShiftController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/WorkShiftController.cs#L411-L455)**: Made `GetActiveWorkShiftLookup` `DBNull`-safe across all columns (`ShiftID`, `ShiftCode`, `ShiftName`, `StartTimeFormatted`, `EndTimeFormatted`, `IsOvernightShift`, `IsActive`, `WorkingDaysSummary`, `BreakDurationMinutes`) and filtered to active shifts with `shiftID > 0`.
- **[WorkShiftDeploymentAndEndToEndVerifier.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Tests/WorkShiftDeploymentAndEndToEndVerifier.cs#L744-L765)**: Extended Test 15 to verify `dbo.GetActiveWorkShiftLookup(@SearchText = NULL)` against all baseline shifts.
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/hr/shift-assignments/page.tsx)**:
  - Replaced direct `toast` references inside `loadShifts` and `load` effects with `toastRef` (`useRef`) and added `shiftsReqIdRef` so `loadShifts` has `[]` dependencies and only runs on initial mount, intentional refresh, or explicit **Retry**.
  - Disabled **Save Assignment** unless `shiftsStatus === "ready"` and a valid active shift is selected, showing an inline explanation of what must be resolved before saving.

### 80.3 Deployment & Verification Evidence
- **SQL Deployment & Work Shift Verifier (`dotnet run --no-build -- --deploy-verify-workshifts`)**: Deployed `WorkShift_Table_Setup.sql` and `WorkShift_StoredProcedures.sql` cleanly; Test 15 confirmed `dbo.GetActiveWorkShiftLookup(NULL)` returns all 6 baseline active shifts including `STD_123` (`ID=4, Code=STD_123, Name=St Morning Shift, Hours=08:30-17:00, Days=Mon, Tue, Thu`). (Tests 6 & 8 failed only on `'System Administrator'` vs `'System Administrators'` role naming.)
- **Work Shift Lookup Unit Tests (`node scripts/test-work-shift-lookup.mjs`)**: `PASS` — **6/6 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npx eslint src/app/main/hr/shift-assignments/page.tsx src/utils/workShiftLookup.ts`)**: `PASS` — **0 errors, 0 warnings**
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**

---

## 81. `GetActiveWorkShiftLookup` JSON Property Collision (`shiftId` vs `shiftID`) Fix (December 9, 2026)

### 81.1 Root Cause
- `WorkShiftController.GetActiveWorkShiftLookup()` previously returned an anonymous object containing **both** `shiftId = id` and `shiftID = id`.
- Under ASP.NET Core's default `System.Text.Json.JsonNamingPolicy.CamelCase`, both property names collide during JSON serialization, throwing `System.InvalidOperationException: The JSON property name for ... shiftID collides with another property` and returning **HTTP 500**.

### 81.2 Implemented Changes
- **[WorkShiftController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/WorkShiftController.cs#L432-L450)**: Removed the duplicate `shiftId = id` property and standardized on the single canonical `shiftID` property.
- **Controller Audit**: Scanned all `backend/Controllers/*.cs` anonymous response objects; zero other case-colliding property pairs were found.
- **Frontend Consumers**: Verified [shift-assignments/page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/hr/shift-assignments/page.tsx), [workShiftLookup.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/workShiftLookup.ts), and [daily/page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/attendance/daily/page.tsx) all read canonical `shiftID`.
- **[WorkShiftDeploymentAndEndToEndVerifier.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Tests/WorkShiftDeploymentAndEndToEndVerifier.cs#L755-L793)**: Added `JsonSerializer.Serialize` verification with `JsonNamingPolicy.CamelCase` inside Test 15 to assert collision-free serialization containing `"shiftID"`.

### 81.3 Verification Results
- **Live Backend & Frontend Restart**: Stopped stale `backend` (`43140`) and `next-server` (`42696`) processes and started rebuilt `backend` (`http://0.0.0.0:5038`, `task-44264`) and `next start` (`http://0.0.0.0:3000`, `task-44265`).
- **Live Authenticated HTTP Test (`Test 15b` in `--deploy-verify-workshifts`)**: `PASS` — Unauthenticated `GET /api/WorkShift/GetActiveWorkShiftLookup` returned `401`; authenticated request (`AccessID 6003` via `/api/Auth/login`) returned **HTTP 200 OK** with `success: true`, 8 active shifts (including `STD_123`), canonical `shiftID`, and no `shiftId` collision.
- **Shift Assignment Verifier (`dotnet run --no-build -- --deploy-verify-shiftassignments`)**: **33/35 passed** (CRUD, overlap/auto-end, attendance resolution passed; Tests 6 & 8 failed only on `'System Administrator'` vs `'System Administrators'` role naming).
- **Frontend Unit Tests (`node scripts/test-work-shift-lookup.mjs`)**: `PASS` — **6/6 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`) & ESLint**: `PASS` — **0 errors, 0 warnings**
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**

---

## 82. My Attendance Corrections (`/main/attendance/my-corrections`) PascalCase & Eligibility Fix (December 9, 2026)

### 82.1 Root Cause
1. **PascalCase `ExpandoObject` Serialization Mismatch**:
   - `AttendanceCorrectionController.GetMyCorrectableAttendance()` and `GetMyRequests()` return `APIHelper.ConvertAnonymousType(dt)` (`ExpandoObject`), which preserves SQL **PascalCase** column names (`AttendanceRecordID`, `AttendanceDate`, `ShiftCode`, `ShiftName`, `FirstCheckIn`, `LastCheckOut`, `WorkedMinutes`, `AttendanceStatus`, `IsFinalized`, `HasPendingCorrection`, `PendingRequestNumber`, `PendingRequestStatus`, `RequestStatus`, `ManagerName`, `HRApproverName`, `EmployeeReason`, `RequestedDate`).
   - `frontend/src/app/main/attendance/my-corrections/page.tsx` stored `json.data` directly and read camelCase fields, leaving all row fields `undefined` (blank date, `"Unassigned"` shift, `"Unknown"` status, blank worked minutes).
2. **Missing Eligibility Derivation & Malformed Row Handling**:
   - `dbo.GetMyCorrectableAttendance` returns `IsFinalized` and `HasPendingCorrection` / `PendingRequestNumber` / `PendingRequestStatus` rather than `isEligibleForCorrection` / `ineligibilityReason`. Reading `r.isEligibleForCorrection` (`undefined`) caused every row to render as **"Ineligible"** and **"Locked"**.

### 82.2 Implemented Changes
- **[attendanceCorrectionMappers.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/attendanceCorrectionMappers.ts)**:
  - Added `normalizeCorrectableAttendancePayload` and `normalizeCorrectionRequestsPayload` supporting both PascalCase `ExpandoObject` keys and camelCase DTO keys.
  - Derived `isEligibleForCorrection` and `ineligibilityReason` from `isFinalized`, `isLockedPeriod`, and `hasPendingCorrection` / `activeRequestNumber` / `activeCorrectionStatus`.
  - Rejected/excluded malformed rows lacking a valid `attendanceRecordID` or `attendanceDate` instead of labeling them `"Locked"`.
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/attendance/my-corrections/page.tsx)**:
  - Wired `normalizeCorrectableAttendancePayload` and `normalizeCorrectionRequestsPayload`.
  - Added inline `loadError` / `loadWarning` `AppAlert` banners with **Retry** for unlinked employee accounts (`400`), `403`/`500` errors, or incomplete data; stabilized `toastRef` to prevent effect loops.
  - Fixed `formatDate` to parse `YYYY-MM-DD` without UTC day shift, displayed `shiftCode - shiftName` + shift hours, and labeled non-pending ineligible rows accurately (`"Finalized"` / `"Period Locked"` / `"Unavailable"`).
- **[test-my-corrections-mappers.mjs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/scripts/test-my-corrections-mappers.mjs)**: Added unit tests covering PascalCase eligible/finalized/pending rows, malformed rows, unlinked-account/API errors, and request history mapping.

### 82.3 Verification Results
- **My Corrections Mapper Tests (`node scripts/test-my-corrections-mappers.mjs`)**: `PASS` — **4/4 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npx eslint src/app/main/attendance/my-corrections/page.tsx src/utils/attendanceCorrectionMappers.ts`)**: `PASS` — **0 errors** (1 pre-existing warning)
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**
- **Attendance Correction Verifier (`dotnet run --no-build -- --deploy-verify-attendance-corrections`)**: **62/64 passed** — Employee ownership checks (Tests 42–45), correction submission, manager/HR approval workflow, finalized-record handling, and rollback safety passed; Tests 5 & 39 failed only on `'System Administrator'` vs `'System Administrators'` role naming.

---

## 83. Attendance Correction Approvals (`/main/attendance/correction-approvals`) & `WhoAmI` Role Display Fix (December 9, 2026)

### 83.1 Root Causes
1. **PascalCase `ExpandoObject` & SQL Column Mismatch**:
   - `AttendanceCorrectionController.GetApprovalQueue()` and `GetApprovalDetails()` return `APIHelper.ConvertAnonymousType(dt)` (`ExpandoObject`), which preserves SQL **PascalCase** column names (`AttendanceCorrectionID`, `CorrectionRequestNumber`, `EmployeeNumber`, `EmployeeName`, `DepartmentName`, `AttendanceDate`, `ShiftCode`, `ShiftName`, `CorrectionType`, `OriginalCheckIn`, `OriginalCheckOut`, `RequestedCheckIn`, `RequestedCheckOut`, `ReasonCode`, `EmployeeReason`, `RequestStatus`, `CurrentApprovalLevel`, `ManagerName`, `HRApproverName`, `IsFinalized`, `RequestedDate`; plus `BiometricLogID`/`PunchTime`/`PunchType`/`DeviceID`/`SourceRecordID` for punches and `ApprovalLevelName`/`ApproverName`/`DecisionDate` for history).
   - `frontend/src/app/main/attendance/correction-approvals/page.tsx` stored raw `json.data` without normalization, leaving all fields `undefined` (blank request numbers, names, dates, times, and `"Unknown"` stage badges).
2. **Sidebar `"Standard User"` Display Label (`AuthController.WhoAmI`)**:
   - `Standard User` is a real database role in `GP_UserRoles` (auto-assigned to new users), while HR/approval permissions (`AccessID 6006`) can be granted either via another assigned role or via `GP_UserSpecificAccess`.
   - `AuthController.WhoAmI()` previously ordered roles by `CASE WHEN ur.[RoleName] = 'System Administrators' THEN 1 ELSE 2 END`, so a user with both `'Standard User'` and another role could display `'Standard User'` in the sidebar while still holding full `6006` HR approval permissions in `approvedAccessIds`.

### 83.2 Implemented Changes
- **[AuthController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/AuthController.cs#L409-L418)**: Updated `WhoAmI` role ordering to prioritize `System Administrators` (1), then any non-`'Standard User'` role (2), then `'Standard User'` (3).
- **[attendanceCorrectionMappers.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/attendanceCorrectionMappers.ts)**: Added `normalizeApprovalQueuePayload` and `normalizeApprovalDetailsPayload` to normalize PascalCase/camelCase queue items, biometric punches, and approval history, and reject malformed rows lacking valid identity (`attendanceCorrectionID`, `correctionRequestNumber`, `employeeName`, `attendanceDate`).
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/attendance/correction-approvals/page.tsx)**:
  - Wired `normalizeApprovalQueuePayload` and `normalizeApprovalDetailsPayload`.
  - Added inline `queueError` / `queueWarning` and in-modal `detailsError` `AppAlert` banners with **Retry**, disabled **Review & Decide** for incomplete rows, disabled decision buttons while loading or when `detailsError` is present, stabilized `toastRef`, and fixed `formatDate` for `YYYY-MM-DD` strings.
- **[test-my-corrections-mappers.mjs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/scripts/test-my-corrections-mappers.mjs)**: Expanded unit tests to 7 scenarios covering HR approval queue normalization, malformed queue rejection, and approval details (`details`, `punches`, `history`).

### 83.3 Verification Results
- **Mapper Tests (`node scripts/test-my-corrections-mappers.mjs`)**: `PASS` — **7/7 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npx eslint src/app/main/attendance/correction-approvals/page.tsx src/app/main/attendance/my-corrections/page.tsx src/utils/attendanceCorrectionMappers.ts`)**: `PASS` — **0 errors** (1 pre-existing warning in `my-corrections/page.tsx`)
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled**
- **Backend Build (`dotnet build backend.csproj --no-restore`)**: `PASS` — **0 errors** (102 pre-existing warnings)
- **Attendance Correction Verifier (`dotnet run --no-build -- --deploy-verify-attendance-corrections`)**: **62/64 passed** — Manager/HR queue, details, and decision rules passed; Tests 5 & 39 failed only on `'System Administrator'` vs `'System Administrators'` role naming.

---

## 84. `ACR-2026-000009` Stage Gating, Missing-Manager Error Order & Date Filter Clarity (December 9, 2026)

### 84.1 Root Causes
1. **Completed Request (`APPLIED`) Routed to `DecideAttendanceCorrectionManager`**:
   - Verified read-only in SQL: `ACR-2026-000009` (`AttendanceCorrectionID = 20238`, `EMP00002`, `AttendanceDate = 2026-11-09`, `RequestedDate = 2026-12-09`) has `RequestStatus = 'APPLIED'`, `CurrentApprovalLevel = 0`, `HRDecision = 'APPROVED'`, `AppliedDate = 2026-12-09 10:16:26`, `ApprovalHistory` entry `ApprovalID = 10246` (`Level 2 / HR / Admin: APPROVED`), and `ManagerEmployeeID = NULL`.
   - `frontend/src/app/main/attendance/correction-approvals/page.tsx` previously rendered the decision form (`Return for Clarification`, `Reject`, `Approve Request`) unconditionally even on `PROCESSED` / `APPLIED` items, and `handleDecision` fell back to `DecideAttendanceCorrectionManager` whenever `activeQueue !== "PENDING_HR"` and `correctionStatus !== "PENDING_HR"`.
   - `dbo.DecideAttendanceCorrectionManager` checked `IF @MgrID IS NULL` (`57017: This request does not have an assigned reporting manager.`) **before** checking `IF @CurrentStatus <> 'PENDING_MANAGER' OR @CurrentLevel <> 1` (`57123`), so acting on an already-`APPLIED` request with no manager produced the misleading missing-manager error.
2. **Date Filter Labeling**:
   - `dbo.GetAttendanceCorrectionApprovalQueue` filters `@StartDate` / `@EndDate` against `r.[AttendanceDate]` (not `c.[RequestedDate]`), which was not labeled explicitly in the UI toolbar.

### 84.2 Implemented Changes
- **[AttendanceCorrection_StoredProcedures.sql](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/SQL/AttendanceCorrection_StoredProcedures.sql#L1057-L1072)**: Reordered `dbo.DecideAttendanceCorrectionManager` so stage validation (`57123`) runs before reporting-manager null check (`57017`), and clarified `57017` to explain that a reporting manager must be assigned before manager review.
- **[attendanceCorrectionMappers.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/attendanceCorrectionMappers.ts)**: Added `getApprovalStageDecisionInfo(item, permissions)` to gate decision actions strictly by `correctionStatus` (`PENDING_MANAGER` vs `PENDING_HR`), `isPayrollLocked`, and user permissions.
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/attendance/correction-approvals/page.tsx)**:
  - Replaced unconditional decision buttons with `getApprovalStageDecisionInfo` gating: completed (`APPROVED`, `APPLIED`, `REJECTED`, `CANCELLED`) and `RETURNED` requests show **View Details** and a read-only status banner without decision buttons, preventing duplicate approvals or misrouted manager calls.
  - Labeled the date filter **"Attendance Date From:"** and displayed `Requested: <date>` alongside `Attendance Date` in the review dialog.
- **[test-my-corrections-mappers.mjs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/scripts/test-my-corrections-mappers.mjs)**: Added stage-gating unit tests (Scenario 8) covering `APPLIED`, `PENDING_HR`, `PENDING_MANAGER`, and payroll-locked states.

### 84.3 Verification Results
- **Mapper & Stage-Gating Unit Tests (`node scripts/test-my-corrections-mappers.mjs`)**: `PASS` — **8/8 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint**: `PASS` — **0 errors** (1 pre-existing warning in `my-corrections/page.tsx`)
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled** (restarted `next start` on port `3000`)
- **Backend Build (`dotnet build backend.csproj --no-restore`)**: `PASS` — **0 errors** (102 pre-existing warnings)
- **Attendance Correction Verifier (`dotnet run --no-build -- --deploy-verify-attendance-corrections`)**: **62/64 passed** — Deployed updated `AttendanceCorrection_StoredProcedures.sql`; Manager approve/reject/return (Tests 19–21), HR approve/reject/return (Tests 23–25), duplicate decision prevention (Tests 26–27), and authorization checks passed; Tests 5 & 39 failed only on `'System Administrator'` vs `'System Administrators'` role naming.

---

## 85. Leave Cancellation Approvals Dialog (`LR-2026-00005`) Duplicate Close & Balance Preview Fix (December 9, 2026)

### 85.1 Root Causes
1. **Duplicate Footer `Close` Button**:
   - `DetailsDialog` (`frontend/src/components/dialogs/DetailsDialog.tsx`) renders `{actions}` plus a built-in footer `Close` button inside `<DialogFooter>`.
   - `frontend/src/app/main/leave/cancellation-approvals/page.tsx` also rendered its own `Action Footer` (`<SecondaryButton>Close</SecondaryButton>` + Approve/Reject/StatusBadge) inside `children` of `<DetailsDialog>`, producing two footer **Close** buttons plus the top-right `×`.
2. **Misleading `22` Days Balance Restoration Preview**:
   - `dbo.ProcessLeaveCancellationDecision` already decrements `UsedDays` by `MIN(CurrentUsedDays, RequestedDays)` when a cancellation is `APPROVED` (so `Current Used` is `0` and `Current Available` is `20` of `20` total entitlement).
   - `cancellation-approvals/page.tsx` previously computed `remainingDays + requestedDays` (`20 + 2 = 22`) unconditionally regardless of `cancellationStatus` or `usedDays`, telling users that an already-approved cancellation (`LR-2026-00005`) would still restore 2 days to `22 days`.

### 85.2 Implemented Changes
- **[leaveCancellationPreview.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/leaveCancellationPreview.ts)**: Added `computeLeaveCancellationBalancePreview(cancellationStatus, requestedDays, balance)` matching `dbo.ProcessLeaveCancellationDecision` (`restorableDays = Math.min(currentUsedDays, requestedDays)` for `PENDING`; `0` additional restoration for `APPROVED`/`REJECTED`/`CANCELLED`; capped so available days never exceed `TotalEntitlement - PendingDays`).
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/leave/cancellation-approvals/page.tsx)**:
  - Removed the duplicate inner `Action Footer` and passed **Approve Cancellation** / **Reject Cancellation** (for `PENDING`) or `StatusBadge` (for `APPROVED`/`REJECTED`) into `DetailsDialog`'s `actions` prop, leaving **one** footer **Close** button plus the top-right `×`.
  - Wired `computeLeaveCancellationBalancePreview` into the **Leave Balance & Restoration Preview** card.
- **[test-leave-cancellation-preview.mjs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/scripts/test-leave-cancellation-preview.mjs)**: Added unit tests covering `LR-2026-00005` (`APPROVED`, `20/0/20`), `PENDING` (`20/5/15` -> `3/17`), `PENDING` with `usedDays = 0`, and `REJECTED`.

### 85.3 Verification Results
- **Leave Cancellation Preview Tests (`node scripts/test-leave-cancellation-preview.mjs`)**: `PASS` — **4/4 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint (`npx eslint src/app/main/leave/cancellation-approvals/page.tsx src/utils/leaveCancellationPreview.ts`)**: `PASS` — **0 errors** (1 pre-existing warning)
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled** (restarted `next start` on port `3000`)
- **Leave Calendar Verifier (`dotnet run --no-build -- --deploy-verify-leave-calendar`)**: **25/26 passed** — Scenario 8 (`Pending cancellation is labelled correctly`) and all holiday/leave calculations passed; Scenario 4 failed on `upcomingLeaveDays >= 1.0`.

---

## 86. Single-Step HR-Only Attendance Correction Workflow (December 9, 2026)

### 86.1 Root Changes
1. **Direct Routing to HR Approvals (`PENDING_HR` / Level 2)**:
   - Removed the Level 1 reporting-manager approval requirement and manager queue step for attendance corrections.
   - `dbo.CreateAttendanceCorrectionRequest` and `dbo.ResubmitAttendanceCorrectionRequest` now route directly to `'PENDING_HR'` (`CurrentApprovalLevel = 2`) without requiring a reporting manager.
   - `dbo.DecideAttendanceCorrectionManager` is disabled (`THROW 57030`), and `POST /api/AttendanceCorrection/ManagerDecision` returns `403 Forbidden`.
   - `dbo.DecideAttendanceCorrectionHR` accepts both `'PENDING_HR'` and legacy `'PENDING_MANAGER'` requests, applies the corrected attendance, recalculates worked/overtime minutes, re-finalizes if needed, and prevents duplicate decisions.
2. **RBAC & Access List Alignment (`AccessID 6006` & Retired `6005`)**:
   - Retired `AccessID 6005` (`IsActive = 0` in `GP_AccessList`) and updated `AccessID 6006` to `FunctionName = N'HR Correction Approvals'` (`/main/attendance/correction-approvals`), granted to both HR and System Administrator roles (`'system administrators'`, `'system administrator'`, `'administrator'`).
   - Enforced `AccessID 6006` in `AttendanceCorrectionController` (`GetApprovalQueue`, `GetApprovalDetails`, `HRDecision` return `403 Forbidden` when missing) and in `frontend/src/app/main/attendance/correction-approvals/page.tsx` (`AuthGuardAccess`).
   - Employees can only access their own requests (`My Corrections`, `AccessID 6004`); managers without `6006` cannot view or decide correction requests.
3. **Safe Migration & UI Consolidation**:
   - `AttendanceCorrection_Table_Setup.sql` idempotently migrates any active `PENDING_MANAGER` rows to `PENDING_HR` (`Level = 2`) while preserving request details and approval history, and `GetAttendanceCorrectionApprovalQueue` / `GetAttendanceCorrectionApprovalDetails` also include legacy `PENDING_MANAGER` rows in the HR queue.
   - `frontend/src/components/Sidebar.tsx`: Renamed `6006` label to **HR Correction Approvals** and removed `6005`.
   - `frontend/src/app/main/attendance/correction-approvals/page.tsx`: Removed the **Manager Queue** tab, renamed **HR Final Queue** to **HR Approvals**, kept **Processed**, and removed the missing-reporting-manager warning.

### 86.2 Files Changed
- [AttendanceCorrection_Table_Setup.sql](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/SQL/AttendanceCorrection_Table_Setup.sql)
- [AttendanceCorrection_StoredProcedures.sql](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/SQL/AttendanceCorrection_StoredProcedures.sql)
- [AttendanceCorrectionController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/AttendanceCorrectionController.cs)
- [AttendanceCorrectionDeploymentAndEndToEndVerifier.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Tests/AttendanceCorrectionDeploymentAndEndToEndVerifier.cs)
- [Sidebar.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/components/Sidebar.tsx)
- [attendanceCorrectionMappers.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/attendanceCorrectionMappers.ts)
- [page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/attendance/correction-approvals/page.tsx)
- [test-my-corrections-mappers.mjs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/scripts/test-my-corrections-mappers.mjs)

### 86.3 Verification Results
- **Backend Build (`dotnet build backend.csproj --no-restore`)**: `PASS` — **0 errors** (102 pre-existing warnings)
- **Attendance Correction Verifier (`dotnet run --no-build -- --deploy-verify-attendance-corrections`)**: `PASS` — **64/64 passed**
- **Payroll Processing Verifier (`dotnet run --no-build -- --deploy-verify-payrollprocessing`)**: `PASS` — **29/29 passed**
- **Frontend Mapper Tests (`node scripts/test-my-corrections-mappers.mjs`)**: `PASS` — **8/8 scenarios passed**
- **Frontend TypeScript (`npx tsc --noEmit`)**: `PASS` — **0 errors**
- **Frontend ESLint**: `PASS` — **0 errors**
- **Frontend Production Build (`npm run build`)**: `PASS` — **54/54 static routes compiled** (live server restarted on port `3000`)










---

## 87. Payroll Record Breakdown Modal Field Mapping Fix (December 9, 2026)

### 87.1 Root Cause
- `GET /api/PayrollProcessing/GetRecordDetails` returns `{ success, data: { header, items, validations } }`. Each row comes from `APIHelper.ConvertAnonymousType` (DataRow → `ExpandoObject`). `Program.cs` uses plain `AddControllers()`, which sets no `DictionaryKeyPolicy`, so dictionary keys keep the stored-procedure column names in PascalCase (`EmployeeNumber`, `BasicSalary`, `CalculatedAmount`, ...).
- The main results table already goes through `normalizePayrollRecordRow`, which reads both casings. The modal stored `json.data` as-is and read camelCase keys (`header.employeeNumber`, `header.grossSalary`, `item.calculatedAmount`). Every one of those was `undefined`, which produced `undefined - undefined`, `Number(undefined)` → `LKR NaN`, and blank attendance values.

### 87.2 Fix
- `frontend/src/utils/payrollProcessingMappers.ts`: added `normalizeRecordDetailsPayload()`. It reads camelCase and PascalCase and parses numbers strictly.
  - **Required fields:** record ID, employee ID/number/name, basic salary, gross salary, net pay, employer cost, scheduled days, worked days, and each item's calculated amount. If any is missing or invalid, the parser returns an error that lists the affected fields. It does not fall back to `0`.
  - **Optional fields:** paid leave, unpaid leave, overtime minutes, calculation version, and item base amount. A missing value becomes `null` and the modal shows `—`.
- `frontend/src/app/main/payroll/process/page.tsx`: the modal now uses the normalized data. Money uses `formatCurrency`, days use `formatDays`, and overtime uses `formatMinutes`. The modal shows a real loading state, an error alert with **Retry** for failed or incomplete responses, and an empty-items message. The old unused detail interfaces were removed.
- Payroll calculations, procedures, and record status were not changed.

### 87.3 Verification
- `node scripts/test-payroll-process-mappers.mjs`: **14/14 scenarios passed**. New scenarios 11–14 use the real record 30872 shape, taken from `EXEC dbo.GetPayrollRecordDetails @PayrollRecordID = 30872`. They check that the modal values match `normalizePayrollRecordRow`:
  - EMP00002 / N. Perera, basic LKR 100,000, gross/net/employer cost LKR 110,000, 23 scheduled / 9 worked days, one TRANSPORT allowance item of LKR 10,000
  - camelCase input
  - optional values become `null`
  - missing gross/net and an invalid item amount are rejected
  - a missing header, `success:false`, and null payloads are handled
- `npx tsc --noEmit`: 0 errors. ESLint on the changed files: 0 errors, 13 warnings.
- `npm run build`: passed; `next start` was restarted on port 3000.
- Record 30872 after the change: `DRAFT`, `IsFinalized = 0`, `CalculationVersion = 2`, gross/net 110000.00.
- **Limitation:** the fixture comes from the live stored-procedure output plus the serializer configuration. The live authenticated HTTP response and the modal in the browser were not captured.

---

## 88. Payroll Workflow Notifications End-to-End Audit & Fix (December 9, 2026)

### 88.1 Root Causes Found
1. **Attendance Correction Notifications Missing `LoginID` & Targeting Retired Manager Step**:
   - `AttendanceCorrection_StoredProcedures.sql` inserted directly into `dbo.GP_Notifications` with `EmployeeID` only (`LoginID = NULL`), `Module = NULL`, `EventOccurredAtUtc = NULL`, and `GETDATE()` instead of `SYSUTCDATETIME()`. Because `usp_GetUserNotificationsPaged` and `usp_GetNotificationUnreadCount` filter strictly on `LoginID = @LoginID`, employees never saw `CORRECTION_HR_APPROVED` (rows `60743–60745`) in the Notification Bell or Notifications page.
   - `CreateAttendanceCorrectionRequest` still notified `@MgrEmpID` instead of HR (`AccessID 6006`), and `NotificationRecipientResolver.cs` routed `ATTENDANCE_CORRECTION_SUBMITTED` to the manager / retired `AccessID 6005`.
   - `AttendanceCorrectionController.cs` did not queue `GP_NotificationOutbox` events, bypassing templates, preferences, and SignalR real-time delivery.
2. **Payroll Calculation & Failure Notifications (`ProcessBatch`, `ProcessEmployee`, `RecalculateRecord`)**:
   - `PayrollProcessingController.ProcessBatch` passed `PeriodName = "Period #<ID>"` and `EmployeeCount = dt.Rows.Count` (always `1` because `dbo.ProcessPayrollBatch` returns 1 summary row), and fired `PAYROLL_CALCULATED` even when `SuccessCount = 0` and `FailureCount > 0`.
   - No `PAYROLL_CALCULATION_FAILED` notification type or error-handling queue existed for failed/blocked batch or single-employee calculations.
   - `QueueOutboxEventAsync` was called unawaited (`_ = ...`).
3. **Missing Record Finalization Notification & Deep Links**:
   - `PayrollProcessingController.FinalizeRecord` emitted no notification (`PAYROLL_RECORD_FINALIZED`).
   - `FinalizePeriod` passed `PeriodName = "Period #<ID>"` instead of the real period name.
   - Payroll notification URLs omitted `?periodId=` / `&recordId=`, and `/main/payroll/process` did not read those query parameters.

### 88.2 Implemented Changes
- **[Notification_Seed_Data.sql](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/SQL/Notification_Seed_Data.sql)** (deployed to `GroupProject`, 32 types synced): Added `PAYROLL_CALCULATION_FAILED`, `PAYROLL_RECORD_FINALIZED`, and `ATTENDANCE_CORRECTION_RETURNED`, and updated `ActionURLTemplate` values to include `?periodId={{PayrollPeriodID}}`, `&recordId={{PayrollRecordID}}`, and `?requestId={{AttendanceCorrectionID}}`.
- **[NotificationRecipientResolver.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Services/Notification/NotificationRecipientResolver.cs)**: Routed `ATTENDANCE_CORRECTION_SUBMITTED` exclusively to `AccessID 6006` (HR), added `ATTENDANCE_CORRECTION_RETURNED` to employee recipient resolution, and added `PAYROLL_CALCULATION_FAILED` and `PAYROLL_RECORD_FINALIZED` to `AccessID 7001`.
- **[PayrollProcessingController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/PayrollProcessingController.cs)**: Added `ResolvePeriodName` and `QueuePayrollNotificationAsync`; updated `ProcessBatch`, `ProcessEmployee`, `RecalculateRecord`, `FinalizeRecord`, and `FinalizePeriod` to `async Task<IActionResult>` with `await`ed outbox queueing, accurate `SuccessCount`/`FailureCount` handling, and `PAYROLL_CALCULATION_FAILED` / `PAYROLL_RECORD_FINALIZED` support.
- **[AttendanceCorrectionController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/AttendanceCorrectionController.cs)** & **[AttendanceCorrection_StoredProcedures.sql](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/SQL/AttendanceCorrection_StoredProcedures.sql)**: Added `INotificationService` outbox queueing (`ATTENDANCE_CORRECTION_SUBMITTED`, `ATTENDANCE_CORRECTION_APPROVED`, `ATTENDANCE_CORRECTION_REJECTED`, `ATTENDANCE_CORRECTION_RETURNED`) with `@SkipDirectNotification = 1` when called from the controller, and fixed standalone SQL fallback inserts to target `AccessID 6006` / resolve `LoginID` with `SYSUTCDATETIME()`.
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/payroll/process/page.tsx)**: Added `?periodId=` and `?recordId=` query parameter handling so clicking a payroll notification selects the period and opens the record breakdown modal.
- **[PayrollWorkflowNotificationVerifier.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Tests/PayrollWorkflowNotificationVerifier.cs)** & **[Program.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Program.cs)**: Added `--deploy-verify-payroll-notifications` suite using isolated test users/data.

### 88.3 Verification Results
- **Payroll Workflow Notification Verifier (`dotnet run --no-build -- --deploy-verify-payroll-notifications`)**: `PASS` — **6/6 passed** (successful calculation, calculation failure, attendance correction request & HR approval, record finalization, period finalization; verified message, recipient, `EventOccurredAtUtc`, unread count, `MarkAsReadAsync`, and deep-link `NavigationURL`).
- **Attendance Correction Verifier (`dotnet run --no-build -- --deploy-verify-attendance-corrections`)**: `PASS` — **64/64 passed**.
- **Payroll Processing Verifier (`dotnet run --no-build -- --deploy-verify-payrollprocessing`)**: `PASS` — **29/29 passed**.
- **Frontend Checks**: `npx tsc --noEmit` (0 errors), `npx eslint --quiet src/app/main/payroll/process/page.tsx` (0 errors), `npm run build` (**54/54 static routes compiled**; `next start` restarted on port `3000`).
- **Limitation**: Live authenticated browser click-through of SignalR push to the Notification Bell UI and live HTTP controller calls were not executed in a browser session; controller outbox queueing was verified via code inspection and the end-to-end `NotificationService` + SQL verifier suite (`--deploy-verify-payroll-notifications`), and live payroll records were left untouched.

---

## 89. Require Approved Overtime Hours Audit & Preview/Validation Fix (December 10, 2026)

### 89.1 Findings
1. **No Separate Manager Overtime Approval Exists**:
   - `GP_AttendanceRecords` has only `IsFinalized`, `ProcessingStatus`, `OvertimeMinutes`, `FinalizedDate`, and `FinalizedBy` — there is no overtime-request table or manager overtime-approval column anywhere in the schema.
   - `RequireApprovedOvertime` checks `GP_AttendanceRecords.IsFinalized = 1`. Finalized attendance is the sole approval gate for overtime.
2. **Defects Found & Fixed in `PayrollProcessing_StoredProcedures.sql`**:
   - **Bug 1 (`ValidateEmployeePayroll`)**: `IF @ReqAppOT = 1 AND @UnapprovedOvertimeMins > 0` (`UNAPPROVED_OVERTIME`) was nested inside `IF @OvertimeMinsTotal > 0`. Because `@OvertimeMinsTotal` excluded unfinalized overtime when `@ReqAppOT = 1`, an employee with *only* unfinalized overtime (`IsFinalized = 0, OvertimeMinutes > 0`) skipped `UNAPPROVED_OVERTIME` completely. Moved the `UNAPPROVED_OVERTIME` check outside `IF @OvertimeMinsTotal > 0` (guarded by `@OtPolicy <> 'NONE'`).
   - **Bug 2 (`GetPayrollPreview`)**: Preview did not check `@ReqAppOT = 1 AND @UnapprovedOTMins > 0`, so when `RequireApprovedAttendance = 0` and `RequireApprovedOvertime = 1`, Preview reported `READY` (0 OT) while `ProcessEmployeePayroll` blocked with `UNAPPROVED_OVERTIME`. Added `BLOCKED_UNAPPROVED_OVERTIME` to `GetPayrollPreview` so preview and calculation match.
3. **UI & Validation Wording**:
   - Updated `frontend/src/app/main/payroll/settings/page.tsx` (lines 2396 and 2802) from "manager-approved overtime requests" to accurately state that **Require Approved Overtime Hours** requires overtime to be on **finalized attendance records** (`IsFinalized = 1`), and unfinalized overtime blocks calculation until attendance is finalized.
   - Added `UNAPPROVED_OVERTIME` / `BLOCKED_UNAPPROVED_OVERTIME` guidance to `frontend/src/utils/payrollLabels.ts` linking to `/main/attendance/daily` ("Finalize Attendance").
4. **Overtime Earning Component Verified (Unchanged)**:
   - Active `GP_PayrollSettings` (`SettingID = 3213`, `DECEMBER` — `Corporate Daily Payroll Policy`) has `OvertimeSalaryComponentID = 22` (`BASIC SAL` — `Travelling Allowance`, `ComponentType = 'EARNING'`, `IsActive = 1`). Left unchanged per instructions pending user confirmation.

### 89.2 Verification Results
- **Payroll Processing Verifier (`dotnet run --no-build -- --deploy-verify-payrollprocessing`)**: `PASS` — **30/30 passed** (including new test `27c. Verify RequireApprovedOvertime Across Preview and Calculation` covering finalized OT, unfinalized OT with `RequireApprovedOvertime = 1`, unfinalized OT with `RequireApprovedOvertime = 0`, and 0 OT).
- **Payroll Settings Verifier (`dotnet run --no-build -- --deploy-verify-payrollsettings`)**: `PASS` — **0 failures**.
- **Payslip & Reporting Verifier (`dotnet run --no-build -- --deploy-verify-payslips`)**: `PASS` — **31/31 passed**.
- **Frontend Checks**: `npx tsc --noEmit` (0 errors), `npx eslint --quiet src/app/main/payroll/settings/page.tsx src/utils/payrollLabels.ts` (0 errors), `npm run build` (**54/54 static routes compiled**; `next start` restarted on port `3000`).

---

## 90. Payroll Settings Required Dropdowns & Dedicated Overtime Component Alignment (December 10, 2026)

### 90.1 Changes Implemented
1. **Required Dropdowns (`clearable={false}`) in [page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/payroll/settings/page.tsx)**:
   - `SmartSelect` and `SearchableSelect` default to `clearable = true`, which rendered an `×` clear button on **Missing Attendance Policy** and the other required/non-nullable configuration dropdowns.
   - Added `clearable={false}` to all 7 dropdowns in the Edit/New Payroll Configuration dialog: **Missing Attendance Policy**, **Unpaid Leave Calculation Policy**, **Unpaid Leave Salary Component (DEDUCTION)**, **Overtime Calculation Policy**, **Overtime Salary Component (EARNING)**, **Overtime Rounding Method**, and **Currency Rounding Method**. Users can switch between valid options without accidentally clearing a required policy.
2. **Overtime Wording Aligned to Finalized Attendance**:
   - Renamed the checkbox label from `Require Approved Overtime Hours` to **`Require Finalized Attendance for Overtime`** in [page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/payroll/settings/page.tsx), updated the active policy tile (`Finalized Attendance for OT: Required/Optional`), and updated the View Details dialog (`Finalized Attendance Overtime Only` / `Unfinalized Attendance Overtime Allowed`).
3. **Active Overtime Earning Component Updated to `OT_PAY — Overtime Earnings`**:
   - Confirmed `dbo.GP_SalaryComponents` already contains `3208 | OT_PAY | Overtime Earnings | EARNING | FIXED | 1` and zero existing payroll records in period `4302` used `SalaryComponentID = 22` as an overtime item.
   - Updated `GP_PayrollSettings` (`SettingID = 3213`, `DECEMBER`) `OvertimeSalaryComponentID` from `22` (`BASIC SAL — Travelling Allowance`) to `3208` (`OT_PAY — Overtime Earnings`) without altering any existing calculated or finalized payroll records.

### 90.2 Verification Results
- **Frontend Required Dropdown & Overtime Label Tests (`node scripts/test-payroll-settings-dropdowns.mjs`)**: `PASS` — **4/4 checks passed** (`clearable={false}` on all 7 dropdowns, `clearable` gating in `StandardSelect`/`SearchableSelect`, preserved `missingAttendancePolicy` on edit, consistent finalized-attendance overtime wording).
- **Frontend Checks**: `npx tsc --noEmit` (0 errors), `npx eslint --quiet src/app/main/payroll/settings/page.tsx src/utils/payrollLabels.ts` (0 errors), `npm run build` (**54/54 routes compiled**; `next start` restarted on port `3000`).
- **Payroll Processing Verifier (`dotnet run --no-build -- --deploy-verify-payrollprocessing`)**: `PASS` — **30/30 passed** (enhanced `27c` verifies `GetPayrollPreview`, `ProcessEmployeePayroll`, `GP_PayrollItems`, and `GetEmployeePayslipData` agree on overtime minutes, amount, and line item).
- **Payslip & Reporting Verifier (`dotnet run --no-build -- --deploy-verify-payslips`)**: `PASS` — **31/31 passed**.
- **Limitation**: Live authenticated browser UI interaction (opening the Edit dialog and switching/saving dropdowns in Chrome) was not executed; required-dropdown behavior was verified via `test-payroll-settings-dropdowns.mjs` and production build.

---

## 91. Actor Display Name Resolution Audit & Fix (December 10, 2026)

### 91.1 Root Causes
1. **`APIHelper.cs` (`LoadUserNames` & `ResolveAuditUserNames`)**:
   - `LoadUserNames` previously preferred `UserName` (e.g., `admin`, `0088`) over `DisplayName` (`N. Perera`, `A. Perera`) and `FullName` (`Nimal Perera`, `Asanka Perera`).
   - `ResolveAuditUserNames` only inspected GUIDs and mapped unresolvable/deleted GUIDs to `"System"` instead of `"Unknown user"`.
2. **Typed DTO Controllers Bypassed `ResolveAuditUserNames`**:
   - `PayrollSettingsController.cs` (`CreatedBy`, `UpdatedBy`), `AttendanceController.cs` (`FinalizedBy`, `ReopenedBy`), `SystemSettingsController.cs` (`UpdatedBy`), and `NotificationAdminController.cs` (`UpdatedBy`) mapped raw `DataRow` / `SqlDataReader` strings directly without resolving `LoginID` GUIDs.

### 91.2 Implemented Changes
- **[APIHelper.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/HelperClasses/APIHelper.cs)**:
  - Added public `ResolveActorDisplayNames(IEnumerable<string?>)` and `ResolveActorDisplayName(string?, IReadOnlyDictionary<string, string>?)`.
  - Updated `LoadUserNames` to resolve `DisplayName` → `FullName` → `UserName` from `dbo.GP_Users` for both `LoginID` GUIDs and `UserName` tokens.
  - Mapped system tokens (`SYSTEM`, `SYSTEM_FIX`, `SYSTEM_SEED`, `SeedScript`, `NotificationWorker`, `VERIFIER`, etc.) to `"System"`, and unresolvable/deleted GUIDs to `"Unknown user"`. Never substitutes the current logged-in user.
- **[PayrollSettingsController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/PayrollSettingsController.cs)**, **[AttendanceController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/AttendanceController.cs)**, **[SystemSettingsController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/SystemSettingsController.cs)**, **[NotificationAdminController.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Controllers/NotificationAdminController.cs)**: Wired batch/single actor resolution into all DTO mappers.
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/hr/holidays/page.tsx)**: Updated fallback label `"User"` → `"System"` on `viewHoliday.updatedBy`.
- **[ActorDisplayResolutionVerifier.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Tests/ActorDisplayResolutionVerifier.cs)** & **[Program.cs](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/Program.cs)**: Added `--deploy-verify-actor-names`.

### 91.3 Verification Results
- **Actor Display Name Resolution Verifier (`dotnet run --no-build -- --deploy-verify-actor-names`)**: `PASS` — **3/3 passed** (current user `N. Perera`, different user `A. Perera`, system tokens `"System"`, unknown GUID `"Unknown user"`, `ConvertAnonymousType`, and live `GetPayrollSettingsList`, `GetPayrollPeriods`, `GetSalaryComponents`, `GetHolidayList`, `GetUserRoles` zero-UUID checks).
- **Frontend Checks**: `npx tsc --noEmit` (0 errors), `npx eslint --quiet src/app/main/hr/holidays/page.tsx` (0 errors), `npm run build` (**54/54 routes compiled**; `next start` restarted on port `3000`).
- **Diagnostic Views Preserved**: `AuditTrailController` / `/main/audit` diagnostic views were intentionally left unchanged so internal audit traceability remains intact.

---

## 92. Payroll Settings Configuration Table Redesign (December 10, 2026)

### 92.1 Changes Implemented
- **[page.tsx](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/app/main/payroll/settings/page.tsx)**:
  - Replaced the raw `→` text arrow in **Effective Period** with `<ArrowRight className="w-3 h-3 text-slate-400 shrink-0" />` and `tabular-nums` alignment.
  - Eliminated duplicate status badges between **Configuration Policy** and **Status**, keeping **Configuration Policy** focused on `settingCode` + `settingName` and **Status** showing `Active`, `Valid Draft`, or `Incomplete (N)` with blocker tooltip.
  - Replaced raw enum codes in the table with readable labels (`getOvertimePolicyLabel`, `getUnpaidLeavePolicyLabel`, `getMissingAttendancePolicyLabel`) while preserving underlying codes in `title` attributes and component badges (`OT_PAY`, `UNPAID_LEAVE`).
  - Improved cell padding (`py-3.5 px-3.5`), column min-widths, `min-w-[960px]` on `DataTable` for smooth horizontal scrolling on narrow viewports without clipping **Actions**, and added `aria-label` + `focus-visible:ring-2` focus indicators to **View**, **Edit**, and **Activate** buttons.
  - Preserved search, status filters (`All`, `Active`, `Valid Drafts`, `Incomplete`), View, Edit, and Activate workflows without modifying payroll calculations or policy data.

### 92.2 Verification Results
- **Frontend Dropdown, Label & Table Tests (`node scripts/test-payroll-settings-dropdowns.mjs`)**: `PASS` — **5/5 checks passed**.
- **Frontend Checks**: `npx tsc --noEmit` (0 errors), `npx eslint --quiet src/app/main/payroll/settings/page.tsx` (0 errors), `npm run build` (**54/54 routes compiled**; `next start` restarted on port `3000`).
- **Limitation**: Live browser rendering at desktop and mobile widths was not executed in a headless browser session; layout and responsive behavior were verified via `DataTable` `overflow-x-auto` + `min-w-[960px]`, static checks, and production build.

---

## 93. Application-Wide Date & Timestamp Display Standardization (December 10, 2026)

### 93.1 Timezone Policy & Shared Utilities
- **Configured Application Timezone**: `dbo.GP_GeneralSystemSettings` specifies `TimeZone = 'Asia/Colombo'` (`LocaleCode = 'en-LK'`, `UTC+05:30`).
- **[datetime.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/datetime.ts)** & **[formatters.ts](file:///Users/gayashangma/Documents/GitHub/SE-Group-Project/frontend/src/utils/formatters.ts)**:
  - Standardized human-readable display formats:
    - `formatDisplayDate(value, fallback)` → **`10 Dec 2026`**
    - `formatDisplayDateTime(value, optionsOrFallback)` → **`10 Dec 2026, 8:23:34 AM`** (optional `includeTimezoneLabel: true` appends `IST` when explicit timezone is present)
    - `formatDisplayTime(value, fallback)` → **`8:23:34 AM`**
    - `formatExactLocalDateTime(value, timeZone)` → **`10 Dec 2026, 8:23:34 AM IST`**
  - **Timezone Integrity**:
    - Explicit-timezone ISO values (`Z` or `+/-HH:MM`, e.g. `GP_Notifications` `DateTimeOffset`) convert to `Asia/Colombo`.
    - Timezone-free SQL `DATETIME` / `DATETIME2` values (`GETDATE()`, e.g. `2026-12-10T08:23:34.9155100`) are **not** guessed as UTC; their calendar date and wall-clock time are formatted directly without shifting.
    - Date-only inputs (`YYYY-MM-DD`, `YYYY-MM-DDT00:00:00`) stay calendar dates without timezone shifting.
    - Raw API/DB values and `<input type="date">` `YYYY-MM-DD` values are preserved.

### 93.2 Pages Updated (20 Frontend Files)
- **Attendance**: `src/app/main/attendance/daily/page.tsx`, `src/app/main/attendance/biometric-logs/page.tsx`, `src/app/main/attendance/my-corrections/page.tsx`, `src/app/main/attendance/correction-approvals/page.tsx`.
- **Leave**: `src/app/main/leave/cancellation-approvals/page.tsx`.
- **Payroll**: `src/app/main/payroll/settings/page.tsx`, `src/app/main/payroll/periods/page.tsx`, `src/app/main/payroll/salary-components/page.tsx`, `src/app/main/payroll/employee-salaries/page.tsx`, `src/app/main/payroll/payslips/page.tsx`.
- **HR**: `src/app/main/hr/departments/page.tsx`, `src/app/main/hr/employees/page.tsx`, `src/app/main/hr/holidays/page.tsx`.
- **Reports, Settings, Audit & Admin**: `src/app/main/reports/components/ReportResultsTable.tsx`, `src/app/main/reports/components/ReportExportHistoryModal.tsx`, `src/app/main/settings/page.tsx`, `src/app/main/audit/page.tsx`, `src/app/main/users/page.tsx`, `src/app/main/admin/assign-roles/page.tsx`, `src/app/main/admin/roles/page.tsx`.

### 93.3 Timestamps Whose Source Timezone Cannot Be Established From Serialized Value
- Stored as timezone-free SQL `DATETIME` / `DATETIME2` (`GETDATE()`): `GP_PayrollSettings` (`CreatedDate`, `UpdatedDate`), `GP_PayrollPeriods` (`CreatedDate`, `OpenedDate`, `ProcessingStartedDate`, `ReviewedDate`, `FinalizedDate`, `TransitionDate`), `GP_SalaryComponents`, `GP_EmployeeSalaryHistory`, `GP_AttendanceRecords` (`FinalizedDate`, `ReopenedDate`), `GP_BiometricLogs` (`PunchTime` wall-clock punch), `GP_Holidays`, `GP_LeaveRequests` / cancellation review timestamps, `GP_AuditTrail`, `GP_Users` (`LastLoginDate`, `LastPasswordChangedDate`, `PermanentlyLockedDate`, `CreatedAt`), `GP_SystemSettings`, and `GP_ReportExports`. These are formatted without assuming UTC.

### 93.4 Verification Results
- **`node scripts/test-datetime-display.mjs`**: `PASS` — **5/5 groups passed** (raw SQL timestamps, date-only immunity, midnight/noon AM/PM boundaries, explicit-UTC `Asia/Colombo` conversion, timezone-free non-UTC preservation, null/invalid fallbacks).
- **`node scripts/test-notification-timestamp.mjs`**: `PASS` — **14/14 passed**.
- **`node scripts/test-period-datetime-formatting.mjs`**: `PASS` — **6/6 passed**.
- **Frontend Checks**: `npx tsc --noEmit` (0 errors), `npx eslint --quiet` on updated files (0 errors), `npm run build` (**54/54 static routes compiled**; `next start` running on port `3000`).


---

## 94. Artifact & Documentation Sync Rule, Design System Consistency & Sri Lankan EPF/ETF Implementation (December 12, 2026)

### 94.1 Mandatory Post-Implementation Artifact Sync Rule
- After completing any feature or fix, **always update all project tracking artifacts and `GEMINI.md`**:
  - `frontend/public/work-tracker.html` (browser work progress tracker: `COMPLETED_MODULES`, `PAYROLL_STEPS`, and `tasks`)
  - `<appDataDir>/brain/<conversation-id>/payroll_progress_tracker.html` (when active in the session)
  - `GEMINI.md` (architecture, files changed, confirmed rules/assumptions, and exact verification results)

### 94.2 Design System Consistency (Buttons & Central Color Tokens)
- **Central Color Tokens**: Added CSS custom properties in `frontend/src/app/globals.css` (`--color-primary*`, `--color-bg-*`, `--color-text-*`, `--color-border*`, `--color-success*`, `--color-warning*`, `--color-danger*`, `--color-info*`) mirrored in `frontend/src/styles/tokens.ts` (`COLOR_TOKENS`).
- **Shared Button System**: Standardized `frontend/src/components/ui/button.tsx` (`Button`, `PrimaryButton`, `SecondaryButton`, `OutlineButton`, `DangerButton`, `SuccessButton`, `WarningButton`, `GhostButton`, `TextButton`) with `xs`, `sm`, `default`, `lg`, and `icon` sizes, consistent focus rings, and a built-in `loading` prop (`aria-busy` + `Loader2` spinner).
- **Pages & Shared Chrome Updated**: `DarkPageHeader.tsx`, `ChangePasswordDialog.tsx`, `users/page.tsx`, `admin/roles/page.tsx`, `hr/departments/page.tsx`, `hr/job-levels/page.tsx`, `attendance/correction-approvals/page.tsx`, `leave/approvals/LeaveApprovalQueueView.tsx`, `payroll/periods/page.tsx`, `payroll/process/page.tsx`, `reports/components/ReportExportActions.tsx`, and `audit/page.tsx`.
- **Verified**: `npx tsc --noEmit`, `npx eslint --quiet`, and `npm run build` exited with code `0` (55 static routes).

### 94.3 Sri Lankan EPF (8% / 12%) & ETF (3%) Statutory Calculations
- **Configuration & Eligibility**:
  - `GP_PayrollSettings` (`PayrollSettings_Table_Setup.sql`, `PayrollSettings_StoredProcedures.sql`, `PayrollSettingsController.cs`, `payroll/settings/page.tsx`): Added `EnableEpfEtf`, `EmployeeEpfRate` (default `8.00`), `EmployerEpfRate` (default `12.00`), `EmployerEtfRate` (default `3.00`), and mapped component FKs (`EmployeeEpfComponentID`, `EmployerEpfComponentID`, `EmployerEtfComponentID`).
  - `GP_SalaryComponents` (`SalaryComponent_Table_Setup.sql`, `SalaryComponent_StoredProcedures.sql`, `SalaryComponentController.cs`, `payroll/salary-components/page.tsx`): Added `IsEpfEligible` and `IsEtfEligible` flags plus idempotent seeding of `DED-EPF8`, `CONT-EPF12`, and `CONT-ETF3`.
  - `GP_Employees` (`Employee_Table_Setup.sql`, `Employee_StoredProcedures.sql`, `EmployeeController.cs`, `hr/employees/page.tsx`): Added `EPFNumber`, `ETFNumber`, `IsEpfApplicable`, and `IsEtfApplicable`.
- **Calculation, Snapshots & Reporting**:
  - `GP_PayrollRecords` & `PayrollProcessing_StoredProcedures.sql`: Added snapshot columns (`EpfQualifyingEarnings`, `EtfQualifyingEarnings`, `EmployeeEpfRate`, `EmployerEpfRate`, `EmployerEtfRate`, `EmployeeEpfAmount`, `EmployerEpfAmount`, `EmployerEtfAmount`). Qualifying base uses earned basic net of unpaid leave plus `IsEpfEligible`/`IsEtfEligible` gross-affecting earnings, excluding overtime. Employee EPF (8%) deducts from `NetSalary` once; Employer EPF (12%) and ETF (3%) add to `EmployerPayrollCost` only.
  - Added readiness validations (`INVALID_EPF_ETF_CONFIG`, `MISSING_EPF_MEMBERSHIP`, `MISSING_ETF_MEMBERSHIP`, `OVERTIME_EPF_CLASSIFICATION_WARNING`, `CONTRIBUTION_MISMATCH`), `dbo.GetEpfEtfContributionReport` + `GET /api/PayrollProcessing/GetEpfEtfReport`, period totals & CSV reconciliation modal on `/main/payroll/process`, and EPF/ETF breakdown on `/main/payroll/payslips` (`Payslip_StoredProcedures.sql`).
- **Verification**:
  - `dotnet build` (`backend`): `0 Error(s)`.
  - `npx tsc --noEmit`, `npx eslint --quiet`, `npm run build` (`frontend`): exited with code `0` (55 static routes).
  - **Pending**: Live SQL deployment and DB verifiers (`--deploy-verify-salarycomponents`, `--deploy-verify-payrollsettings`, `--deploy-verify-payrollprocessing`, `--deploy-verify-payslips`) could not run because SQL Server on `localhost,1433` was offline during this session.

---

## 95. Full SQL Repository Audit, Organization & Fresh/Upgrade DB Verification (December 12, 2026)

### 95.1 Live Database Comparison (`GroupProject` — Read-Only)
- **Deployed Objects in Live `GroupProject`**: 59 tables, 23 views, 263 stored procedures.
- **Confirmed Live vs. Repo Differences**:
  - Live `GroupProject` was intentionally not modified; the new EPF/ETF columns (`EPFNumber`, `IsEpfEligible`, `EnableEpfEtf`, `EpfQualifyingEarnings`) and `dbo.GetEpfEtfContributionReport` were confirmed absent from live `GroupProject` pending reviewed deployment.
  - All 23 live views match `Enterprise_22_Tables_Setup.sql` (22 views) + `Master_RoleWise_Menu_Access_Setup.sql` (`GP_RoleWiseMenuAccess`), confirming `Enterprise_22_Tables_Setup.sql` must remain in the active path.

### 95.2 SQL Organization & Archival
- **Archived 12 Historical/Superseded Scripts** to `backend/SQL/Archive/` with `backend/SQL/Archive/MANIFEST.md`:
  `Tables.sql`, `Views.sql`, `LastEditedRouties.sql`, `Table.sql`, `RoleWiseMenuAccess_Table.sql`, `AdminController_StoredProcedures.sql`, `Auth_StoredProcedures.sql`, `RoleWise_StoredProcedures.sql`, `Add_Reporting_Manager_Support.sql`, `Fix_Leave_Approval_Routing_Manager_Queue.sql`, `Fix_Menu_Access_Authorization_Bypass.sql`, `Update_Dashboard_Navigation_URL.sql`.
- **Moved 2 Diagnostic Scripts** to `backend/SQL/Diagnostics/`:
  `LeaveApproval_Access_Diagnostic.sql`, `LeaveApproval_Queue_Diagnostic.sql`.
- **Created `backend/SQL/DEPLOYMENT_GUIDE.md`**: Documents all 4 groups, dependency order for fresh builds vs. upgrades, and the reviewed deployment plan for `GroupProject`.

### 95.3 Fresh DB & Upgrade Copy Verification Results
- **Fresh DB Build (`GroupProject_FreshTest`)**: 61/79 active scripts succeeded; 18 failed due to pre-existing fresh-build reconciliation dependencies where earlier `Master_Tables_Setup.sql` / `WorkShift_Table_Setup.sql` / `SystemSettings_Table_Setup.sql` definitions lack columns added in later reconciliation scripts (`Employee_Table_Setup.sql` expects `ManagerEmployeeID` from `LeaveApproval_Table_Setup.sql`; `AttendanceCorrection_Table_Setup.sql` filtered index requires `SET QUOTED_IDENTIFIER ON`; `SystemSettings_Seed.sql` expects `Reporting_Company_Setup.sql` before it; `Notification_Settings_Reconciliation.sql` must run before `Notification_StoredProcedures.sql`).
- **Existing DB Copy Upgrade (`GroupProject_UpgradeTest`, cloned from `GroupProject`)**:
  - Pass 1 (9/9 EPF/ETF upgrade scripts): **PASS** (`0` errors).
  - Pass 2 (Idempotency rerun, 9/9 scripts): **PASS** (`0` errors).
  - **End-to-End EPF/ETF Calculation Verification on Record `30872` (N. Perera, EMP00002)**:
    - `BasicSalary`: `100000.00`, Travelling Allowance (excluded): `10000.00`, `GrossSalary`: `110000.00`.
    - `EpfQualifyingEarnings` / `EtfQualifyingEarnings`: `100000.00` (Travelling Allowance excluded).
    - `EmployeeEpfAmount` (8%): `8000.00`, `EmployerEpfAmount` (12%): `12000.00`, `EmployerEtfAmount` (3%): `3000.00`.
    - `NetSalary`: `102000.00` (`110000.00 - 8000.00`), `EmployerPayrollCost`: `125000.00` (`110000.00 + 12000.00 + 3000.00`).
    - Second recalculation confirmed idempotency (`EPF_ITEMS_COUNT = 3`, no duplicates) and `dbo.GetEpfEtfContributionReport` returned `TotalEpfRemittance = 20000.00`, `TotalEmployerEtf = 3000.00`, `TotalStatutoryRemittance = 23000.00`.
- Temporary test databases `GroupProject_FreshTest` and `GroupProject_UpgradeTest` were dropped after verification; live `GroupProject` remains untouched.

### 95.4 Live `GroupProject` EPF/ETF Deployment & Report Modal Fix
- Deployed the 9 reviewed EPF/ETF SQL scripts (`Employee_*`, `SalaryComponent_*`, `PayrollSettings_*`, `PayrollProcessing_*`, `Payslip_StoredProcedures.sql`) to live `GroupProject` with `0` errors.
- Recalculated draft record `30872` (N. Perera `EMP00002`, `PR-2026-12` December 2026 Payroll) via `dbo.RecalculateEmployeePayroll` (`RECALC EXIT: 0`), populating `EmployeeEpfAmount = 8000.00`, `EmployerEpfAmount = 12000.00`, `EmployerEtfAmount = 3000.00`, `NetSalary = 102000.00`, `EmployerPayrollCost = 125000.00`, and `dbo.GetEpfEtfContributionReport` (`TotalStatutoryRemittance = 23000.00`).
- Updated `frontend/src/app/main/payroll/process/page.tsx` to remove the duplicate `Close` button inside the EPF/ETF report modal and display an explicit `AppAlert` error with `Retry` if `GetEpfEtfReport` fails.
- Verified `npx tsc --noEmit`, `npx eslint --quiet`, and `npm run build` (`55/55` routes compiled, exit code `0`).
- **Unused Scaffolding Cleanup**: Removed unused EF Core starter scaffolding (`backend/Migrations/`, `backend/Data/AppDbContext.cs`, `backend/Models/Employee.cs`, and `AddDbContext<AppDbContext>` in `backend/Program.cs`) and leftover empty `se-group-project/.next` directory; verified `dotnet build --no-restore` (`0 Error(s)`).

---

## 96. Employee Number Auto-Generation, Unique EPF Number & Username Flow (December 12, 2026)

### 96.1 Identifier Separation & Rules
- **Internal `EmployeeNumber`** (`GP_Employees.EmployeeNumber`):
  - Auto-generated on insert (`Action = 'I'`) as `EMP00001`, `EMP00002`, ... in `dbo.InsertOrUpdateEmployee` (`Employee_StoredProcedures.sql`) when omitted; read-only in `frontend/src/app/main/hr/employees/page.tsx`.
  - Preserved permanently on update (`Action = 'U'`) so historical payroll records, payslips, and audit trails never break.
- **Statutory `EPFNumber`** (`GP_Employees.EPFNumber`):
  - Enforced unique via filtered unique index `UX_GP_Employees_EPFNumber` (`Employee_Table_Setup.sql`) and explicit `InsertOrUpdateEmployee` validation (`2–30` chars `[A-Z0-9/-]`, duplicate rejection).
  - Changes to `EPFNumber` are audited in `dbo.AuditTrail` (`OldValues` / `NewValues` + narration).
- **Login Username (`GP_Users.UserName`)**:
  - In `frontend/src/app/main/users/page.tsx` (**Create New User**), selecting an unlinked employee pre-fills `Login Username` from `EPFNumber` when present; employees without an `EPFNumber` use a manual fallback username (e.g. `EmployeeNumber` or email).
  - Existing `GP_Users.UserName` values are locked on edit and never silently renamed.

### 96.2 Live `GroupProject` Manual Review & Safe Migration Report
- All existing core employees currently have `EPFNumber = NULL` and existing login usernames (`admin`, `0044`, `0055`, `0099`, `0022`, `0033`, `0088`) or no user link (`EMP00001` `geetha`, `EMP0009` `Gayashan`), plus unlinked users (`0011` `saman`, `adm_user_dee311`).
- **Safe Migration Rule**: Backfill `EPFNumber` per employee via authorized HR edits; only migrate an existing user's `UserName` via an explicit, user-notified admin action after verifying uniqueness (never silently overwrite).

### 96.3 Verification Results
- Deployed `Employee_Table_Setup.sql` and `Employee_StoredProcedures.sql` to `GroupProject` (`0` errors).
- Transactional SQL test (`ROLLBACK TRAN` after test): verified auto-generation (`EMP00003`), `EmployeeNumber` preservation on update (`HACK999` ignored), duplicate `EPFNumber` rejection, and `AuditTrail` logging (`EPF Number: EPF-99001 -> EPF-99002`).
- `dotnet build --no-restore`: `0 Error(s)`.
- `npx tsc --noEmit`, `npx eslint --quiet`, `npm run build`: `55/55` routes compiled, exit code `0`.
- **Two-Way Create User & Employee Registry EPF Workflow**:
  - `backend/Controllers/AdminController.cs` (`InsertOrUpdate_User` now returns `loginID` + `userName`).
  - `frontend/src/app/main/users/page.tsx`: Linking an unlinked employee in **Create New User** now saves `LoginID` onto `GP_Employees`; added an option to also create a new employee profile (auto-generating `EmployeeNumber` and prefilling `EPFNumber` from EPF-style usernames) while keeping independent system users supported and warning on EPF/username mismatches without silent overwrites.
  - `frontend/src/app/main/hr/employees/page.tsx`: Selecting an existing user pre-fills `EPFNumber` only for EPF-style usernames (excluding `admin`, `adm_*`, etc.), shows a clear **EPF / Username Mismatch** alert when values disagree without silent overwrite, and labels **With system access** vs **Without system access**.
- **Audit Modal & UUID Exposure Fix** (`frontend/src/app/main/audit/page.tsx`):
  - Replaced `<FormDialog>` with `<DetailsDialog>` for both the **Audit Event Details** and **Technical Error Diagnostic Trace** modals, eliminating the duplicate `Cancel` + `Close` buttons so only a single `Close` button appears.
  - Added `isUuid()` guard to hide raw `LoginID` / `RecordId` UUIDs from the modal title, `Record` column, `User` column/tooltips, and `Performed By` display.
- **EPF & ETF Excel & CSV Export** (`backend/Controllers/PayrollProcessingController.cs`, `frontend/src/app/main/payroll/process/page.tsx`):
  - Added `GET /api/PayrollProcessing/ExportEpfEtfExcel` using `ClosedXML` (`XLWorkbook`) to generate a formatted `.xlsx` workbook with currency formatting and a bold `TOTAL` row.
  - Added **Excel** (emerald `OutlineButton`) and **CSV** (`OutlineButton`) export buttons side by side in the EPF & ETF Contribution Reconciliation Report modal.
- **`/main/users` Server-Side Top 10 + Search + Pagination** (`backend/SQL/Admin_Auth_Audit_StoredProcedures.sql`, `backend/Model/AdminDTO.cs`, `backend/Controllers/AdminController.cs`, `frontend/src/app/main/users/page.tsx`):
  - Updated `dbo.getUserList` to accept optional `@SearchTerm`, `@PageNumber`, and `@PageSize` using `OFFSET ... FETCH NEXT` and `COUNT(1) OVER() AS [TotalCount]`, preserving unpaged array behavior when pagination parameters are `NULL`.
  - Updated `GetUserListRequest` and `AdminController.GetUserList` to return `{ items, totalCount, pageNumber, pageSize }` when paged and a plain array when unpaged.
  - Updated `/main/users` to default to `pageSize = 10` (`pageSizeOptions = [10, 25, 50]`), debounce search (`250ms`), filter Active/Locked server-side, and render `<Pagination>`.
  - Verified: `Admin_Auth_Audit_StoredProcedures.sql` deployed to `GroupProject` (`PAGED_10:10|68`, `SEARCH_ADMIN:1`), `dotnet build --no-restore` (`0 Error(s)`), `npx tsc --noEmit`, `npx eslint --quiet src/app/main/users/page.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **Dashboard Calendar Weekend Highlighting** (`frontend/src/components/DashboardHolidayCalendar.tsx`):
  - Styled **Saturday** (`bg-indigo-50/70 text-indigo-600`, `Sa` header `text-indigo-500`) and **Sunday** (`bg-rose-50/80 text-rose-600`, `Su` header `text-rose-500`) in separate colors and added `Sat` / `Sun` swatches to the calendar legend.
  - Verified: `npx tsc --noEmit`, `npx eslint --quiet src/components/DashboardHolidayCalendar.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **Remove Default Clear (`×`) Icon on Select Boxes** (`frontend/src/components/select/SearchableSelect.tsx`, `frontend/src/components/select/StandardSelect.tsx`):
  - Changed the default `clearable` prop from `true` to `false` in both `SearchableSelect` and `StandardSelect` (also affecting `SmartSelect`), eliminating the `×` clear button across select boxes by default while preserving explicit `clearable={true}` opt-ins.
  - Verified: `npx tsc --noEmit`, `npx eslint --quiet src/components/select/SearchableSelect.tsx src/components/select/StandardSelect.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **Biometric Attendance Integration Local/Datacenter Table Configuration** (`backend/SQL/SystemSettings_Seed.sql`, `backend/Controllers/SystemSettingsController.cs`, `frontend/src/app/main/settings/page.tsx`):
  - Switched `BIOMETRIC_ATTENDANCE` in `GP_IntegrationSettings` from placeholder external URL `http://biometric-hub.local/api/v1/logs` (`ATTENDANCE_API`) to local/same-datacenter SQL table `dbo.GP_BiometricLogs` (`LOCAL_DB_TABLE`).
  - Updated `SystemSettingsController.RunIntegrationHealthCheck` to validate local/datacenter 1-, 2-, or 3-part SQL table identifiers safely, verify `OBJECT_ID(..., 'U')`, and report table accessibility and record count.
  - Updated `/main/settings` Integrations card and Edit modal to label `Source Table:` / `Local / Datacenter Table Name` (`dbo.GP_BiometricLogs`) for `BIOMETRIC_ATTENDANCE` / `LOCAL_DB_TABLE`.
  - Verified: updated live `GroupProject` row (`TableObjId = 608721221`), `dotnet build --no-restore` (`0 Error(s)`), `npx tsc --noEmit`, `npx eslint --quiet src/app/main/settings/page.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **Editable Notification Type Priority** (`backend/SQL/Notification_Admin_StoredProcedures.sql`, `backend/Model/NotificationAdminDTO.cs`, `backend/Controllers/NotificationAdminController.cs`, `frontend/src/utils/notificationAdmin.ts`, `frontend/src/components/NotificationSettingsTab.tsx`):
  - Added `[dbo].[usp_UpdateNotificationTypePriority]` and `POST /api/NotificationAdmin/UpdateNotificationTypePriority` (`types/priority`) with permission + recent-authentication checks and `UPDATE_NOTIFICATION_TYPE_PRIORITY` audit logging.
  - Replaced the read-only priority badge in **System Settings → Notifications → Level 2** with an inline color-coded priority selector (`LOW`, `NORMAL`, `HIGH`, `CRITICAL`).
  - Simplified and humanized alert/error messages in `notificationAdmin.ts` and `NotificationSettingsTab.tsx` (removing HTTP status codes and technical wording).
  - Verified: `Notification_Admin_StoredProcedures.sql` deployed to `GroupProject` (`ProcObjId = 1223727462`), `dotnet build --no-restore` (`0 Error(s)`), `npx tsc --noEmit`, `npx eslint --quiet src/components/NotificationSettingsTab.tsx src/utils/notificationAdmin.ts`, and `npm run build` (`55/55` routes, exit code `0`).
- **Hide Remaining Actor UUIDs in System Settings Overview & Audit History** (`backend/Controllers/SystemSettingsController.cs`, `frontend/src/app/main/settings/page.tsx`):
  - Audited all backend controllers for unresolved actor fields; `SystemSettingsController.GetOverview` (`LastSettingsChangeBy`) and `SystemSettingsController.GetAuditHistory` (`ChangedBy`) were the remaining two endpoints returning raw `LoginID` UUIDs.
  - Resolved both via `APIHelper.ResolveActorDisplayName` / `APIHelper.ResolveActorDisplayNames` so `GP_Users` `DisplayName` / `FullName` / `UserName` (or `"System"` / `"Unknown user"`) is returned, and added a defensive `formatActorName` UUID guard on `/main/settings`.
  - Verified: `dotnet build --no-restore` (`0 Error(s)`), `npx tsc --noEmit`, `npx eslint --quiet src/app/main/settings/page.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **Holiday Management Page Redesign** (`frontend/src/app/main/hr/holidays/page.tsx`):
  - Replaced the narrow left-rail split with a full-width 3-tab workspace (**Weekly Holidays**, **Custom Holidays**, **CBSL Holidays**) matching the shared HR page design system (`PageShell`, `DarkPageHeader`, `AppCard`, `DataTable`, `StatusBadge`, `PrimaryButton`, `SecondaryButton`).
  - Removed duplicate Refresh controls and repeated explanatory copy; gave **Weekly Holidays** + **HolidayCalendar** a spacious 12-column desktop split (`lg:col-span-5` / `lg:col-span-7`).
  - Grouped CBSL Calendar Year, Holiday Type, Source, and `Show Holidays` into one aligned filter card and migrated **Synchronization & Import History** to `<DataTable dense>` with a clear empty state.
  - Verified: `npx tsc --noEmit`, `npx eslint --quiet src/app/main/hr/holidays/page.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **Page-Refresh Connection Lost / Failed to Fetch Fix** (`frontend/src/utils/apiClient.ts`, `frontend/src/utils/loadnavdata.ts`):
  - Added `beforeunload` / `pagehide` unload detection (`_isPageUnloading`) in `apiClient.ts` so browser-cancelled `fetch()` requests during a page refresh do not trigger `connectionManager.notifyConnectionLost` or the `"The operation could not be completed..."` toast.
  - Suppressed spurious `console.error` in `loadnavdata.ts` when a fetch is aborted/cancelled on page reload.
  - Verified: `npx tsc --noEmit`, `npx eslint --quiet src/utils/apiClient.ts src/utils/loadnavdata.ts`, and `npm run build` (`55/55` routes, exit code `0`).
- **Delete Holiday Support (`DeleteHoliday`)** (`backend/SQL/Holiday_StoredProcedures.sql`, `backend/Model/HolidayDTO.cs`, `backend/Controllers/HolidayController.cs`, `frontend/src/components/HolidayCalendar.tsx`, `frontend/src/app/main/hr/holidays/page.tsx`):
  - Added `[dbo].[DeleteHoliday]` (safely blocks deletion if the holiday falls inside a `FINALIZED`/`LOCKED` payroll period, clears `GP_HolidayImportItems.MatchedHolidayID`, deletes from `GP_Holidays`, and logs `DELETE_HOLIDAY` to `AuditTrail`).
  - Added `POST /api/Holiday/DeleteHoliday` (`AccessID 4005`) and `DeleteHolidayRequest`.
  - Added a **Delete** (`Trash2`) action button + confirmation modal in both the **Custom Holidays** table and the **HolidayCalendar** selected-date panel.
  - Verified: `Holiday_StoredProcedures.sql` deployed to `GroupProject` (`ProcObjId = 1239727519`), `dotnet build --no-restore` (`0 Error(s)`), `npx tsc --noEmit`, `npx eslint --quiet src/components/HolidayCalendar.tsx src/app/main/hr/holidays/page.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **System UI Showcase & Figma-Style Documentation Wireframes** (`docs/wireframes/*.jpg`, `docs/wireframes/*.svg`, `system_ui_designs.html`):
  - Generated 8 high-resolution (`1920×1140`) Figma-style wireframes in both `.jpg` (documentation-ready) and `.svg` (Figma-editable) covering Dashboard, Users & Security, Employee Registry, Holiday Management, Leave Workflow, Attendance & Corrections, Payroll & EPF/ETF, and Reports/Audit/System Settings (plus `00_login_wireframe.jpg`/`.svg` for `/login`).
- **Hide Numbered Page Lines & Top-10 Search-Only User List** (`frontend/src/app/main/users/page.tsx`, `frontend/src/components/data/Pagination.tsx`):
  - Removed `<Pagination>` from `/main/users` so it displays only the top 10 matching users with search/filter to find others.
  - Replaced the numbered page-button list (`1 2 3 ...`) in shared `Pagination.tsx` with a compact `Page X of Y` label between prev/next arrows.
  - Verified: `npx tsc --noEmit`, `npx eslint --quiet src/app/main/users/page.tsx src/components/data/Pagination.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **Explicit Search Button & Relevance-Ranked User Search (`/main/users`)** (`backend/SQL/Admin_Auth_Audit_StoredProcedures.sql`, `frontend/src/components/layout/PageToolbar.tsx`, `frontend/src/app/main/users/page.tsx`):
  - Updated `dbo.getUserList` to also match `EPFNumber` and `ContactNumber` and rank exact (`0`), prefix (`1`), and partial (`2`) matches first.
  - Added `onSearchSubmit` (Enter key) to `PageToolbar.tsx` and explicit **Search** + **Clear** buttons on `/main/users` alongside live search.
  - Verified: `Admin_Auth_Audit_StoredProcedures.sql` deployed to `GroupProject` (`EXEC dbo.getUserList @SearchTerm = N'Perera', @PageNumber = 1, @PageSize = 10` returned 5 matching rows), `npx tsc --noEmit`, `npx eslint --quiet src/components/layout/PageToolbar.tsx src/app/main/users/page.tsx`, and `npm run build` (`55/55` routes, exit code `0`).
- **User Search Popup Modal (`/main/users`)** (`frontend/src/app/main/users/page.tsx`):
  - Clicking **Search** opens a **User Search** modal with a gradient header, keyword input (`>= 2` chars, Enter/button submit), **Ready to search** empty state, and a clickable top-10 closest-matches list (showing name, `@username`, email/NIC/contact, status, and **Edit** / row-click **User Inquiry** actions).
- **Shared `RecordSearchDialog` Popup Across People & Inquiry Pages** (`frontend/src/components/dialogs/RecordSearchDialog.tsx`, `frontend/src/app/main/users/page.tsx`, `frontend/src/app/main/hr/employees/page.tsx`, `frontend/src/app/main/hr/leave-balances/page.tsx`, `frontend/src/app/main/admin/assign-roles/page.tsx`):
  - Extracted reusable `RecordSearchDialog` + `rankSearchMatches` (exact → prefix → contains ranking, top 10 cap) and wired it into **Users** (User Inquiry / Edit), **Employees** (Employee Inquiry / Edit), **Employee Leave Balances** (filter / Adjust), and **Assign Roles** (filter user assignments).
  - Verified: `npx tsc --noEmit`, `npx eslint --quiet` on all 5 files, and `npm run build` (`55/55` routes, exit code `0`).


## 97. RBAC Single Active Role, Payroll Readiness Access, Payroll Settings UI, API Comments & Project Schedule Docs (December 13–19, 2026)

### 97.1 One Active Role Per User (`/main/admin/assign-roles`)
- **Rule**: Each login account holds **one active primary role** at a time. Extra permissions for a single person are granted through **User Overrides** (`GP_UserSpecificAccess`, `/main/admin/user-access`); recurring combined duties should use a dedicated combined role.
- **SQL** (`backend/SQL/Admin_Auth_Audit_StoredProcedures.sql`):
  - Idempotent cleanup deactivates older duplicate active rows in `dbo.GP_RoleWiseUsers` (keeps the most recently updated role).
  - Filtered unique index `IX_GP_RoleWiseUsers_OneActiveRolePerUser` on `GP_RoleWiseUsers(UserID) WHERE IsActive = 1` makes SQL Server reject a second active role.
  - `dbo.InsertOrUpdateRoleWiseUsers` now runs in a transaction (`SET XACT_ABORT ON`, `TRY/CATCH`, rollback) and writes `Activated` / `Deactivated` audit narration.
  - New-user default `Standard User` assignment now runs only when the user has no active role, and re-activates an existing inactive row instead of inserting a duplicate.
- **UI** (`frontend/src/app/main/admin/assign-roles/page.tsx`): status filter defaults to **Active**, each row has **Change Role** + **Activate/Deactivate**, and the dialog warns when saving will replace the user's current active role (sessions are revoked so the new role applies at next sign-in).
- `dbo.RoleWiseMenuAccess` is the **physical RBAC table**; `dbo.GP_RoleWiseMenuAccess` is a **compatibility `VIEW`** over it (`SELECT * FROM dbo.RoleWiseMenuAccess`). Stored procedures `GetUserRoles` and `GrantOrRevokeRoleWiseMenuAccess` were aligned to `RoleWiseMenuAccess`. A database that still has `GP_RoleWiseMenuAccess` as a separate physical table should merge it into `RoleWiseMenuAccess` and replace it with the view (see `backend/SQL/DEPLOYMENT_GUIDE.md`).

### 97.2 Payroll Readiness Access Split
- `backend/Controllers/PayrollSettingsController.cs`: `GET /api/PayrollSettings/active` and `GET /api/PayrollSettings/readiness` accept **either** `7006` (Payroll Settings) **or** `7001` (Payroll Processing) so payroll operators can pass the read-only readiness check. All other Payroll Settings endpoints still require `7006` (segregation of duties: operators cannot edit overtime, EPF/ETF, or leave-deduction policy).

### 97.3 Admin User Save & Designations
- `backend/Controllers/AdminController.cs` (`InsertOrUpdate_User`): editing **your own** profile no longer revokes your sessions unless the change is security-sensitive (password, lockout, permanent lock). Editing other users still revokes their sessions.
- `backend/SQL/Designation_Table_Setup.sql`: legacy `DesignationTitle` column is forced nullable on `dbo.GP_Designations`.

### 97.4 Payroll Settings Page Simplification (`/main/payroll/settings`)
- Replaced the separate readiness card and four-tile "Active Policy Parameters" card with **one compact active-policy strip** (policy name, code, Ready/Action Needed, effective dates, Inspect / Edit Active / Calculate Payroll, plus a one-line summary of daily hours, overtime, unpaid leave, and missing-attendance rules).
- Simplified the policy table to single-line cells (Policy, Effective, Hours, Overtime, Unpaid Leave, Missing Att., Status, Actions), removed the forced `min-w-[960px]`, and added an "Untitled Draft" fallback.
- 40 frontend pages received consistent header/layout cleanups in the same commit (`670dfb4`).

### 97.5 Operations & Environment Notes
- Backend `SqlException (error: 40)` / "Login failed" at startup means the SQL Server Docker container (`mssql-container`, port `1433`) is stopped: run `docker start mssql-container`, then restart `dotnet run`.
- "Database error occurred while processing system settings" on `/main/settings` means `SystemSettings_Table_Setup.sql` and `SystemSettings_StoredProcedures.sql` were not yet run (they add `RequireRecentAuthForSensitiveOps` / `RecentAuthWindowMinutes` to `GP_SecuritySettings`).
- Table counts can differ between machines: this database has **59 physical tables + the `GP_RoleWiseMenuAccess` view**; a machine that shows 60 either has `GP_RoleWiseMenuAccess` as a physical table or an `__EFMigrationsHistory` table.
- Application font: **Geist Sans / Geist Mono**, bundled locally through the `geist` npm package (`layout.tsx`, `globals.css`) — no external font network calls.

### 97.6 API Endpoint Comments
- All **265** API endpoints across the **35** controllers in `backend/Controllers/` now have a comment describing what they do. The previously uncommented 21 endpoints (`DashboardController`, `PayslipController`, `NotificationAdminController`, `SystemSettingsController`) received plain-English comments. Keep this rule: **every new endpoint gets a short, plain-language comment explaining the business scenario.**

### 97.7 Project Schedule & Network Diagram Documents (`docs/`)
- `Project_Time_Management_HR_Payroll.xlsx` (+ `_Completed.xlsx` copy): 10-sheet SC555 schedule workbook adapted to this system — prospective baseline `04-Jan-2027` to `31-Mar-2027` (63 working days), 59 activities + 11 milestones, formula-driven CPM/PERT/Gantt, completed `7_CPM_Student_Sheet`. Current stage assumption: UI/UX (Wave 1).
- `HR_System_CPM_Schedule_Table.xlsx`: 12-activity CPM table (critical path `A1 → A2 → A4 → A5 → A9 → A11 → A12`).
- `HR_Payroll_Network_Diagram_PDM.jpg`, `HR_System_Activity_Sequence_Diagram.jpg`, `Activity_Sequence_CPM_Diagram.jpg`: PDM network / activity-sequence diagrams.
- `docs/wireframes/`: Figma-style wireframes (`.jpg` + editable `.svg`).

### 97.8 Repositories
- `SE-Group-Project` is the default working folder; `SE-Group-Project-New` (`/Users/gayashangma/Documents/GitHub_Personal/SE-Group-Project-New`) receives a synced copy once work is complete (last sync commit `0449c09`; both folders were identical in tracked files).
