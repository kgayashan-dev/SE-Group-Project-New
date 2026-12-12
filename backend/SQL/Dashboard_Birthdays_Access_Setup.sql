-- Register the dashboard birthday widget as an assignable function.
-- Run after GP_AccessList and RoleWiseMenuAccess exist.
-- No role is granted automatically; assign it in Rolewise Functions.
USE [GroupProject];
GO

SET XACT_ABORT ON;
GO

BEGIN TRANSACTION;

IF EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 1010)
BEGIN
    UPDATE [dbo].[GP_AccessList]
    SET [ModuleID] = 1,
        [ModuleName] = N'Administration',
        [FunctionName] = N'View Upcoming Birthdays',
        [NavigationURL] = NULL,
        [MenuID] = 1,
        [DisplayOrder] = 10,
        [IsActive] = 1
    WHERE [AccessID] = 1010;
END
ELSE
BEGIN
    INSERT INTO [dbo].[GP_AccessList]
        ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
    VALUES
        (1010, 1, N'Administration', N'View Upcoming Birthdays', NULL, 1, 10, 1);
END;

COMMIT TRANSACTION;
GO
