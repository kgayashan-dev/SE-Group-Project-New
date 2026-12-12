-- ============================================================================
-- GroupProject Database - Enterprise HR Reporting & Analytics Module
-- Script: backend/SQL/Reporting_Definition_Seed.sql
-- Description: Canonical Report Catalogue Definitions Seeding (Idempotent MERGE)
--              Phase 1 Reports: IsActive = 1
--              Phase 2 Catalogue Definitions: IsActive = 0
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Enterprise Reporting Catalogue Definitions Seeding';
PRINT '==================================================================';
GO

MERGE [dbo].[GP_ReportDefinitions] AS target
USING (VALUES
    -- ========================================================================
    -- PHASE 1: MANDATORY IMPLEMENTATION REPORTS (IsActive = 1)
    -- ========================================================================
    (
        'MY_ATTENDANCE',
        'My Attendance Report',
        'Detailed personal attendance history, punches, working hours, and late/early departure metrics.',
        'MY_REPORTS',
        3101, -- Reports — My Reports
        'SELF',
        'SELF',
        1, 0, 0, 0, -- Personal, Salary, Bank, Audit
        1, 1, 1, 1, -- Screen, PDF, Excel, CSV
        500, 10000,
        1,
        1 -- IsActive
    ),
    (
        'MY_LEAVE',
        'My Leave Report',
        'Personal leave request history, approval workflows, reasons, and utilized days.',
        'MY_REPORTS',
        3101,
        'SELF',
        'SELF',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 10000,
        2,
        1
    ),
    (
        'MY_PAYSLIPS',
        'My Payslip History',
        'Summary of personal finalized monthly salary slips, net pay, and payment dates.',
        'MY_REPORTS',
        3101,
        'SELF',
        'SELF',
        1, 1, 0, 0, -- ContainsSalaryData
        1, 1, 1, 1,
        500, 10000,
        3,
        1
    ),
    (
        'TEAM_ATTENDANCE',
        'Team Attendance Report',
        'Attendance tracking, in/out punch analysis, and overtime for direct subordinates and reporting tree.',
        'TEAM_REPORTS',
        3102, -- Reports — Team Reports
        'DIRECT_REPORTS',
        'DIRECT_REPORTS,REPORTING_TREE',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 25000,
        4,
        1
    ),
    (
        'TEAM_LEAVE',
        'Team Leave Report',
        'Leave requests, scheduled absences, and utilization status across reporting team members.',
        'TEAM_REPORTS',
        3102,
        'DIRECT_REPORTS',
        'DIRECT_REPORTS,REPORTING_TREE',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 25000,
        5,
        1
    ),
    (
        'HR_EMPLOYEE_MASTER',
        'Employee Master Report',
        'Comprehensive employee profiles, designations, departments, job levels, managers, and status.',
        'HR_REPORTS',
        3103, -- Reports — HR Reports
        'ORGANIZATION',
        'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 50000,
        6,
        1
    ),
    (
        'HR_LEAVE_BALANCES',
        'Employee Leave Balance Report',
        'Current entitled, carried forward, utilized, pending, and net available balances by leave type.',
        'LEAVE_REPORTS',
        3104, -- Reports — Leave Reports
        'ORGANIZATION',
        'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 50000,
        7,
        1
    ),
    (
        'ATTENDANCE_MONTHLY_SUMMARY',
        'Monthly Attendance Report',
        'Aggregated monthly attendance register, scheduled days, present/absent days, and late/overtime totals.',
        'ATTENDANCE_REPORTS',
        3105, -- Reports — Attendance Reports
        'ORGANIZATION',
        'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION',
        1, 0, 0, 0,
        1, 1, 1, 1,
        500, 50000,
        8,
        1
    ),
    (
        'PAYROLL_REGISTER',
        'Payroll Register',
        'Comprehensive finalized payroll ledger detailing basic, gross, deductions, net pay, EPF, and ETF.',
        'PAYROLL_REPORTS',
        3107, -- Reports — Payroll Reports
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        1, 1, 1, 0, -- Salary, Bank
        1, 1, 1, 1,
        500, 50000,
        9,
        1
    ),
    (
        'PAYROLL_SUMMARY',
        'Payroll Summary',
        'Corporate period-wise payroll summary detailing total headcounts, gross, deductions, and employer costs.',
        'PAYROLL_REPORTS',
        3107,
        'ORGANIZATION',
        'DEPARTMENT,ORGANIZATION',
        0, 1, 0, 0, -- Salary
        1, 1, 1, 1,
        500, 10000,
        10,
        1
    ),
    (
        'ORG_HIERARCHY_REPORT',
        'Organization Hierarchy Report',
        'Parent-child department structure, appointed department heads, and active workforce distributions.',
        'HR_REPORTS',
        3103,
        'ORGANIZATION',
        'DEPARTMENT,DEPARTMENT_TREE,ORGANIZATION',
        0, 0, 0, 0,
        1, 1, 1, 1,
        500, 10000,
        11,
        1
    ),
    (
        'AUDIT_TRAIL_REPORT',
        'Audit Trail Report',
        'Detailed system security audit log of user mutations, actions, affected entities, and timestamps.',
        'AUDIT_REPORTS',
        3109, -- Reports — Audit Reports
        'ORGANIZATION',
        'ORGANIZATION',
        0, 0, 0, 1, -- AuditData
        1, 1, 1, 1,
        500, 50000,
        12,
        1
    ),

    -- ========================================================================
    -- PHASE 2: CATALOGUE-DEFINED PLACEHOLDERS (IsActive = 0)
    -- ========================================================================
    ('HR_NEW_JOINERS', 'New Joiners Report', 'Employees hired within the requested date window.', 'HR_REPORTS', 3103, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 20, 0),
    ('HR_SEPARATIONS', 'Employee Separations Report', 'Employees resigned, retired, or separated.', 'HR_REPORTS', 3103, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 21, 0),
    ('LEAVE_UTILIZATION', 'Leave Utilization Trend', 'Leave utilization trends and analytics across departments.', 'LEAVE_REPORTS', 3104, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 0, 0, 0, 0, 1, 1, 1, 1, 500, 10000, 22, 0),
    ('ATTENDANCE_OVERTIME', 'Overtime Analysis Report', 'Analysis of approved overtime hours and departments.', 'ATTENDANCE_REPORTS', 3105, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 25000, 23, 0),
    ('SHIFT_ROSTER_MASTER', 'Shift Roster Master', 'Current and future employee shift assignments.', 'SHIFT_REPORTS', 3106, 'ORGANIZATION', 'DEPARTMENT,ORGANIZATION', 1, 0, 0, 0, 1, 1, 1, 1, 500, 25000, 24, 0),
    ('PAYROLL_BANK_TRANSFER', 'Bank Transfer Report', 'Bank disbursement instructions and account schedules.', 'PAYROLL_REPORTS', 3107, 'ORGANIZATION', 'ORGANIZATION', 1, 1, 1, 0, 1, 1, 1, 1, 500, 25000, 25, 0),
    ('EXEC_HEADCOUNT_TREND', 'Headcount & Turnover Trends', 'Executive macro analytics on workforce headcount and turnover.', 'EXECUTIVE_REPORTS', 3108, 'ORGANIZATION', 'ORGANIZATION', 0, 0, 0, 0, 1, 1, 1, 1, 500, 5000, 26, 0),
    ('AUDIT_LOGIN_ACTIVITY', 'User Login & Security Activity', 'Authentication history, failed logins, and locked users.', 'AUDIT_REPORTS', 3109, 'ORGANIZATION', 'ORGANIZATION', 0, 0, 0, 1, 1, 1, 1, 1, 500, 25000, 27, 0)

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
        target.[UpdatedBy]            = 'SeedScript'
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
        source.[SortOrder], source.[IsActive], SYSUTCDATETIME(), 'SeedScript', SYSUTCDATETIME(), 'SeedScript'
    );

PRINT '  + Seeded and synchronized dbo.GP_ReportDefinitions.';
GO

PRINT '==================================================================';
PRINT 'Enterprise Reporting Catalogue Seeding Complete';
PRINT '==================================================================';
GO
