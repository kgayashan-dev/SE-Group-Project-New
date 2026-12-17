# Session Handoff — `SE-Group-Project`

> Last updated: December 17, 2026 (`main` at `fced998`)

## 1. Local Environment & Setup Gotchas

- **Docker DB:** `mcr.microsoft.com/mssql/server:2022-latest` (`--platform linux/amd64` with Rosetta enabled on Apple Silicon), port `1433:1433`, volume `gp_mssql2022_data`, database `GroupProject` (`60` tables, `266` stored procedures, `22` views).
- **`sqlcmd` TLS Fix:** Export `GODEBUG=x509negativeserial=1` before running `sqlcmd` (and wrap passwords in single quotes `'...'` in `zsh`).
- **Backend (`.NET 8`, `:5038`):** Store `ConnectionStrings:DefaultConnection` in `dotnet user-secrets` (note: in `Development`, `dotnet user-secrets` overrides `appsettings.json`).
  - If VS Code C# Dev Kit throws `MSB4062` (`System.Runtime, Version=10.0.0.0`), run:
    ```bash
    dotnet build -p:CustomAfterMicrosoftCommonTargets= -p:EnableProjectDataOnBuild=false && dotnet run --no-build
    ```
    or run `dotnet run` in the regular macOS Terminal app.
- **Frontend (`Next.js 16`, `:3000`):** Set `NEXT_PUBLIC_API_URL=http://localhost:5038` in `frontend/.env.local`. Open `http://localhost:3000` (using a LAN IP like `192.168.x.x:3000` requires adding it to `Cors:AllowedOrigins` in `backend/appsettings.json`).
- **DataGrip:** Driver `Microsoft SQL Server`, `trustServerCertificate=true` in **Advanced**, then select `GroupProject` → `dbo`.

---

## 2. Changes Completed & Pushed (`d8212fd`, `fced998`)

- **Configurable Step-Up Re-authentication:**
  - Added `RequireRecentAuthForSensitiveOps` and `RecentAuthWindowMinutes` to `GP_SecuritySettings` (`backend/SQL/SystemSettings_Table_Setup.sql`, `backend/SQL/SystemSettings_StoredProcedures.sql`).
  - Wired `APIHelper.ValidateRecentAuthentication` with a 30s policy cache + `InvalidateSecurityPolicyCache()`, DTOs, and `SystemSettingsController` (`allowPolicyBypass: false` when updating Security Policies).
  - Added the **Step-Up Re-authentication** toggle and window input in `frontend/src/app/main/settings/page.tsx` (**Settings → Security Policies**).
- **User Overrides UI (`frontend/src/app/main/admin/user-access/page.tsx`):**
  - Redesigned to match `admin/role-access/page.tsx` (4-card KPI bar, unified filter toolbar, dual-pane Available/Denied vs Active/Assigned tables with bulk Grant/Revoke).
- **User-Override Revoke Fix (`backend/SQL/Admin_Auth_Audit_StoredProcedures.sql`):**
  - Updated `dbo.InsertOrDelete_UserSpecificAccess` (`@Action = 'D'`) to `INSERT` an explicit `IsActive = 0` denial override when no row exists yet.
- **Single Active Role Enforcement (`backend/SQL/Admin_Auth_Audit_StoredProcedures.sql`, `frontend/src/app/main/admin/assign-roles/page.tsx`):**
  - Updated `dbo.InsertOrUpdateRoleWiseUsers` to deactivate previous active roles for `@UserID` when `@IsActive = 1`.
  - Fixed `isActive` boolean normalization in `assign-roles/page.tsx` so active assignments display properly instead of showing `Inactive`.
- **User/Employee Registration & NIC Autofill (`frontend/src/app/main/users/page.tsx`, `frontend/src/app/main/hr/employees/page.tsx`):**
  - Defaulted `createEmployeeProfile` to `true`, added `employmentType: "Full-Time"`, and parsed NIC DOB/Gender on **Add User**.
  - Fixed `handleUserSelect` in `hr/employees/page.tsx` to auto-fill `dateOfBirth` and `gender` from `matched.NIC`.

---

## 3. Schema & Database Notes

- `GP_Employees.LoginID` links to `GP_Users.LoginID` (`GP_Employees.UserID` and `GP_Employees.FullName` are unused legacy columns).
- Active RBAC stored procedures (`GetRoleWiseMenuAccess`, `InsertOrUpdateRoleWiseMenuAccess`, `AccessValidate`) read/write `dbo.RoleWiseMenuAccess` (not `dbo.GP_RoleWiseMenuAccess`).
- Employee documents (`POST /api/Employee/{employeeId}/documents`) require an existing `EmployeeID` and are attached after saving the employee profile (stored under `backend/App_Data/EmployeeDocuments/`).
