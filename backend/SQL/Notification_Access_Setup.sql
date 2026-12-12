-- ============================================================================
-- Notification_Access_Setup.sql
-- Registers Notifications Center in GP_AccessList (AccessID: 1009)
-- Grants universal access to all active roles so every employee can access
-- their personal notification center and notification preferences.
-- Idempotent, safe to rerun.
-- ============================================================================

SET NOCOUNT ON;

PRINT '====================================================================';
PRINT 'Deploying Notification Center Access Permissions (AccessID: 1009)';
PRINT '====================================================================';

-- 1. Register in GP_AccessList
MERGE [dbo].[GP_AccessList] AS target
USING (VALUES
    (1009, 1, 'Administration', 'Notifications Center', '/main/notifications', 1, 9, 1)
) AS source ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
ON target.[AccessID] = source.[AccessID]
WHEN MATCHED THEN
    UPDATE SET
        target.[ModuleName]    = source.[ModuleName],
        target.[FunctionName]  = source.[FunctionName],
        target.[NavigationURL] = source.[NavigationURL],
        target.[IsActive]      = 1
WHEN NOT MATCHED THEN
    INSERT ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES (source.[AccessID], source.[ModuleID], source.[ModuleName], source.[FunctionName], source.[NavigationURL], source.[MenuID], source.[DisplayOrder], source.[IsActive]);

PRINT '  + Registered AccessID 1009 (/main/notifications) in [dbo].[GP_AccessList]';

-- 2. Grant AccessID 1009 to All Active Roles
INSERT INTO [dbo].[RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
SELECT ur.[RoleID], 1009, 1, 'NotificationSetup', GETDATE()
FROM [dbo].[GP_UserRoles] ur
WHERE ur.[IsActive] = 1
  AND NOT EXISTS (
      SELECT 1 FROM [dbo].[RoleWiseMenuAccess] rma
      WHERE rma.[RoleID] = ur.[RoleID] AND rma.[AccessID] = 1009
  );

IF OBJECT_ID(N'[dbo].[GP_RoleWiseMenuAccess]', N'U') IS NOT NULL
BEGIN
    INSERT INTO [dbo].[GP_RoleWiseMenuAccess] ([RoleID], [AccessID], [IsActive], [AddedBy], [AddedDate])
    SELECT ur.[RoleID], 1009, 1, 'NotificationSetup', GETDATE()
    FROM [dbo].[GP_UserRoles] ur
    WHERE ur.[IsActive] = 1
      AND NOT EXISTS (
          SELECT 1 FROM [dbo].[GP_RoleWiseMenuAccess] rma
          WHERE rma.[RoleID] = ur.[RoleID] AND rma.[AccessID] = 1009
      );
END

PRINT '  + Granted AccessID 1009 to all active system roles';
PRINT '====================================================================';
PRINT 'Notification Access Setup Completed Successfully';
PRINT '====================================================================';
