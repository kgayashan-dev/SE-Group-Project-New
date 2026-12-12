-- ============================================================================
-- GroupProject Database - Enterprise HR Reporting & Analytics Module
-- Script: backend/SQL/Reporting_Scope_StoredProcedures.sql
-- Description: Dynamic Data-Scope Resolution & Scoped Population Stored Procedures
--              1. dbo.ResolveReportDataScope
--              2. dbo.GetScopedEmployeeIDs
--              3. dbo.GetScopedDepartmentIDs
-- Architecture: FINNECT-DIGITAL Graph Recursion, Cycle Safety & Least Privilege
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Reporting Scope Stored Procedures';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.ResolveReportDataScope
-- Evaluates authenticated user identity, linked employee, report permissions,
-- permissible scopes, clamps requested scope, and enforces field-level access.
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
    -- Follows exact dbo.AccessValidate rules:
    -- 1. Active User-Specific override grants access.
    -- 2. Role-based grant applies ONLY if role is active (GP_UserRoles.IsActive=1),
    --    assignment is active (GP_RoleWiseUsers.IsActive=1), menu access is active,
    --    AND NO explicit user revocation exists (GP_UserSpecificAccess.IsActive=0).
    DECLARE @HasBasePermission BIT = 0;
    DECLARE @HasPortalAccess BIT = 0;

    -- Base report permission check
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

    -- Self-Service (3101) requires only 3101; Enterprise reports require 3002 AND Category AccessID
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
    -- (e.g. HR Reports 3103, Leave Reports 3104, Attendance 3105, Shift 3106, Payroll 3107, Exec 3108, Audit 3109)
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
                N'User has no valid data scope for this report.' AS [ScopeReason];
            RETURN;
        END
    END

    -- 7. Validate Requested Filter Constraints against Resolved Scope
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
                N'Unauthorized: Cannot query other employee records under SELF scope.' AS [ScopeReason];
            RETURN;
        END

        IF @RequestedDepartmentID IS NOT NULL AND @UserDepartmentID IS NOT NULL AND @RequestedDepartmentID <> @UserDepartmentID
        BEGIN
            SELECT 
                CAST(0 AS BIT) AS [IsAuthorized],
                @ResolvedEmployeeID AS [ResolvedEmployeeID],
                'NONE' AS [ResolvedScope],
                CAST(0 AS BIT) AS [CanViewPersonalData],
                CAST(0 AS BIT) AS [CanViewSalaryData],
                CAST(0 AS BIT) AS [CanViewBankData],
                CAST(0 AS BIT) AS [CanViewAuditData],
                N'Unauthorized: Requested department does not match employee assignment.' AS [ScopeReason];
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

    -- Bank Data Sensitive Check: AccessID 3114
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

    -- Audit Data Sensitive Check: AccessID 3109 or 2001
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

    -- Final Authorized Output
    SELECT 
        CAST(1 AS BIT) AS [IsAuthorized],
        @ResolvedEmployeeID AS [ResolvedEmployeeID],
        @ResolvedScope AS [ResolvedScope],
        @CanViewPersonalData AS [CanViewPersonalData],
        @CanViewSalaryData AS [CanViewSalaryData],
        @CanViewBankData AS [CanViewBankData],
        @CanViewAuditData AS [CanViewAuditData],
        N'Authorized under [' + @ResolvedScope + N'] scope.' AS [ScopeReason];
END;
GO
PRINT '  + Created stored procedure: [dbo].[ResolveReportDataScope]';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetScopedEmployeeIDs
-- Returns table of authorized EmployeeIDs based on resolved scope and filters.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetScopedEmployeeIDs]
    @LoginID             NVARCHAR(100),
    @ResolvedScope       NVARCHAR(50),
    @ResolvedEmployeeID  INT,
    @FilterDepartmentID  INT = NULL,
    @FilterEmployeeID    INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    CREATE TABLE #AllowedEmployees ([EmployeeID] INT NOT NULL PRIMARY KEY);

    IF @ResolvedScope = 'SELF'
    BEGIN
        IF @ResolvedEmployeeID IS NOT NULL
            INSERT INTO #AllowedEmployees VALUES (@ResolvedEmployeeID);
    END
    ELSE IF @ResolvedScope = 'DIRECT_REPORTS'
    BEGIN
        INSERT INTO #AllowedEmployees
        SELECT [EmployeeID]
        FROM [dbo].[GP_Employees]
        WHERE [ManagerEmployeeID] = @ResolvedEmployeeID
          AND (@FilterDepartmentID IS NULL OR [DepartmentID] = @FilterDepartmentID)
          AND (@FilterEmployeeID IS NULL OR [EmployeeID] = @FilterEmployeeID);
    END
    ELSE IF @ResolvedScope = 'REPORTING_TREE'
    BEGIN
        ;WITH SubTree AS (
            -- Direct reports
            SELECT
                e.[EmployeeID], 1 AS [Depth],
                CAST('/' + CAST(@ResolvedEmployeeID AS VARCHAR(10)) + '/' + CAST(e.[EmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
                CAST(0 AS BIT) AS [CycleDetected]
            FROM [dbo].[GP_Employees] e
            WHERE e.[ManagerEmployeeID] = @ResolvedEmployeeID

            UNION ALL

            -- Recursive reports
            SELECT
                sub.[EmployeeID], st.[Depth] + 1,
                CAST(st.[Path] + CAST(sub.[EmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
                CAST(CASE WHEN CHARINDEX('/' + CAST(sub.[EmployeeID] AS VARCHAR(10)) + '/', st.[Path]) > 0 THEN 1 ELSE 0 END AS BIT)
            FROM [dbo].[GP_Employees] sub
            INNER JOIN SubTree st ON sub.[ManagerEmployeeID] = st.[EmployeeID]
            WHERE st.[Depth] < 50 AND st.[CycleDetected] = 0
        )
        INSERT INTO #AllowedEmployees
        SELECT DISTINCT st.[EmployeeID]
        FROM SubTree st
        INNER JOIN [dbo].[GP_Employees] e ON st.[EmployeeID] = e.[EmployeeID]
        WHERE (@FilterDepartmentID IS NULL OR e.[DepartmentID] = @FilterDepartmentID)
          AND (@FilterEmployeeID IS NULL OR e.[EmployeeID] = @FilterEmployeeID);
    END
    ELSE IF @ResolvedScope = 'DEPARTMENT'
    BEGIN
        INSERT INTO #AllowedEmployees
        SELECT e.[EmployeeID]
        FROM [dbo].[GP_Employees] e
        WHERE e.[DepartmentID] IN (
            SELECT [DepartmentID] FROM [dbo].[GP_Departments]
            WHERE [DepartmentHeadID] = @ResolvedEmployeeID
               OR [DepartmentID] = @FilterDepartmentID
        )
        AND (@FilterDepartmentID IS NULL OR e.[DepartmentID] = @FilterDepartmentID)
        AND (@FilterEmployeeID IS NULL OR e.[EmployeeID] = @FilterEmployeeID);
    END
    ELSE IF @ResolvedScope = 'DEPARTMENT_TREE'
    BEGIN
        ;WITH DeptCTE AS (
            SELECT
                d.[DepartmentID], 1 AS [Depth],
                CAST('/' + CAST(d.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
                CAST(0 AS BIT) AS [CycleDetected]
            FROM [dbo].[GP_Departments] d
            WHERE d.[DepartmentHeadID] = @ResolvedEmployeeID
               OR d.[DepartmentID] = @FilterDepartmentID

            UNION ALL

            SELECT
                child.[DepartmentID], dt.[Depth] + 1,
                CAST(dt.[Path] + CAST(child.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
                CAST(CASE WHEN CHARINDEX('/' + CAST(child.[DepartmentID] AS VARCHAR(10)) + '/', dt.[Path]) > 0 THEN 1 ELSE 0 END AS BIT)
            FROM [dbo].[GP_Departments] child
            INNER JOIN DeptCTE dt ON child.[ParentDepartmentID] = dt.[DepartmentID]
            WHERE dt.[Depth] < 50 AND dt.[CycleDetected] = 0
        )
        INSERT INTO #AllowedEmployees
        SELECT e.[EmployeeID]
        FROM [dbo].[GP_Employees] e
        WHERE e.[DepartmentID] IN (SELECT [DepartmentID] FROM DeptCTE)
          AND (@FilterDepartmentID IS NULL OR e.[DepartmentID] = @FilterDepartmentID)
          AND (@FilterEmployeeID IS NULL OR e.[EmployeeID] = @FilterEmployeeID);
    END
    ELSE -- 'ORGANIZATION' or HR scope
    BEGIN
        INSERT INTO #AllowedEmployees
        SELECT e.[EmployeeID]
        FROM [dbo].[GP_Employees] e
        WHERE (@FilterDepartmentID IS NULL OR e.[DepartmentID] = @FilterDepartmentID)
          AND (@FilterEmployeeID IS NULL OR e.[EmployeeID] = @FilterEmployeeID);
    END

    SELECT [EmployeeID] FROM #AllowedEmployees ORDER BY [EmployeeID];
    DROP TABLE #AllowedEmployees;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetScopedEmployeeIDs]';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetScopedDepartmentIDs
-- Returns table of authorized DepartmentIDs based on resolved scope and filters.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetScopedDepartmentIDs]
    @LoginID             NVARCHAR(100),
    @ResolvedScope       NVARCHAR(50),
    @ResolvedEmployeeID  INT = NULL,
    @FilterDepartmentID  INT = NULL,
    @UserDepartmentID    INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @FilterDepartmentID IS NULL AND @UserDepartmentID IS NOT NULL
        SET @FilterDepartmentID = @UserDepartmentID;

    IF @ResolvedEmployeeID IS NULL AND @LoginID IS NOT NULL
    BEGIN
        SELECT TOP 1 @ResolvedEmployeeID = [EmployeeID]
        FROM [dbo].[GP_Employees]
        WHERE [LoginID] = @LoginID;
    END

    CREATE TABLE #AllowedDepartments ([DepartmentID] INT NOT NULL PRIMARY KEY);

    IF @ResolvedScope IN ('SELF', 'DIRECT_REPORTS', 'REPORTING_TREE')
    BEGIN
        INSERT INTO #AllowedDepartments
        SELECT DISTINCT [DepartmentID]
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @ResolvedEmployeeID
          AND [DepartmentID] IS NOT NULL
          AND (@FilterDepartmentID IS NULL OR [DepartmentID] = @FilterDepartmentID);
    END
    ELSE IF @ResolvedScope = 'DEPARTMENT'
    BEGIN
        INSERT INTO #AllowedDepartments
        SELECT [DepartmentID]
        FROM [dbo].[GP_Departments]
        WHERE ([DepartmentHeadID] = @ResolvedEmployeeID OR [DepartmentID] = @FilterDepartmentID)
          AND (@FilterDepartmentID IS NULL OR [DepartmentID] = @FilterDepartmentID);
    END
    ELSE IF @ResolvedScope = 'DEPARTMENT_TREE'
    BEGIN
        ;WITH DeptCTE AS (
            SELECT
                d.[DepartmentID], 1 AS [Depth],
                CAST('/' + CAST(d.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
                CAST(0 AS BIT) AS [CycleDetected]
            FROM [dbo].[GP_Departments] d
            WHERE d.[DepartmentHeadID] = @ResolvedEmployeeID
               OR d.[DepartmentID] = @FilterDepartmentID

            UNION ALL

            SELECT
                child.[DepartmentID], dt.[Depth] + 1,
                CAST(dt.[Path] + CAST(child.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
                CAST(CASE WHEN CHARINDEX('/' + CAST(child.[DepartmentID] AS VARCHAR(10)) + '/', dt.[Path]) > 0 THEN 1 ELSE 0 END AS BIT)
            FROM [dbo].[GP_Departments] child
            INNER JOIN DeptCTE dt ON child.[ParentDepartmentID] = dt.[DepartmentID]
            WHERE dt.[Depth] < 50 AND dt.[CycleDetected] = 0
        )
        INSERT INTO #AllowedDepartments
        SELECT [DepartmentID] FROM DeptCTE
        WHERE (@FilterDepartmentID IS NULL OR [DepartmentID] = @FilterDepartmentID);
    END
    ELSE -- 'ORGANIZATION'
    BEGIN
        INSERT INTO #AllowedDepartments
        SELECT [DepartmentID]
        FROM [dbo].[GP_Departments]
        WHERE (@FilterDepartmentID IS NULL OR [DepartmentID] = @FilterDepartmentID);
    END

    SELECT [DepartmentID] FROM #AllowedDepartments ORDER BY [DepartmentID];
    DROP TABLE #AllowedDepartments;
END;
GO
PRINT '  + Created stored procedure: [dbo].[GetScopedDepartmentIDs]';
GO

PRINT '==================================================================';
PRINT 'Reporting Scope Stored Procedures Deployment Complete';
PRINT '==================================================================';
GO
