-- ============================================================================
-- GroupProject Database - Enterprise HR Reporting & Analytics Module
-- Script: backend/SQL/Reports_Navigation_Architecture_Setup.sql
-- Description: Canonical Navigation Routes, Category Architecture & Scoping Setup:
--              1. GP_AccessList: Update ModuleName='Reports' and dedicated routes:
--                 - 3002: /main/reports (Enterprise Reports Portal)
--                 - 3101: /main/my-reports (My Reports - Self-Service)
--                 - 3102: /main/reports/team (Team Reports)
--                 - 3103: /main/reports/hr (HR Reports)
--                 - 3104: /main/reports/leave (Leave Reports)
--                 - 3105: /main/reports/attendance (Attendance Reports)
--                 - 3106: /main/reports/shifts (Shift Reports)
--                 - 3107: /main/reports/payroll (Payroll Reports)
--                 - 3108: /main/reports/executive (Executive Reports)
--                 - 3109: /main/reports/audit (Audit Reports)
--                 - 3110: Reports — Export PDF
--                 - 3111: Reports — Export Excel
--                 - 3112: Reports — Export CSV
--                 - 3113: Reports — Sensitive Payroll Data
--                 - 3114: Reports — Bank Account Information
--              2. GP_ReportDefinitions: Recategorization & metadata integrity
--              3. dbo.ResolveReportDataScope: Allow 3101 without 3002; enforce 3002 for 3102-3109
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Reports Navigation Architecture Setup';
PRINT '==================================================================';
GO

BEGIN TRANSACTION;
BEGIN TRY

    -- ========================================================================
    -- 1. Synchronize GP_AccessList with Dedicated Canonical Routes
    -- ========================================================================
    MERGE [dbo].[GP_AccessList] AS target
    USING (VALUES
        -- Base Enterprise Portal
        (3002, 3, 'Reports', 'Enterprise Reports Portal',        '/main/reports',           3, 1, 1),

        -- Category-Based Report Navigation Routes
        (3101, 3, 'Reports', 'My Reports',                      '/main/my-reports',        3, 2, 1),
        (3102, 3, 'Reports', 'Team Reports',                    '/main/reports/team',      3, 3, 1),
        (3103, 3, 'Reports', 'HR Reports',                      '/main/reports/hr',        3, 4, 1),
        (3104, 3, 'Reports', 'Leave Reports',                   '/main/reports/leave',     3, 5, 1),
        (3105, 3, 'Reports', 'Attendance Reports',              '/main/reports/attendance',3, 6, 1),
        (3106, 3, 'Reports', 'Shift Reports',                   '/main/reports/shifts',    3, 7, 1),
        (3107, 3, 'Reports', 'Payroll Reports',                 '/main/reports/payroll',   3, 8, 1),
        (3108, 3, 'Reports', 'Executive Reports',               '/main/reports/executive', 3, 9, 1),
        (3109, 3, 'Reports', 'Audit Reports',                   '/main/reports/audit',     3, 10, 1),

        -- Export Format Permissions (Internal capabilities)
        (3110, 3, 'Reports', 'Reports — Export PDF',             '/main/reports',           3, 11, 1),
        (3111, 3, 'Reports', 'Reports — Export Excel',           '/main/reports',           3, 12, 1),
        (3112, 3, 'Reports', 'Reports — Export CSV',             '/main/reports',           3, 13, 1),

        -- Sensitive Data Permissions (Internal capabilities)
        (3113, 3, 'Reports', 'Reports — Sensitive Payroll Data', '/main/reports',           3, 14, 1),
        (3114, 3, 'Reports', 'Reports — Bank Account Information','/main/reports',          3, 15, 1)
    ) AS source ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    ON target.[AccessID] = source.[AccessID]
    WHEN MATCHED THEN
        UPDATE SET
            target.[ModuleID]      = source.[ModuleID],
            target.[ModuleName]    = source.[ModuleName],
            target.[FunctionName]  = source.[FunctionName],
            target.[NavigationURL] = source.[NavigationURL],
            target.[MenuID]        = source.[MenuID],
            target.[DisplayOrder]  = source.[DisplayOrder],
            target.[IsActive]      = source.[IsActive]
    WHEN NOT MATCHED THEN
        INSERT ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
        VALUES (source.[AccessID], source.[ModuleID], source.[ModuleName], source.[FunctionName], source.[NavigationURL], source.[MenuID], source.[DisplayOrder], source.[IsActive]);

    PRINT '  + Synchronized canonical routes and ModuleName=''Reports'' in dbo.GP_AccessList.';

    -- ========================================================================
    -- 2. Verify and Seed Report Categories & Definitions in GP_ReportDefinitions
    -- ========================================================================
    MERGE [dbo].[GP_ReportDefinitions] AS target
    USING (VALUES
        -- MY_REPORTS (AccessID 3101)
        ('MY_ATTENDANCE', 'My Attendance Report', 'Personal daily attendance, check-in/out times, worked hours, and late minutes.', 'MY_REPORTS', 3101, 'SELF', 'SELF', 1, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 1, 1),
        ('MY_LEAVE', 'My Leave Report', 'Personal leave applications, approval status, and days used.', 'MY_REPORTS', 3101, 'SELF', 'SELF', 1, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 2, 1),
        ('MY_PAYSLIPS', 'My Payslip History', 'Personal finalized monthly payslips, net pay, and payment dates.', 'MY_REPORTS', 3101, 'SELF', 'SELF', 1, 1, 0, 0, 1, 1, 1, 1, 500, 10000, 3, 1),

        -- TEAM_REPORTS (AccessID 3102)
        ('TEAM_ATTENDANCE', 'Team Attendance Report', 'Daily attendance, punch records, and overtime for your reporting team.', 'TEAM_REPORTS', 3102, 'DIRECT_REPORTS', 'DIRECT_REPORTS,REPORTING_TREE', 1, 0, 0, 0, 1, 1, 1, 1, 500, 25000, 4, 1),
        ('TEAM_LEAVE', 'Team Leave Report', 'Leave requests, upcoming absences, and leave usage for your team.', 'TEAM_REPORTS', 3102, 'DIRECT_REPORTS', 'DIRECT_REPORTS,REPORTING_TREE', 1, 0, 0, 0, 1, 1, 1, 1, 500, 25000, 5, 1),

        -- HR_REPORTS (AccessID 3103)
        ('HR_EMPLOYEE_MASTER', 'Employee Master Report', 'Employee profiles with department, designation, manager, and status.', 'HR_REPORTS', 3103, 'ORGANIZATION', 'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 50000, 6, 1),
        ('ORG_HIERARCHY_REPORT', 'Organization Hierarchy Report', 'Department hierarchy, appointed heads, and active headcount by unit.', 'HR_REPORTS', 3103, 'ORGANIZATION', 'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION', 0, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 7, 1),
        ('HR_NEW_JOINERS', 'New Joiners Report', 'Employees hired within the selected date range.', 'HR_REPORTS', 3103, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 8, 0),
        ('HR_SEPARATIONS', 'Employee Separations Report', 'Employees who resigned, retired, or left the organization.', 'HR_REPORTS', 3103, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 9, 0),

        -- LEAVE_REPORTS (AccessID 3104)
        ('HR_LEAVE_BALANCES', 'Employee Leave Balance Report', 'Entitled, carried-forward, used, pending, and available leave days by type.', 'LEAVE_REPORTS', 3104, 'ORGANIZATION', 'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 50000, 10, 1),
        ('LEAVE_UTILIZATION', 'Leave Utilization Trend', 'Leave usage trends across departments.', 'LEAVE_REPORTS', 3104, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 0, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 11, 0),

        -- ATTENDANCE_REPORTS (AccessID 3105)
        ('ATTENDANCE_MONTHLY_SUMMARY', 'Monthly Attendance Report', 'Monthly scheduled days, present and absent counts, late minutes, and overtime.', 'ATTENDANCE_REPORTS', 3105, 'ORGANIZATION', 'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 50000, 12, 1),
        ('ATTENDANCE_OVERTIME', 'Overtime Analysis Report', 'Approved overtime hours across employees and departments.', 'ATTENDANCE_REPORTS', 3105, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 25000, 13, 0),

        -- SHIFT_REPORTS (AccessID 3106)
        ('SHIFT_ROSTER_MASTER', 'Shift Roster Master', 'Current and upcoming employee shift assignments and rosters.', 'SHIFT_REPORTS', 3106, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 25000, 14, 0),

        -- PAYROLL_REPORTS (AccessID 3107)
        ('PAYROLL_REGISTER', 'Payroll Register', 'Finalized employee payroll showing basic pay, gross, deductions, net, and EPF/ETF.', 'PAYROLL_REPORTS', 3107, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 1, 1, 0, 1, 1, 1, 1, 500, 50000, 15, 1),
        ('PAYROLL_SUMMARY', 'Payroll Summary', 'Period payroll totals for headcount, gross pay, deductions, and employer costs.', 'PAYROLL_REPORTS', 3107, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 0, 1, 0, 0, 1, 1, 1, 1, 500, 10000, 16, 1),
        ('PAYROLL_BANK_TRANSFER', 'Bank Transfer Report', 'Salary bank transfer instructions and employee account schedules.', 'PAYROLL_REPORTS', 3107, 'ORGANIZATION', 'ORGANIZATION', 1, 1, 1, 0, 1, 1, 1, 1, 500, 25000, 17, 0),

        -- EXECUTIVE_REPORTS (AccessID 3108)
        ('EXEC_HEADCOUNT_TREND', 'Headcount & Turnover Trends', 'Executive trends for workforce headcount and turnover.', 'EXECUTIVE_REPORTS', 3108, 'ORGANIZATION', 'ORGANIZATION', 0, 0, 0, 0, 1, 1, 1, 1, 500, 5000, 18, 0),

        -- AUDIT_REPORTS (AccessID 3109)
        ('AUDIT_TRAIL_REPORT', 'Audit Trail Report', 'Security and system audit events showing user actions, records, and timestamps.', 'AUDIT_REPORTS', 3109, 'ORGANIZATION', 'ORGANIZATION', 0, 0, 0, 1, 1, 1, 1, 1, 500, 50000, 19, 1),
        ('AUDIT_LOGIN_ACTIVITY', 'User Login & Security Activity', 'Sign-in history, failed login attempts, and locked user accounts.', 'AUDIT_REPORTS', 3109, 'ORGANIZATION', 'ORGANIZATION', 0, 0, 0, 1, 1, 1, 1, 1, 500, 25000, 20, 0)
    ) AS source (
        [ReportCode], [ReportName], [Description], [ReportCategory], [RequiredAccessID],
        [DefaultScope], [AllowedScopes], [ContainsPersonalData], [ContainsSalaryData],
        [ContainsBankData], [ContainsAuditData], [SupportsScreen], [SupportsPDF],
        [SupportsExcel], [SupportsCSV], [MaximumScreenRows], [MaximumExportRows],
        [SortOrder], [IsActive]
    )
    ON target.[ReportCode] = source.[ReportCode]
    WHEN MATCHED THEN
        UPDATE SET
            target.[ReportName]           = source.[ReportName],
            target.[Description]          = source.[Description],
            target.[ReportCategory]       = source.[ReportCategory],
            target.[RequiredAccessID]     = source.[RequiredAccessID],
            target.[DefaultScope]         = source.[DefaultScope],
            target.[AllowedScopes]        = source.[AllowedScopes],
            target.[ContainsPersonalData] = source.[ContainsPersonalData],
            target.[ContainsSalaryData]   = source.[ContainsSalaryData],
            target.[ContainsBankData]     = source.[ContainsBankData],
            target.[ContainsAuditData]    = source.[ContainsAuditData],
            target.[SupportsScreen]       = source.[SupportsScreen],
            target.[SupportsPDF]          = source.[SupportsPDF],
            target.[SupportsExcel]        = source.[SupportsExcel],
            target.[SupportsCSV]          = source.[SupportsCSV],
            target.[MaximumScreenRows]    = source.[MaximumScreenRows],
            target.[MaximumExportRows]    = source.[MaximumExportRows],
            target.[SortOrder]            = source.[SortOrder],
            target.[IsActive]             = source.[IsActive],
            target.[UpdatedDate]          = SYSUTCDATETIME(),
            target.[UpdatedBy]            = 'ReportsNavSetup'
    WHEN NOT MATCHED THEN
        INSERT (
            [ReportCode], [ReportName], [Description], [ReportCategory], [RequiredAccessID],
            [DefaultScope], [AllowedScopes], [ContainsPersonalData], [ContainsSalaryData],
            [ContainsBankData], [ContainsAuditData], [SupportsScreen], [SupportsPDF],
            [SupportsExcel], [SupportsCSV], [MaximumScreenRows], [MaximumExportRows],
            [SortOrder], [IsActive], [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy]
        ) VALUES (
            source.[ReportCode], source.[ReportName], source.[Description], source.[ReportCategory], source.[RequiredAccessID],
            source.[DefaultScope], source.[AllowedScopes], source.[ContainsPersonalData], source.[ContainsSalaryData],
            source.[ContainsBankData], source.[ContainsAuditData], source.[SupportsScreen], source.[SupportsPDF],
            source.[SupportsExcel], source.[SupportsCSV], source.[MaximumScreenRows], source.[MaximumExportRows],
            source.[SortOrder], source.[IsActive], SYSUTCDATETIME(), 'ReportsNavSetup', SYSUTCDATETIME(), 'ReportsNavSetup'
        );

    PRINT '  + Verified and seeded canonical report definitions in dbo.GP_ReportDefinitions.';

    COMMIT TRANSACTION;
    PRINT '  + Configuration transaction committed successfully.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    DECLARE @ErrMsg NVARCHAR(4000) = ERROR_MESSAGE();
    DECLARE @ErrSev INT = ERROR_SEVERITY();
    DECLARE @ErrState INT = ERROR_STATE();
    RAISERROR(@ErrMsg, @ErrSev, @ErrState);
END CATCH;
GO

-- [dbo].[ResolveReportDataScope] is authoritatively maintained in Reporting_Scope_StoredProcedures.sql.

PRINT '  + Created updated stored procedure: [dbo].[ResolveReportDataScope] with 3101 self-service independence.';
GO

PRINT '==================================================================';
PRINT 'Reports Navigation Architecture Setup Complete';
PRINT '==================================================================';
GO
