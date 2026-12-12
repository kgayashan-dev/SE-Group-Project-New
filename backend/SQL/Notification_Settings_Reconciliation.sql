-- ============================================================================
-- Script: backend/SQL/Notification_Settings_Reconciliation.sql
-- Description: Reconciles dbo.GP_NotificationSettings to support Level 1
-- global notification subsystem controls (real-time, retry, retention, quiet hours).
-- Idempotent, safe on repeated runs, preserves all existing data.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Reconciling dbo.GP_NotificationSettings schema...';
GO

IF OBJECT_ID(N'[dbo].[GP_NotificationSettings]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'EnableRealTimeNotifications')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [EnableRealTimeNotifications] BIT NOT NULL CONSTRAINT [DF_GP_NotificationSettings_RealTime] DEFAULT (1);
        PRINT '  + Added column EnableRealTimeNotifications';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'EnableRetry')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [EnableRetry] BIT NOT NULL CONSTRAINT [DF_GP_NotificationSettings_Retry] DEFAULT (1);
        PRINT '  + Added column EnableRetry';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'MaxRetryAttempts')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [MaxRetryAttempts] INT NOT NULL CONSTRAINT [DF_GP_NotificationSettings_MaxRetries] DEFAULT (3);
        PRINT '  + Added column MaxRetryAttempts';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'RetryDelaySeconds')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [RetryDelaySeconds] INT NOT NULL CONSTRAINT [DF_GP_NotificationSettings_RetryDelay] DEFAULT (60);
        PRINT '  + Added column RetryDelaySeconds';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'RetentionDays')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [RetentionDays] INT NOT NULL CONSTRAINT [DF_GP_NotificationSettings_Retention] DEFAULT (90);
        PRINT '  + Added column RetentionDays';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'EnableQuietHours')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [EnableQuietHours] BIT NOT NULL CONSTRAINT [DF_GP_NotificationSettings_QuietHours] DEFAULT (0);
        PRINT '  + Added column EnableQuietHours';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'QuietHoursStart')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [QuietHoursStart] VARCHAR(5) NOT NULL CONSTRAINT [DF_GP_NotificationSettings_QuietStart] DEFAULT ('22:00');
        PRINT '  + Added column QuietHoursStart';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = 'QuietHoursEnd')
    BEGIN
        ALTER TABLE [dbo].[GP_NotificationSettings]
            ADD [QuietHoursEnd] VARCHAR(5) NOT NULL CONSTRAINT [DF_GP_NotificationSettings_QuietEnd] DEFAULT ('06:00');
        PRINT '  + Added column QuietHoursEnd';
    END
END
GO

PRINT '>>> dbo.GP_NotificationSettings schema reconciled successfully.';
GO
