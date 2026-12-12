-- ============================================================================
-- GroupProject Database - Enterprise Leave Reports Module
-- Script: backend/SQL/Leave_Reporting_Definition_Seed.sql
-- Description: Canonical Leave Report Catalogue Definitions Seeding (Idempotent MERGE)
--              Category: LEAVE
--              RequiredAccessID: 3104 (Enterprise Leave Reports)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Enterprise Leave Reporting Catalogue Definitions Seeding';
PRINT '==================================================================';
GO

-- 1. Ensure AccessID 3104 and export permissions exist in GP_AccessList
IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 3104)
BEGIN
    INSERT INTO [dbo].[GP_AccessList] ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (3104, 3, 'Reports', 'Leave Reports', '/main/reports/leave', 3, 5, 1);
    PRINT '  + Registered AccessID 3104 (Enterprise Leave Reports).';
END
ELSE
BEGIN
    UPDATE [dbo].[GP_AccessList]
    SET [ModuleID] = 3,
        [ModuleName] = 'Reports',
        [FunctionName] = 'Leave Reports',
        [NavigationURL] = '/main/reports/leave',
        [MenuID] = 3,
        [DisplayOrder] = 5,
        [IsActive] = 1
    WHERE [AccessID] = 3104;
    PRINT '  * Verified AccessID 3104.';
END
GO

-- 2. Seed all 13 canonical Enterprise Leave Report Definitions
MERGE [dbo].[GP_ReportDefinitions] AS target
USING (VALUES
    -- 1. EMPLOYEE_LEAVE_HISTORY
    (
        'EMPLOYEE_LEAVE_HISTORY',
        'Employee Leave History',
        'Detailed chronological history of leave applications, durations, dates, status, approvals, and cancellation details for employees within authorized scope.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'SELF,DIRECT_REPORTS,DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0, -- Personal, Salary, Bank, Audit
        1, 1, 1, 1, -- Screen, PDF, Excel, CSV
        500, 25000,
        1,
        1
    ),
    -- 2. EMPLOYEE_LEAVE_BALANCE
    (
        'EMPLOYEE_LEAVE_BALANCE',
        'Employee Leave Balance',
        'Annual leave entitlements, carried-forward days, policy adjustments, used days, pending reservations, and current available balances by leave type.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'SELF,DIRECT_REPORTS,DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 50000,
        2,
        1
    ),
    -- 3. EMPLOYEE_LEAVE_UTILIZATION
    (
        'EMPLOYEE_LEAVE_UTILIZATION',
        'Employee Leave Utilization',
        'Quota utilization rate and percentage analysis across entitled versus utilized and pending days for individual employees or departments.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'SELF,DIRECT_REPORTS,DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 25000,
        3,
        1
    ),
    -- 4. LEAVE_REQUEST_REGISTER
    (
        'LEAVE_REQUEST_REGISTER',
        'Leave Request Register',
        'Comprehensive log of all submitted leave requests within authorized scope, filterable by date range, department, employee, leave type, and status.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 50000,
        4,
        1
    ),
    -- 5. LEAVE_STATUS_SUMMARY
    (
        'LEAVE_STATUS_SUMMARY',
        'Leave Status Summary',
        'Department-level breakdown of request statuses: Draft, Pending Manager, Pending HR, Approved, Rejected, Cancelled, and Returned with total approved days.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        0, 0, 0, 0,
        1, 1, 1, 1,
        500, 10000,
        5,
        1
    ),
    -- 6. LEAVE_BY_TYPE
    (
        'LEAVE_BY_TYPE',
        'Leave by Type Analysis',
        'Volume, requested days, approved days, employee count, and department spread categorized across all organization leave types.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        0, 0, 0, 0,
        1, 1, 1, 1,
        500, 10000,
        6,
        1
    ),
    -- 7. EMPLOYEES_ON_LEAVE
    (
        'EMPLOYEES_ON_LEAVE',
        'Employees Currently on Leave',
        'Active and scheduled employee absences, leave categories, start and end dates, expected return dates, and current approval statuses.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 25000,
        7,
        1
    ),
    -- 8. DEPARTMENT_LEAVE_SUMMARY
    (
        'DEPARTMENT_LEAVE_SUMMARY',
        'Department Leave Summary',
        'Organizational department overview detailing workforce headcounts, total leave applications, approved leave days, average days per employee, and utilization rates.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        0, 0, 0, 0,
        1, 1, 1, 1,
        500, 10000,
        8,
        1
    ),
    -- 9. LEAVE_CANCELLATION_REPORT
    (
        'LEAVE_CANCELLATION_REPORT',
        'Leave Cancellation Report',
        'Audit record of all leave cancellation submissions, original leave requests, justifications, review decisions, reviewing authorities, and restored leave quotas.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 25000,
        9,
        1
    ),
    -- 10. LEAVE_BALANCE_ADJUSTMENT_HISTORY
    (
        'LEAVE_BALANCE_ADJUSTMENT_HISTORY',
        'Leave Balance Adjustment History',
        'Complete administrative audit log of manual leave balance adjustments, previous quotas, adjustment delta, new totals, business justifications, and performing administrators.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 25000,
        10,
        1
    ),
    -- 11. LEAVE_APPROVAL_HISTORY
    (
        'LEAVE_APPROVAL_HISTORY',
        'Leave Approval History',
        'Multi-tier approval audit trail tracking manager and HR decisions, approver display names, decision timestamps, approval cycles, and business comments.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'SELF,DIRECT_REPORTS,DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 50000,
        11,
        1
    ),
    -- 12. LEAVE_APPROVAL_TURNAROUND
    (
        'LEAVE_APPROVAL_TURNAROUND',
        'Leave Approval Turnaround Metrics',
        'Turnaround time analytics measuring submission-to-manager duration, manager-to-HR review duration, total processing hours, and active bottleneck identification.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 25000,
        12,
        1
    ),
    -- 13. LEAVE_TREND_SUMMARY
    (
        'LEAVE_TREND_SUMMARY',
        'Leave Trend Summary',
        'Monthly macro analytics illustrating request volume, approval versus rejection rates, cancellation trends, total days, and unique workforce absences over time.',
        'LEAVE',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        0, 0, 0, 0,
        1, 1, 1, 1,
        500, 10000,
        13,
        1
    ),
    -- Preserved for backward compatibility: HR_LEAVE_BALANCES
    (
        'HR_LEAVE_BALANCES',
        'Employee Leave Balance Report',
        'Current entitled, carried forward, utilized, pending, and net available balances by leave type.',
        'LEAVE_REPORTS',
        3104,
        'ORGANIZATION',
        'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 50000,
        14,
        1
    )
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
        target.[UpdatedBy]            = 'LeaveReportsSeed'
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
        source.[SortOrder], source.[IsActive], SYSUTCDATETIME(), 'LeaveReportsSeed', SYSUTCDATETIME(), 'LeaveReportsSeed'
    );

PRINT '  + Seeded and synchronized Enterprise Leave Report definitions in dbo.GP_ReportDefinitions.';
GO

-- 3. Reconcile RoleWiseMenuAccess for Administrator and HR Manager roles
-- Ensures privileged administrator dynamically receives 3002, 3104, 3110, 3111, 3112
DECLARE @AdminRoleID INT = NULL;
SELECT TOP 1 @AdminRoleID = [RoleID] FROM [dbo].[GP_UserRoles] WHERE LOWER([RoleName]) IN ('system administrator', 'administrator', 'admin') AND [IsActive] = 1;

DECLARE @HRManagerRoleID INT = NULL;
SELECT TOP 1 @HRManagerRoleID = [RoleID] FROM [dbo].[GP_UserRoles] WHERE LOWER([RoleName]) IN ('hr administrator', 'hr manager', 'human resources') AND [IsActive] = 1;

DECLARE @RequiredAccessIDs TABLE ([AccessID] INT);
INSERT INTO @RequiredAccessIDs VALUES (3002), (3104), (3110), (3111), (3112);

IF @AdminRoleID IS NOT NULL
BEGIN
    MERGE [dbo].[RoleWiseMenuAccess] AS target
    USING (SELECT @AdminRoleID AS [RoleID], [AccessID] FROM @RequiredAccessIDs) AS source
    ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
    WHEN MATCHED THEN
        UPDATE SET target.[IsActive] = 1, target.[UpdatedDate] = GETDATE()
    WHEN NOT MATCHED THEN
        INSERT ([RoleID], [AccessID], [IsActive])
        VALUES (source.[RoleID], source.[AccessID], 1);

    -- Also synchronize GP_RoleWiseMenuAccess if table exists
    IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        MERGE [dbo].[GP_RoleWiseMenuAccess] AS target
        USING (SELECT @AdminRoleID AS [RoleID], [AccessID] FROM @RequiredAccessIDs) AS source
        ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
        WHEN MATCHED THEN
            UPDATE SET target.[IsActive] = 1, target.[UpdatedDate] = GETDATE()
        WHEN NOT MATCHED THEN
            INSERT ([RoleID], [AccessID], [IsActive])
            VALUES (source.[RoleID], source.[AccessID], 1);
    END

    PRINT '  + Reconciled menu access (3002, 3104, 3110, 3111, 3112) for Administrator Role.';
END

IF @HRManagerRoleID IS NOT NULL
BEGIN
    MERGE [dbo].[RoleWiseMenuAccess] AS target
    USING (SELECT @HRManagerRoleID AS [RoleID], [AccessID] FROM @RequiredAccessIDs) AS source
    ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
    WHEN MATCHED THEN
        UPDATE SET target.[IsActive] = 1, target.[UpdatedDate] = GETDATE()
    WHEN NOT MATCHED THEN
        INSERT ([RoleID], [AccessID], [IsActive])
        VALUES (source.[RoleID], source.[AccessID], 1);

    IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
    BEGIN
        MERGE [dbo].[GP_RoleWiseMenuAccess] AS target
        USING (SELECT @HRManagerRoleID AS [RoleID], [AccessID] FROM @RequiredAccessIDs) AS source
        ON target.[RoleID] = source.[RoleID] AND target.[AccessID] = source.[AccessID]
        WHEN MATCHED THEN
            UPDATE SET target.[IsActive] = 1, target.[UpdatedDate] = GETDATE()
        WHEN NOT MATCHED THEN
            INSERT ([RoleID], [AccessID], [IsActive])
            VALUES (source.[RoleID], source.[AccessID], 1);
    END

    PRINT '  + Reconciled menu access (3002, 3104, 3110, 3111, 3112) for HR Manager Role.';
END
GO

PRINT '==================================================================';
PRINT 'Enterprise Leave Reporting Catalogue Seeding Complete';
PRINT '==================================================================';
GO
