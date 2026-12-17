-- ============================================================================
-- GroupProject Database - Leave Approval Access Diagnostic Script
-- Script: backend/SQL/LeaveApproval_Access_Diagnostic.sql
-- Description: Diagnostic procedure and analytical queries to inspect and verify
--              AccessID: 5002 (Leave Approvals) assignments across roles and users.
--              Adheres strictly to the unified AccessID authorization model.
--              Never exposes password hashes, salts, or security tokens.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Leave Approval Access Diagnostic Procedure...';
GO

-- ============================================================================
-- Procedure: [dbo].[usp_DiagnoseUserLeaveApprovalAccess]
-- Accepts @LoginID and analyzes role-wise and user-specific effective permissions.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_DiagnoseUserLeaveApprovalAccess]
(
    @LoginID NVARCHAR(100)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(ISNULL(@LoginID, N'')));

    IF @LoginID = N''
    BEGIN
        RAISERROR('Valid LoginID is required.', 16, 1);
        RETURN;
    END

    -- ------------------------------------------------------------------------
    -- Result Set 1: User Account & Linked Employee Profile
    -- ------------------------------------------------------------------------
    SELECT 
        u.[LoginID],
        u.[UserName],
        u.[Email]                               AS [UserEmail],
        u.[IsActive]                            AS [IsUserActive],
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName],
        e.[Email]                               AS [EmployeeEmail],
        e.[DepartmentID],
        dept.[DepartmentName],
        e.[ManagerEmployeeID],
        e.[IsActive]                            AS [IsEmployeeActive]
    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[GP_Employees] e ON u.[LoginID] = e.[LoginID]
    LEFT JOIN [dbo].[GP_Departments] dept ON e.[DepartmentID] = dept.[DepartmentID]
    WHERE u.[LoginID] = @LoginID OR u.[UserName] = @LoginID;

    -- ------------------------------------------------------------------------
    -- Result Set 2: Assigned Roles
    -- ------------------------------------------------------------------------
    SELECT 
        rwu.[RoleWiseUserID],
        rwu.[UserID]                            AS [LoginID],
        rwu.[RoleID],
        ur.[RoleName],
        rwu.[IsActive]                          AS [IsAssignmentActive],
        ur.[IsActive]                           AS [IsRoleActive]
    FROM [dbo].[GP_RoleWiseUsers] rwu
    JOIN [dbo].[GP_UserRoles] ur ON rwu.[RoleID] = ur.[RoleID]
    WHERE rwu.[UserID] = @LoginID;

    -- ------------------------------------------------------------------------
    -- Result Set 3: Role-Wise Permissions Granted
    -- ------------------------------------------------------------------------
    SELECT DISTINCT
        ur.[RoleID],
        ur.[RoleName],
        al.[AccessID],
        al.[ModuleName],
        al.[FunctionName],
        al.[NavigationURL],
        rma.[IsActive]                          AS [IsAccessActive]
    FROM [dbo].[GP_RoleWiseUsers] rwu
    JOIN [dbo].[GP_UserRoles] ur ON rwu.[RoleID] = ur.[RoleID]
    JOIN [dbo].[RoleWiseMenuAccess] rma ON ur.[RoleID] = rma.[RoleID]
    JOIN [dbo].[GP_AccessList] al ON rma.[AccessID] = al.[AccessID]
    WHERE rwu.[UserID] = @LoginID
      AND rwu.[IsActive] = 1
      AND ur.[IsActive] = 1
      AND rma.[IsActive] = 1
      AND al.[IsActive] = 1
    ORDER BY al.[AccessID];

    -- ------------------------------------------------------------------------
    -- Result Set 4: User-Specific Permissions Granted
    -- ------------------------------------------------------------------------
    SELECT 
        usa.[UserSpecificAccessID],
        usa.[LoginID],
        al.[AccessID],
        al.[ModuleName],
        al.[FunctionName],
        al.[NavigationURL],
        usa.[IsActive]
    FROM [dbo].[GP_UserSpecificAccess] usa
    JOIN [dbo].[GP_AccessList] al ON usa.[AccessID] = al.[AccessID]
    WHERE usa.[LoginID] = @LoginID
      AND usa.[IsActive] = 1
      AND al.[IsActive] = 1
    ORDER BY al.[AccessID];

    -- ------------------------------------------------------------------------
    -- Result Set 5: Effective Access Summary & Leave Approval (5002) Flag
    -- ------------------------------------------------------------------------
    ;WITH EffectiveAccess AS (
        -- Path A: Role-Wise
        SELECT al.[AccessID]
        FROM [dbo].[GP_RoleWiseUsers] rwu
        JOIN [dbo].[GP_UserRoles] ur ON rwu.[RoleID] = ur.[RoleID]
        JOIN [dbo].[RoleWiseMenuAccess] rma ON ur.[RoleID] = rma.[RoleID]
        JOIN [dbo].[GP_AccessList] al ON rma.[AccessID] = al.[AccessID]
        WHERE rwu.[UserID] = @LoginID
          AND rwu.[IsActive] = 1
          AND ur.[IsActive] = 1
          AND rma.[IsActive] = 1
          AND al.[IsActive] = 1

        UNION

        -- Path B: User-Specific
        SELECT al.[AccessID]
        FROM [dbo].[GP_UserSpecificAccess] usa
        JOIN [dbo].[GP_AccessList] al ON usa.[AccessID] = al.[AccessID]
        WHERE usa.[LoginID] = @LoginID
          AND usa.[IsActive] = 1
          AND al.[IsActive] = 1
    )
    SELECT 
        @LoginID AS [LoginID],
        COUNT(*) AS [TotalEffectiveAccessCount],
        CASE WHEN EXISTS (SELECT 1 FROM EffectiveAccess WHERE [AccessID] = 5002) THEN 1 ELSE 0 END AS [HasLeaveApprovalAccess_5002],
        CASE WHEN EXISTS (SELECT 1 FROM EffectiveAccess WHERE [AccessID] = 5001) THEN 1 ELSE 0 END AS [HasApplyLeaveAccess_5001],
        CASE WHEN EXISTS (SELECT 1 FROM EffectiveAccess WHERE [AccessID] = 5003) THEN 1 ELSE 0 END AS [HasLeaveBalanceAccess_5003],
        CASE WHEN EXISTS (SELECT 1 FROM EffectiveAccess WHERE [AccessID] = 5004) THEN 1 ELSE 0 END AS [HasLeaveTypeAccess_5004]
    FROM EffectiveAccess;
END
GO
PRINT 'Created stored procedure: [dbo].[usp_DiagnoseUserLeaveApprovalAccess]';
GO

-- ============================================================================
-- Analytical Diagnostic Queries for Permission Administration
-- ============================================================================

PRINT '----------------------------------------------------------------------';
PRINT '1. All Roles Assigned AccessID: 5002 in dbo.RoleWiseMenuAccess';
PRINT '----------------------------------------------------------------------';
SELECT 
    ur.[RoleID],
    ur.[RoleName],
    ur.[IsActive] AS [IsRoleActive],
    rma.[RoleWiseMenuAccessID],
    rma.[AccessID],
    rma.[IsActive] AS [IsMenuAccessActive]
FROM [dbo].[RoleWiseMenuAccess] rma
JOIN [dbo].[GP_UserRoles] ur ON rma.[RoleID] = ur.[RoleID]
WHERE rma.[AccessID] = 5002
ORDER BY ur.[RoleName];
GO

PRINT '----------------------------------------------------------------------';
PRINT '2. All Active Users Receiving AccessID: 5002 Through Active Roles';
PRINT '----------------------------------------------------------------------';
SELECT DISTINCT
    u.[LoginID],
    u.[UserName],
    u.[Email],
    ur.[RoleID],
    ur.[RoleName]
FROM [dbo].[GP_Users] u
JOIN [dbo].[GP_RoleWiseUsers] rwu ON u.[LoginID] = rwu.[UserID]
JOIN [dbo].[GP_UserRoles] ur ON rwu.[RoleID] = ur.[RoleID]
JOIN [dbo].[RoleWiseMenuAccess] rma ON ur.[RoleID] = rma.[RoleID]
WHERE rma.[AccessID] = 5002
  AND u.[IsActive] = 1
  AND rwu.[IsActive] = 1
  AND ur.[IsActive] = 1
  AND rma.[IsActive] = 1
ORDER BY u.[LoginID], ur.[RoleName];
GO

PRINT '----------------------------------------------------------------------';
PRINT '3. All Active Users Receiving AccessID: 5002 Through User-Specific Access';
PRINT '----------------------------------------------------------------------';
SELECT 
    u.[LoginID],
    u.[UserName],
    u.[Email],
    usa.[UserSpecificAccessID],
    usa.[AccessID],
    usa.[IsActive]
FROM [dbo].[GP_UserSpecificAccess] usa
JOIN [dbo].[GP_Users] u ON usa.[LoginID] = u.[LoginID]
WHERE usa.[AccessID] = 5002
  AND u.[IsActive] = 1
  AND usa.[IsActive] = 1
ORDER BY u.[LoginID];
GO

PRINT '----------------------------------------------------------------------';
PRINT '4. Inactive or Duplicate Access Assignments for AccessID: 5002';
PRINT '----------------------------------------------------------------------';
SELECT 
    N'RoleWiseMenuAccess' AS [SourceTable],
    rma.[RoleID] AS [TargetID],
    ur.[RoleName] AS [TargetName],
    COUNT(*) AS [RecordCount],
    SUM(CASE WHEN rma.[IsActive] = 1 THEN 1 ELSE 0 END) AS [ActiveCount],
    SUM(CASE WHEN rma.[IsActive] = 0 THEN 1 ELSE 0 END) AS [InactiveCount]
FROM [dbo].[RoleWiseMenuAccess] rma
LEFT JOIN [dbo].[GP_UserRoles] ur ON rma.[RoleID] = ur.[RoleID]
WHERE rma.[AccessID] = 5002
GROUP BY rma.[RoleID], ur.[RoleName]
HAVING COUNT(*) > 1 OR SUM(CASE WHEN rma.[IsActive] = 0 THEN 1 ELSE 0 END) > 0

UNION ALL

SELECT 
    N'GP_UserSpecificAccess' AS [SourceTable],
    NULL AS [TargetID],
    usa.[LoginID] AS [TargetName],
    COUNT(*) AS [RecordCount],
    SUM(CASE WHEN usa.[IsActive] = 1 THEN 1 ELSE 0 END) AS [ActiveCount],
    SUM(CASE WHEN usa.[IsActive] = 0 THEN 1 ELSE 0 END) AS [InactiveCount]
FROM [dbo].[GP_UserSpecificAccess] usa
WHERE usa.[AccessID] = 5002
GROUP BY usa.[LoginID]
HAVING COUNT(*) > 1 OR SUM(CASE WHEN usa.[IsActive] = 0 THEN 1 ELSE 0 END) > 0;
GO
