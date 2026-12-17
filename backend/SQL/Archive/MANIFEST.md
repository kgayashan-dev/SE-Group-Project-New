# Archived / Superseded SQL Scripts Manifest

The files in this directory are **historical or superseded** and are **not** part of the supported fresh-install or upgrade deployment path. They are retained only for audit traceability.

| Archived File | Reason / Defect | Replaced By (Authoritative Script) |
|---|---|---|
| `Tables.sql` | SSMS point-in-time table export (non-idempotent `CREATE TABLE` without `IF OBJECT_ID`). | Per-module `*_Table_Setup.sql` scripts |
| `Views.sql` | SSMS point-in-time view export duplicating compatibility views. | `Enterprise_22_Tables_Setup.sql`, `Master_RoleWise_Menu_Access_Setup.sql` |
| `LastEditedRouties.sql` | SSMS point-in-time dump of 76 stored procedures (prone to stale overwrites). | Per-module `*_StoredProcedures.sql` scripts |
| `Table.sql` | Legacy monolithic 25-table setup script superseded by idempotent per-module setups. | `Master_Tables_Setup.sql` + per-module `*_Table_Setup.sql` scripts |
| `RoleWiseMenuAccess_Table.sql` | Early RBAC table/view script superseded by master RBAC setup. | `Master_RoleWise_Menu_Access_Setup.sql` |
| `AdminController_StoredProcedures.sql` | Early Admin SP bundle (16 SPs) superseded by unified Admin/Auth/Audit bundle. | `Admin_Auth_Audit_StoredProcedures.sql` |
| `Auth_StoredProcedures.sql` | Early Auth login/lockout SPs (3 SPs) superseded by unified bundle. | `Admin_Auth_Audit_StoredProcedures.sql` |
| `RoleWise_StoredProcedures.sql` | Early RBAC SPs (contained duplicate `getRoleWiseMenuAccess` definition). | `Admin_Auth_Audit_StoredProcedures.sql`, `Master_RoleWise_Menu_Access_Setup.sql` |
| `Add_Reporting_Manager_Support.sql` | Point patch for `InsertOrUpdateEmployee`, `GetEmployeeList`, `GetEmployeeById`. | `Employee_StoredProcedures.sql` |
| `Fix_Leave_Approval_Routing_Manager_Queue.sql` | Point patch for `InsertOrUpdateLeaveRequest`. | `LeaveRequest_StoredProcedures.sql` |
| `Fix_Menu_Access_Authorization_Bypass.sql` | Point patch for `GetMenuID` and `AccessValidate`. | `Admin_Auth_Audit_StoredProcedures.sql` |
| `Update_Dashboard_Navigation_URL.sql` | One-off navigation URL update already applied to live DB. | `GP_AccessList_Setup.sql` / `Master_RoleWise_Menu_Access_Setup.sql` |
