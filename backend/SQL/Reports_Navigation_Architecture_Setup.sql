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

-- ============================================================================
-- 3. PROCEDURE: dbo.ResolveReportDataScope
-- Updates:
-- - Allows 3101 (My Reports) without requiring 3002.
-- - Requires 3002 AND RequiredAccessID for enterprise categories 3102-3109.
-- - Clamps MY_REPORTS strictly to SELF scope.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ResolveReportDataScope]
    @LoginID                NVARCHAR(100),
    @ReportCode             NVARCHAR(50),
    @RequestedScope         NVARCHAR(50) = NULL,
    @RequestedEmployeeID    INT          = NULL,
    @RequestedDepartmentID  INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));
    SET @ReportCode = LTRIM(RTRIM(@ReportCode));
    SET @RequestedScope = NULLIF(LTRIM(RTRIM(@RequestedScope)), '');

    -- Initial default return state
    DECLARE @IsAuthorized BIT = 0;
    DECLARE @ResolvedEmployeeID INT = NULL;
    DECLARE @UserDepartmentID INT = NULL;
    DECLARE @ResolvedScope NVARCHAR(50) = 'NONE';
    DECLARE @CanViewPersonalData BIT = 0;
    DECLARE @CanViewSalaryData BIT = 0;
    DECLARE @CanViewBankData BIT = 0;
    DECLARE @CanViewAuditData BIT = 0;
    DECLARE @ScopeReason NVARCHAR(500) = '';

    -- 1. Identify User in dbo.GP_Users
    DECLARE @ActualLoginID NVARCHAR(50) = NULL;
    DECLARE @ActualUserName NVARCHAR(100) = NULL;
    DECLARE @UserEmail NVARCHAR(256) = NULL;

    SELECT TOP 1
        @ActualLoginID = [LoginID],
        @ActualUserName = [UserName],
        @UserEmail = [Email]
    FROM [dbo].[GP_Users]
    WHERE LOWER(LTRIM(RTRIM([UserName]))) = LOWER(@LoginID)
       OR LOWER(LTRIM(RTRIM([LoginID])))  = LOWER(@LoginID)
       OR LOWER(LTRIM(RTRIM([Email])))    = LOWER(@LoginID);

    IF @ActualLoginID IS NULL
    BEGIN
        SELECT
            CAST(0 AS BIT) AS [IsAuthorized],
            NULL AS [ResolvedEmployeeID],
            'NONE' AS [ResolvedScope],
            CAST(0 AS BIT) AS [CanViewPersonalData],
            CAST(0 AS BIT) AS [CanViewSalaryData],
            CAST(0 AS BIT) AS [CanViewBankData],
            CAST(0 AS BIT) AS [CanViewAuditData],
            N'Access Denied: Unrecognized user identity.' AS [ScopeReason];
        RETURN;
    END

    -- 2. Identify linked Employee
    SELECT TOP 1
        @ResolvedEmployeeID = [EmployeeID],
        @UserDepartmentID   = [DepartmentID]
    FROM [dbo].[GP_Employees]
    WHERE [IsActive] = 1 AND (
          ([LoginID] = @ActualLoginID OR [LoginID] = @LoginID)
       OR ([Email] IS NOT NULL AND LOWER([Email]) = LOWER(@UserEmail))
       OR (LOWER([EmployeeNumber]) = LOWER(@ActualLoginID) OR LOWER([EmployeeNumber]) = LOWER(@ActualUserName))
    )
    ORDER BY [EmployeeID] DESC;

    -- 3. Verify Report in dbo.GP_ReportDefinitions
    DECLARE @ReportID INT;
    DECLARE @ReportName NVARCHAR(150);
    DECLARE @ReportCategory NVARCHAR(50);
    DECLARE @RequiredAccessID INT;
    DECLARE @DefaultScope NVARCHAR(50);
    DECLARE @AllowedScopes NVARCHAR(250);
    DECLARE @ContainsPersonalData BIT;
    DECLARE @ContainsSalaryData BIT;
    DECLARE @ContainsBankData BIT;
    DECLARE @ContainsAuditData BIT;
    DECLARE @IsActive BIT;

    SELECT TOP 1
        @ReportID             = [ReportID],
        @ReportName           = [ReportName],
        @ReportCategory       = [ReportCategory],
        @RequiredAccessID     = [RequiredAccessID],
        @DefaultScope         = [DefaultScope],
        @AllowedScopes        = [AllowedScopes],
        @ContainsPersonalData = [ContainsPersonalData],
        @ContainsSalaryData   = [ContainsSalaryData],
        @ContainsBankData     = [ContainsBankData],
        @ContainsAuditData    = [ContainsAuditData],
        @IsActive             = [IsActive]
    FROM [dbo].[GP_ReportDefinitions]
    WHERE [ReportCode] = @ReportCode;

    IF @ReportID IS NULL OR @IsActive = 0
    BEGIN
        SELECT
            CAST(0 AS BIT) AS [IsAuthorized],
            @ResolvedEmployeeID AS [ResolvedEmployeeID],
            'NONE' AS [ResolvedScope],
            CAST(0 AS BIT) AS [CanViewPersonalData],
            CAST(0 AS BIT) AS [CanViewSalaryData],
            CAST(0 AS BIT) AS [CanViewBankData],
            CAST(0 AS BIT) AS [CanViewAuditData],
            N'Report definition does not exist or is inactive.' AS [ScopeReason];
        RETURN;
    END

    -- 4. Check Base Report Permission & Portal Access
    -- Granular Permission Evaluation:
    -- 1. Active User-Specific override (GP_UserSpecificAccess.IsActive=1) grants access.
    -- 2. Role-based grant applies ONLY if role is active, assignment is active, menu access is active,
    --    AND NO explicit user revocation exists (GP_UserSpecificAccess.IsActive=0).
    DECLARE @HasBasePermission BIT = 0;
    DECLARE @HasPortalAccess BIT = 0;

    -- Base report permission check (e.g. 3101 for My Reports, 3102 for Team, etc.)
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[AccessID] = @RequiredAccessID
          AND usa.[IsActive] = 1
    )
    OR (
        EXISTS (
            SELECT 1
            FROM [dbo].[GP_RoleWiseUsers] ru
            JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
            LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON ru.[RoleID] = rma1.[RoleID] AND rma1.[AccessID] = @RequiredAccessID AND rma1.[IsActive] = 1
            LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON ru.[RoleID] = rma2.[RoleID] AND rma2.[AccessID] = @RequiredAccessID AND rma2.[IsActive] = 1
            WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
              AND ru.[IsActive] = 1
              AND ur.[IsActive] = 1
              AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
        )
        AND NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] = @RequiredAccessID
              AND usa.[IsActive] = 0
        )
    )
        SET @HasBasePermission = 1;

    -- Base portal access check (AccessID 3002 or 3000)
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[AccessID] IN (3002, 3000)
          AND usa.[IsActive] = 1
    )
    OR (
        EXISTS (
            SELECT 1
            FROM [dbo].[GP_RoleWiseUsers] ru
            JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
            LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON ru.[RoleID] = rma1.[RoleID] AND rma1.[AccessID] IN (3002, 3000) AND rma1.[IsActive] = 1
            LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON ru.[RoleID] = rma2.[RoleID] AND rma2.[AccessID] IN (3002, 3000) AND rma2.[IsActive] = 1
            WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
              AND ru.[IsActive] = 1
              AND ur.[IsActive] = 1
              AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
        )
        AND NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] IN (3002, 3000)
              AND usa.[IsActive] = 0
        )
    )
        SET @HasPortalAccess = 1;

    -- ========================================================================
    -- TWO-LEVEL AUTHORIZATION ENFORCEMENT:
    -- A. Self-Service (3101): Requires ONLY 3101; does NOT require 3002.
    -- B. Enterprise Categories (3102-3109): Requires BOTH 3002 AND Category AccessID.
    -- ========================================================================
    IF @HasBasePermission = 0 OR (@RequiredAccessID <> 3101 AND @HasPortalAccess = 0)
    BEGIN
        SELECT
            CAST(0 AS BIT) AS [IsAuthorized],
            @ResolvedEmployeeID AS [ResolvedEmployeeID],
            'NONE' AS [ResolvedScope],
            CAST(0 AS BIT) AS [CanViewPersonalData],
            CAST(0 AS BIT) AS [CanViewSalaryData],
            CAST(0 AS BIT) AS [CanViewBankData],
            CAST(0 AS BIT) AS [CanViewAuditData],
            N'Access Denied: Missing required report permission.' AS [ScopeReason];
        RETURN;
    END

    -- 5. Determine User Organizational Roles & Permitted Scopes
    DECLARE @IsManager BIT = 0;
    DECLARE @IsDeptHead BIT = 0;
    DECLARE @HasAssignedScope BIT = 0;
    DECLARE @AssignedScopeType NVARCHAR(50) = NULL;
    DECLARE @HasOrgScope BIT = 0;

    IF @ResolvedEmployeeID IS NOT NULL
    BEGIN
        -- Check if manager
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [ManagerEmployeeID] = @ResolvedEmployeeID AND [IsActive] = 1)
            SET @IsManager = 1;

        -- Check if department head
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentHeadID] = @ResolvedEmployeeID AND [IsActive] = 1)
            SET @IsDeptHead = 1;
    END

    -- Check explicit scope assignments in dbo.GP_ReportScopeAssignments
    SELECT TOP 1
        @HasAssignedScope = 1,
        @AssignedScopeType = [ScopeType]
    FROM [dbo].[GP_ReportScopeAssignments]
    WHERE ([LoginID] = @ActualLoginID OR [LoginID] = @LoginID)
      AND [IsActive] = 1
      AND [EffectiveFrom] <= CAST(GETDATE() AS DATE)
      AND ([EffectiveTo] IS NULL OR [EffectiveTo] >= CAST(GETDATE() AS DATE));

    -- Check if user has broad Organization scope for this category
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[AccessID] IN (3103, 3104, 3105, 3106, 3107, 3108, 3109, 4001, 4002)
          AND usa.[IsActive] = 1
    )
    OR (
        EXISTS (
            SELECT 1
            FROM [dbo].[GP_RoleWiseUsers] ru
            JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
            LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON ru.[RoleID] = rma1.[RoleID] AND rma1.[AccessID] IN (3103, 3104, 3105, 3106, 3107, 3108, 3109, 4001, 4002) AND rma1.[IsActive] = 1
            LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON ru.[RoleID] = rma2.[RoleID] AND rma2.[AccessID] IN (3103, 3104, 3105, 3106, 3107, 3108, 3109, 4001, 4002) AND rma2.[IsActive] = 1
            WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
              AND ru.[IsActive] = 1
              AND ur.[IsActive] = 1
              AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
        )
        AND NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] = @RequiredAccessID
              AND usa.[IsActive] = 0
        )
    )
        SET @HasOrgScope = 1;

    -- Build Permitted Scopes for this User on this Report
    DECLARE @PermittedScopes TABLE ([ScopeName] NVARCHAR(50));

    -- Rule: MY_REPORTS can ONLY be SELF
    IF @ReportCategory = 'MY_REPORTS'
    BEGIN
        IF @ResolvedEmployeeID IS NOT NULL
            INSERT INTO @PermittedScopes VALUES ('SELF');
        ELSE
        BEGIN
            -- User has no linked employee profile
            SELECT
                CAST(0 AS BIT) AS [IsAuthorized],
                NULL AS [ResolvedEmployeeID],
                'NONE' AS [ResolvedScope],
                CAST(0 AS BIT) AS [CanViewPersonalData],
                CAST(0 AS BIT) AS [CanViewSalaryData],
                CAST(0 AS BIT) AS [CanViewBankData],
                CAST(0 AS BIT) AS [CanViewAuditData],
                N'Cannot access employee self-service reports: No linked active employee profile.' AS [ScopeReason];
            RETURN;
        END
    END
    ELSE
    BEGIN
        -- Check AllowedScopes of the report
        IF CHARINDEX('SELF', @AllowedScopes) > 0 AND @ResolvedEmployeeID IS NOT NULL
            INSERT INTO @PermittedScopes VALUES ('SELF');

        IF CHARINDEX('DIRECT_REPORTS', @AllowedScopes) > 0 AND (@IsManager = 1 OR @HasOrgScope = 1)
            INSERT INTO @PermittedScopes VALUES ('DIRECT_REPORTS');

        IF CHARINDEX('REPORTING_TREE', @AllowedScopes) > 0 AND (@IsManager = 1 OR @HasOrgScope = 1)
            INSERT INTO @PermittedScopes VALUES ('REPORTING_TREE');

        IF CHARINDEX('DEPARTMENT', @AllowedScopes) > 0 AND (@IsDeptHead = 1 OR @HasOrgScope = 1 OR @HasAssignedScope = 1)
            INSERT INTO @PermittedScopes VALUES ('DEPARTMENT');

        IF CHARINDEX('DEPARTMENT_TREE', @AllowedScopes) > 0 AND (@IsDeptHead = 1 OR @HasOrgScope = 1 OR @HasAssignedScope = 1)
            INSERT INTO @PermittedScopes VALUES ('DEPARTMENT_TREE');

        IF CHARINDEX('HR_ASSIGNED_SCOPE', @AllowedScopes) > 0 AND @HasAssignedScope = 1
            INSERT INTO @PermittedScopes VALUES ('HR_ASSIGNED_SCOPE');

        IF CHARINDEX('ORGANIZATION', @AllowedScopes) > 0 AND @HasOrgScope = 1
            INSERT INTO @PermittedScopes VALUES ('ORGANIZATION');
    END

    -- 6. Resolve Final Effective Scope
    IF @RequestedScope IS NOT NULL AND EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = @RequestedScope)
    BEGIN
        SET @ResolvedScope = @RequestedScope;
    END
    ELSE
    BEGIN
        -- Scope Clamping: If requested scope is null or exceeds permitted scopes, clamp to DefaultScope if permitted, else strongest permitted scope
        IF @RequestedScope IS NULL AND EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = @DefaultScope)
            SET @ResolvedScope = @DefaultScope;
        ELSE IF EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = 'ORGANIZATION')
            SET @ResolvedScope = 'ORGANIZATION';
        ELSE IF EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = 'DEPARTMENT_TREE')
            SET @ResolvedScope = 'DEPARTMENT_TREE';
        ELSE IF EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = 'DEPARTMENT')
            SET @ResolvedScope = 'DEPARTMENT';
        ELSE IF EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = 'REPORTING_TREE')
            SET @ResolvedScope = 'REPORTING_TREE';
        ELSE IF EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = 'DIRECT_REPORTS')
            SET @ResolvedScope = 'DIRECT_REPORTS';
        ELSE IF EXISTS (SELECT 1 FROM @PermittedScopes WHERE [ScopeName] = 'SELF')
            SET @ResolvedScope = 'SELF';
        ELSE
        BEGIN
            SELECT
                CAST(0 AS BIT) AS [IsAuthorized],
                @ResolvedEmployeeID AS [ResolvedEmployeeID],
                'NONE' AS [ResolvedScope],
                CAST(0 AS BIT) AS [CanViewPersonalData],
                CAST(0 AS BIT) AS [CanViewSalaryData],
                CAST(0 AS BIT) AS [CanViewBankData],
                CAST(0 AS BIT) AS [CanViewAuditData],
                N'Access Denied: User role/hierarchy does not meet required scope for this report.' AS [ScopeReason];
            RETURN;
        END
    END

    -- 7. Hierarchy / Security Boundary Validations
    IF @ResolvedScope = 'SELF'
    BEGIN
        IF @RequestedEmployeeID IS NOT NULL AND @RequestedEmployeeID <> @ResolvedEmployeeID
        BEGIN
            SELECT
                CAST(0 AS BIT) AS [IsAuthorized],
                @ResolvedEmployeeID AS [ResolvedEmployeeID],
                'NONE' AS [ResolvedScope],
                CAST(0 AS BIT) AS [CanViewPersonalData],
                CAST(0 AS BIT) AS [CanViewSalaryData],
                CAST(0 AS BIT) AS [CanViewBankData],
                CAST(0 AS BIT) AS [CanViewAuditData],
                N'Unauthorized: Self reports are strictly restricted to personal employee records.' AS [ScopeReason];
            RETURN;
        END
    END
    ELSE IF @ResolvedScope = 'DIRECT_REPORTS'
    BEGIN
        IF @RequestedEmployeeID IS NOT NULL AND @HasOrgScope = 0
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @RequestedEmployeeID AND [ManagerEmployeeID] = @ResolvedEmployeeID)
            BEGIN
                SELECT
                    CAST(0 AS BIT) AS [IsAuthorized],
                    @ResolvedEmployeeID AS [ResolvedEmployeeID],
                    'NONE' AS [ResolvedScope],
                    CAST(0 AS BIT) AS [CanViewPersonalData],
                    CAST(0 AS BIT) AS [CanViewSalaryData],
                    CAST(0 AS BIT) AS [CanViewBankData],
                    CAST(0 AS BIT) AS [CanViewAuditData],
                    N'Unauthorized: Requested employee is not a direct report.' AS [ScopeReason];
                RETURN;
            END
        END
    END
    ELSE IF @ResolvedScope = 'DEPARTMENT'
    BEGIN
        IF @RequestedDepartmentID IS NOT NULL AND @HasOrgScope = 0
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @RequestedDepartmentID AND [DepartmentHeadID] = @ResolvedEmployeeID)
            BEGIN
                SELECT
                    CAST(0 AS BIT) AS [IsAuthorized],
                    @ResolvedEmployeeID AS [ResolvedEmployeeID],
                    'NONE' AS [ResolvedScope],
                    CAST(0 AS BIT) AS [CanViewPersonalData],
                    CAST(0 AS BIT) AS [CanViewSalaryData],
                    CAST(0 AS BIT) AS [CanViewBankData],
                    CAST(0 AS BIT) AS [CanViewAuditData],
                    N'Unauthorized: User is not the appointed head of the requested department.' AS [ScopeReason];
                RETURN;
            END
        END
    END

    -- 8. Sensitive Data Permissions Evaluation
    SET @CanViewPersonalData = 1; -- Permitted in their scope

    -- Salary / Payroll Sensitive Check: AccessID 3113 or self-payslip
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[AccessID] = 3113
          AND usa.[IsActive] = 1
    )
    OR (
        EXISTS (
            SELECT 1
            FROM [dbo].[GP_RoleWiseUsers] ru
            JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
            LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON ru.[RoleID] = rma1.[RoleID] AND rma1.[AccessID] = 3113 AND rma1.[IsActive] = 1
            LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON ru.[RoleID] = rma2.[RoleID] AND rma2.[AccessID] = 3113 AND rma2.[IsActive] = 1
            WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
              AND ru.[IsActive] = 1
              AND ur.[IsActive] = 1
              AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
        )
        AND NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] = 3113
              AND usa.[IsActive] = 0
        )
    )
        SET @CanViewSalaryData = 1;
    ELSE IF @ResolvedScope = 'SELF' AND @ReportCode IN ('MY_PAYSLIPS')
        SET @CanViewSalaryData = 1;
    ELSE
        SET @CanViewSalaryData = 0;

    -- Bank Information Check: AccessID 3114
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[AccessID] = 3114
          AND usa.[IsActive] = 1
    )
    OR (
        EXISTS (
            SELECT 1
            FROM [dbo].[GP_RoleWiseUsers] ru
            JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
            LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON ru.[RoleID] = rma1.[RoleID] AND rma1.[AccessID] = 3114 AND rma1.[IsActive] = 1
            LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON ru.[RoleID] = rma2.[RoleID] AND rma2.[AccessID] = 3114 AND rma2.[IsActive] = 1
            WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
              AND ru.[IsActive] = 1
              AND ur.[IsActive] = 1
              AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
        )
        AND NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] = 3114
              AND usa.[IsActive] = 0
        )
    )
        SET @CanViewBankData = 1;
    ELSE
        SET @CanViewBankData = 0;

    -- Audit Data Check: AccessID 3109 or 2001
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[AccessID] IN (3109, 2001)
          AND usa.[IsActive] = 1
    )
    OR (
        EXISTS (
            SELECT 1
            FROM [dbo].[GP_RoleWiseUsers] ru
            JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
            LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON ru.[RoleID] = rma1.[RoleID] AND rma1.[AccessID] IN (3109, 2001) AND rma1.[IsActive] = 1
            LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON ru.[RoleID] = rma2.[RoleID] AND rma2.[AccessID] IN (3109, 2001) AND rma2.[IsActive] = 1
            WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
              AND ru.[IsActive] = 1
              AND ur.[IsActive] = 1
              AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
        )
        AND NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] IN (3109, 2001)
              AND usa.[IsActive] = 0
        )
    )
        SET @CanViewAuditData = 1;
    ELSE
        SET @CanViewAuditData = 0;

    -- Return Final Authorized Context
    SELECT
        CAST(1 AS BIT) AS [IsAuthorized],
        @ResolvedEmployeeID AS [ResolvedEmployeeID],
        @ResolvedScope AS [ResolvedScope],
        @CanViewPersonalData AS [CanViewPersonalData],
        @CanViewSalaryData AS [CanViewSalaryData],
        @CanViewBankData AS [CanViewBankData],
        @CanViewAuditData AS [CanViewAuditData],
        N'Authorized' AS [ScopeReason];
END;
GO

PRINT '  + Created updated stored procedure: [dbo].[ResolveReportDataScope] with 3101 self-service independence.';
GO

PRINT '==================================================================';
PRINT 'Reports Navigation Architecture Setup Complete';
PRINT '==================================================================';
GO
