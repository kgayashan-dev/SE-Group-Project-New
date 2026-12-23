# Session Handoff — `SE-Group-Project`

> Last updated: December 23, 2026 (`main` at `f4cd3f7`; `SE-Group-Project-New` synced)

## 1. Local Environment & Setup Gotchas

- **Docker DB:** container `mssql-container` (`mcr.microsoft.com/mssql/server`), port `1433:1433`, database `GroupProject` (**59 tables + the `GP_RoleWiseMenuAccess` view**, 266 stored procedures). If the backend logs `Could not open a connection to SQL Server` or `Login failed`, run `docker start mssql-container` and wait a few seconds before restarting `dotnet run`.
- **`sqlcmd` inside Docker:** `docker exec mssql-container /opt/mssql-tools*/bin/sqlcmd -S localhost -U sa -P '<password>' -C -d GroupProject ...` (take the password from your local secrets; do not commit it).
- **Backend (`.NET 8`, `:5038`):** keep `ConnectionStrings:DefaultConnection` in `dotnet user-secrets` (in `Development` it overrides `appsettings.json`).
  - If VS Code C# Dev Kit throws `MSB4062`, run `dotnet build -p:CustomAfterMicrosoftCommonTargets= -p:EnableProjectDataOnBuild=false && dotnet run --no-build`, or run `dotnet run` in the macOS Terminal app.
- **Frontend (`Next.js 16`, `:3000`):** `NEXT_PUBLIC_API_URL=http://localhost:5038` in `frontend/.env.local`. A LAN address such as `192.168.x.x:3000` must be listed in `Cors:AllowedOrigins` in `backend/appsettings.json`.
- **DataGrip:** driver `Microsoft SQL Server`, enable `trustServerCertificate=true`, then open `GroupProject` → `dbo`.
- **Font:** Geist Sans / Geist Mono from the local `geist` npm package (works offline).

## 2. Two Project Folders

- `/Users/gayashangma/Documents/GitHub/SE-Group-Project` — **default working folder**.
- `/Users/gayashangma/Documents/GitHub_Personal/SE-Group-Project-New` — synced copy, updated when a piece of work is finished. Last check: identical tracked files (only the untracked `docs/HR_System_CPM_Schedule_Table.pdf` exists in the default folder).

## 3. Changes Completed & Pushed

- **Step-up re-authentication, User Overrides UI, NIC autofill, single active role** (`d8212fd`, `fced998`) — see `GEMINI.md` sections 96–97.
- **One active role per user** (`5df3f30`): cleanup + filtered unique index `IX_GP_RoleWiseUsers_OneActiveRolePerUser`, transactional `InsertOrUpdateRoleWiseUsers`, **Change Role** button and replacement notice on `/main/admin/assign-roles` (defaults to Active).
- **Payroll readiness access** (`5df3f30`): `Calculate Payroll` (`7001`) can read `PayrollSettings/active` and `/readiness`; editing settings still needs `7006`.
- **RBAC table alignment** (`510b2ef`): `GetUserRoles` and `GrantOrRevokeRoleWiseMenuAccess` use `dbo.RoleWiseMenuAccess`.
- **Self-session fix + nullable `DesignationTitle`** (`04ca1bd`).
- **Payroll Settings page simplification + 40 frontend layout updates** (`670dfb4`).
- **API comments** (`f307a19`): all 265 endpoints in 35 controllers now have a plain-English comment. Keep adding one for every new endpoint.
- **Schedule & diagrams** (`7f42c96`): `docs/Project_Time_Management_HR_Payroll*.xlsx`, `HR_System_CPM_Schedule_Table.xlsx`, PDM / activity-sequence diagrams.
- **SQL SP deduplication & shift-assignments fix** (`bffa0dd`, `3ad56dc`, `f4cd3f7`): removed stale duplicate SP definitions across 8 SQL files (`0` conflicts across `266` SPs) and fixed `shift-assignments/page.tsx` to call `/api/PayrollProcessing/GetProcessingPeriods`.

## 4. Schema & Database Notes

- `GP_Employees.LoginID` links to `GP_Users.LoginID` (`GP_Employees.UserID` and `GP_Employees.FullName` are unused legacy columns).
- `dbo.RoleWiseMenuAccess` is the physical RBAC table; `dbo.GP_RoleWiseMenuAccess` is a compatibility view. A machine that shows one extra table likely has it as a physical table or has `__EFMigrationsHistory` — see `backend/SQL/DEPLOYMENT_GUIDE.md` section 5.
- Employee documents (`POST /api/Employee/{employeeId}/documents`) need an existing `EmployeeID` and are stored under `backend/App_Data/EmployeeDocuments/`.

## 5. Open Items / Next Candidates

- Run `Admin_Auth_Audit_StoredProcedures.sql` on the other Mac so its duplicate active roles are cleaned up and the unique index is created.
- Optional cleanups: move the repeated `HandleSqlException` / `ValidateAccess` helpers into a shared base controller; remove 3 local `formatDate` wrappers in the frontend.
- Next feature candidates: Leave Balance Accrual & Rollover Engine, Payroll Tax & Statutory Submission Reports.
