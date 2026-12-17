CREATE   VIEW [dbo].[AttendanceCorrections] AS SELECT * FROM [dbo].[GP_AttendanceCorrections]
go

CREATE   VIEW [dbo].[AttendanceRecords] AS SELECT * FROM [dbo].[GP_AttendanceRecords]
go

CREATE   VIEW [dbo].[AuditLogs] AS SELECT * FROM [dbo].[AuditTrail]
go

CREATE   VIEW [dbo].[BiometricLogs] AS SELECT * FROM [dbo].[GP_BiometricLogs]
go

CREATE   VIEW [dbo].[Departments] AS SELECT * FROM [dbo].[GP_Departments]
go

CREATE   VIEW [dbo].[EmployeeLeaveBalances] AS SELECT * FROM [dbo].[GP_EmployeeLeaveBalances]
go

CREATE   VIEW [dbo].[EmployeeSalary] AS SELECT * FROM [dbo].[GP_EmployeeSalaryHistory]
go

CREATE   VIEW [dbo].[EmployeeShiftAssignments] AS SELECT * FROM [dbo].[GP_EmployeeShiftAssignments]
go

CREATE   VIEW [dbo].[Employees] AS SELECT * FROM [dbo].[GP_Employees]
go

CREATE VIEW [dbo].[GP_RoleWiseMenuAccess] AS SELECT * FROM [dbo].[RoleWiseMenuAccess];
go

CREATE   VIEW [dbo].[Holidays] AS SELECT * FROM [dbo].[GP_Holidays]
go

CREATE   VIEW [dbo].[LeaveRequestApprovals] AS SELECT * FROM [dbo].[GP_LeaveRequestApprovals]
go

CREATE   VIEW [dbo].[LeaveRequests] AS SELECT * FROM [dbo].[GP_LeaveRequests]
go

CREATE   VIEW [dbo].[LeaveTypes] AS SELECT * FROM [dbo].[GP_LeaveTypes]
go

CREATE   VIEW [dbo].[Notifications] AS SELECT * FROM [dbo].[GP_Notifications]
go

CREATE   VIEW [dbo].[PayrollItems] AS SELECT * FROM [dbo].[GP_PayrollItems]
go

CREATE   VIEW [dbo].[PayrollPeriods] AS SELECT * FROM [dbo].[GP_PayrollPeriods]
go

CREATE   VIEW [dbo].[PayrollRecords] AS SELECT * FROM [dbo].[GP_PayrollRecords]
go

CREATE   VIEW [dbo].[Positions] AS SELECT * FROM [dbo].[GP_Designations]
go

CREATE   VIEW [dbo].[Roles] AS SELECT * FROM [dbo].[GP_UserRoles]
go

CREATE   VIEW [dbo].[UserRoles] AS SELECT * FROM [dbo].[GP_RoleWiseUsers]
go

-- ============================================================================
-- SECTION 23: COMPATIBILITY VIEWS (Exposes unprefixed table names)
-- ============================================================================
CREATE   VIEW [dbo].[Users] AS SELECT * FROM [dbo].[GP_Users]
go

CREATE   VIEW [dbo].[WorkShifts] AS SELECT * FROM [dbo].[GP_WorkShifts]
go

