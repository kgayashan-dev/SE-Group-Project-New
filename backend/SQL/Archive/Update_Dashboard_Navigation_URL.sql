-- ============================================================================
-- Script: Update_Dashboard_Navigation_URL.sql
-- Description: Updates the NavigationURL for AccessID = 1001 (Dashboard Overview)
--              from '/main' to '/main/dashboard'.
--              Enables granting and revoking access specifically to /main/dashboard
--              via role-based access control and user overrides.
-- ============================================================================

SET NOCOUNT ON;

IF EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 1001)
BEGIN
    UPDATE [dbo].[GP_AccessList]
    SET [NavigationURL] = N'/main/dashboard'
    WHERE [AccessID] = 1001;

    PRINT 'Successfully updated [dbo].[GP_AccessList] AccessID 1001 NavigationURL to ''/main/dashboard''.';
END
ELSE
BEGIN
    PRINT 'AccessID 1001 not found in [dbo].[GP_AccessList].';
END
GO
