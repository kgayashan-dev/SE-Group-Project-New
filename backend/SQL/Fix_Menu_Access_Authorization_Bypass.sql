-- ============================================================================
-- SCRIPT: Fix_Menu_Access_Authorization_Bypass.sql
-- PURPOSE: Remove hardcoded superuser/admin bypass from [dbo].[GetMenuID]
--          and [dbo].[AccessValidate], enforcing true effective AccessID
--          permissions as mandated by GEMINI.md and Finnect Digital standards.
--
-- RULES:
--   1. Effective AccessIDs are the only authorization mechanism.
--   2. No hardcoded checks for 'admin', 'System Administrator', or role names.
--   3. When a function is revoked for a role (RoleWiseMenuAccess.IsActive = 0)
--      and not explicitly overridden in GP_UserSpecificAccess (IsActive = 1),
--      it is immediately removed from the user's sidebar and navigation.
--   4. If an individual override in GP_UserSpecificAccess has IsActive = 0,
--      it explicitly revokes that function even if granted to the role.
-- ============================================================================

USE [GroupProject]; -- Replace with your database name if different
GO

PRINT '========================================================================';
PRINT 'DEPLOYING FIX: REMOVING HARDCODED BYPASS FROM GetMenuID & AccessValidate';
PRINT '========================================================================';
GO

-- ────────────────────────────────────────────────────────────────────────────
-- 1. [dbo].[GetMenuID]
-- Called by: AuthController.cs (POST auth/GetMenuID, GET auth/GetMenuID)
-- Loads navigation items & permissions for the authenticated session user
-- ────────────────────────────────────────────────────────────────────────────
CREATE OR ALTER PROCEDURE [dbo].[GetMenuID]
(
    @LoginID    NVARCHAR(50),
    @MenuID     INT = 0,
    @SubMenuID  INT = -1
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Resolve @LoginID: supports either LoginID (e.g. USR0001) or UserName
    DECLARE @ActualLoginID NVARCHAR(50) = @LoginID;
    DECLARE @ActualUserName NVARCHAR(100) = @LoginID;

    SELECT TOP 1 
        @ActualLoginID = [LoginID], 
        @ActualUserName = [UserName]
    FROM [dbo].[GP_Users]
    WHERE LOWER(LTRIM(RTRIM([UserName]))) = LOWER(LTRIM(RTRIM(@LoginID)))
       OR LOWER(LTRIM(RTRIM([LoginID])))  = LOWER(LTRIM(RTRIM(@LoginID)));

    -- Resolve User's Active Roles
    ;WITH UserEffectiveRoles AS
    (
        -- Active explicitly assigned roles
        SELECT ru.[RoleID]
        FROM [dbo].[GP_RoleWiseUsers] ru
        WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
          AND ru.[IsActive] = 1

        UNION

        -- Fallback to Standard User role if no active roles are assigned
        SELECT ur.[RoleID]
        FROM [dbo].[GP_UserRoles] ur
        WHERE ur.[RoleName] = 'Standard User'
          AND ur.[IsActive] = 1
          AND NOT EXISTS (
              SELECT 1 FROM [dbo].[GP_RoleWiseUsers] ru
              WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
                AND ru.[IsActive] = 1
          )
    ),
    RoleGrantedItems AS
    (
        -- Permissions actively granted to the user's assigned roles
        SELECT DISTINCT al.[AccessID]
        FROM UserEffectiveRoles uer
        INNER JOIN [dbo].[RoleWiseMenuAccess] rm 
            ON uer.[RoleID] = rm.[RoleID] AND rm.[IsActive] = 1
        INNER JOIN [dbo].[GP_UserRoles] ur 
            ON uer.[RoleID] = ur.[RoleID] AND ur.[IsActive] = 1
        INNER JOIN [dbo].[GP_AccessList] al 
            ON al.[AccessID] = rm.[AccessID] AND al.[IsActive] = 1
    ),
    UserAccessibleIDs AS
    (
        -- Granted by Role, UNLESS explicitly revoked in GP_UserSpecificAccess (IsActive = 0)
        SELECT rgi.[AccessID]
        FROM RoleGrantedItems rgi
        WHERE NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
            WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
              AND usa.[AccessID] = rgi.[AccessID]
              AND usa.[IsActive] = 0
        )

        UNION

        -- Explicitly granted by User-Specific Override (IsActive = 1)
        SELECT usa.[AccessID]
        FROM [dbo].[GP_UserSpecificAccess] usa
        INNER JOIN [dbo].[GP_AccessList] al 
            ON al.[AccessID] = usa.[AccessID] AND al.[IsActive] = 1
        WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
          AND usa.[IsActive] = 1
    )
    SELECT DISTINCT
        al.[AccessID]      AS FunctionID,
        al.[AccessID]      AS AccessID,
        al.[FunctionName]  AS FunctionName,
        al.[NavigationURL] AS NavigationURL,
        al.[NavigationURL] AS URL,
        al.[DisplayOrder]  AS DisplayOrder,
        al.[DisplayOrder]  AS SortOrder,
        al.[MenuID]        AS MenuID,
        al.[ModuleID]      AS ModuleID,
        al.[ModuleName]    AS ModuleName,
        al.[ModuleName]    AS Module
    FROM UserAccessibleIDs uai
    INNER JOIN [dbo].[GP_AccessList] al ON uai.[AccessID] = al.[AccessID]
    WHERE al.[IsActive] = 1
      AND (@MenuID = 0 OR al.[MenuID] = @MenuID)
    ORDER BY al.[DisplayOrder], al.[AccessID];
END;
GO

PRINT '>>> [dbo].[GetMenuID] deployed successfully without bypass.';
GO

-- ────────────────────────────────────────────────────────────────────────────
-- 2. [dbo].[AccessValidate]
-- Called by: AdminController.cs, APIHelper.cs
-- Validates whether a user has access to any of the specified comma-separated AccessIDs
-- ────────────────────────────────────────────────────────────────────────────
CREATE OR ALTER PROCEDURE [dbo].[AccessValidate]
(
    @LoginID        NVARCHAR(50),
    @AccessIDList   NVARCHAR(MAX)
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LoginID = LTRIM(RTRIM(@LoginID));

    DECLARE @ActualLoginID NVARCHAR(50) = @LoginID;
    DECLARE @ActualUserName NVARCHAR(100) = @LoginID;

    SELECT TOP 1 
        @ActualLoginID = [LoginID],
        @ActualUserName = [UserName]
    FROM [dbo].[GP_Users]
    WHERE LOWER(LTRIM(RTRIM([UserName]))) = LOWER(@LoginID)
       OR LOWER(LTRIM(RTRIM([LoginID])))  = LOWER(@LoginID);

    DECLARE @AllowedCount INT = 0;

    SELECT @AllowedCount = COUNT(1)
    FROM STRING_SPLIT(@AccessIDList, ',') s
    WHERE TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT) IS NOT NULL
      AND (
          -- Explicitly granted by User-Specific Override
          EXISTS (
              SELECT 1
              FROM [dbo].[GP_UserSpecificAccess] usa
              WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
                AND usa.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                AND usa.[IsActive] = 1
          )
          -- Granted by Role (and NOT explicitly revoked for this user in GP_UserSpecificAccess)
          OR (
              EXISTS (
                  SELECT 1
                  FROM [dbo].[GP_RoleWiseUsers] ru
                  JOIN [dbo].[RoleWiseMenuAccess] rma ON ru.[RoleID] = rma.[RoleID]
                  JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                  WHERE (ru.[UserID] = @ActualLoginID OR ru.[UserID] = @LoginID)
                    AND rma.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                    AND ru.[IsActive] = 1
                    AND ur.[IsActive] = 1
                    AND rma.[IsActive] = 1
              )
              AND NOT EXISTS (
                  SELECT 1
                  FROM [dbo].[GP_UserSpecificAccess] usa
                  WHERE (usa.[LoginID] = @ActualLoginID OR usa.[LoginID] = @LoginID)
                    AND usa.[AccessID] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
                    AND usa.[IsActive] = 0
              )
          )
      );

    -- APIHelper authorizes when at least one row is returned.
    IF @AllowedCount > 0
        SELECT 1 AS [HasAccess];
END;
GO

PRINT '>>> [dbo].[AccessValidate] deployed successfully without bypass.';
GO

PRINT '========================================================================';
PRINT 'FIX DEPLOYMENT COMPLETED!';
PRINT '========================================================================';
GO
