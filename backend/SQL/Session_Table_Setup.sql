-- ============================================================================
-- SCRIPT: Session_Table_Setup.sql
-- DESCRIPTION: Staged, rerunnable schema migration for server-side authenticated sessions
--              and user security stamps for session fixation prevention and revocation.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Session & Authentication Security Tables...';
GO

-- 1. Ensure SecurityStamp column exists on [dbo].[GP_Users] with NOT NULL constraint
IF COL_LENGTH(N'[dbo].[GP_Users]', N'SecurityStamp') IS NULL
BEGIN
    ALTER TABLE [dbo].[GP_Users]
        ADD [SecurityStamp] NVARCHAR(64) NULL;
    PRINT 'Added [SecurityStamp] column to [dbo].[GP_Users].';
END
GO

-- Populate any NULL or empty SecurityStamp values with a fresh GUID
UPDATE [dbo].[GP_Users]
SET [SecurityStamp] = CONVERT(NVARCHAR(64), NEWID())
WHERE [SecurityStamp] IS NULL OR LTRIM(RTRIM([SecurityStamp])) = '';
GO

-- Alter column to NOT NULL once all rows are guaranteed populated
IF EXISTS (
    SELECT 1 
    FROM sys.columns 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_Users]') 
      AND name = N'SecurityStamp' 
      AND is_nullable = 1
)
BEGIN
    ALTER TABLE [dbo].[GP_Users]
        ALTER COLUMN [SecurityStamp] NVARCHAR(64) NOT NULL;
    PRINT 'Enforced NOT NULL constraint on [dbo].[GP_Users].[SecurityStamp].';
END
GO

-- Ensure default constraint exists for SecurityStamp
IF NOT EXISTS (
    SELECT 1 
    FROM sys.default_constraints dc
    JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
    WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[GP_Users]') AND c.name = N'SecurityStamp'
)
BEGIN
    ALTER TABLE [dbo].[GP_Users]
        ADD CONSTRAINT [DF_GP_Users_SecurityStamp] DEFAULT (CONVERT(NVARCHAR(64), NEWID())) FOR [SecurityStamp];
    PRINT 'Added default constraint DF_GP_Users_SecurityStamp.';
END
GO

-- 2. Create or migrate [dbo].[GP_UserSessions] table
IF OBJECT_ID(N'[dbo].[GP_UserSessions]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_UserSessions] (
        [UserSessionID]          BIGINT IDENTITY(1,1) NOT NULL,
        [SessionTokenHash]       VARCHAR(64)          NOT NULL,
        [LoginID]                NVARCHAR(50)         NOT NULL,
        [CreatedDateUtc]         DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_UserSessions_CreatedDateUtc] DEFAULT (SYSUTCDATETIME()),
        [LastActivityDateUtc]    DATETIME2(7)         NOT NULL CONSTRAINT [DF_GP_UserSessions_LastActivityDateUtc] DEFAULT (SYSUTCDATETIME()),
        [IdleExpiresDateUtc]     DATETIME2(7)         NOT NULL,
        [AbsoluteExpiresDateUtc] DATETIME2(7)         NOT NULL,
        [RevokedDateUtc]         DATETIME2(7)         NULL,
        [RevokedBy]              NVARCHAR(50)         NULL,
        [RevocationReason]       NVARCHAR(255)        NULL,
        [IPAddress]              VARCHAR(50)          NULL,
        [UserAgent]              NVARCHAR(255)        NULL,
        [AuthenticationMethod]   NVARCHAR(50)         NOT NULL CONSTRAINT [DF_GP_UserSessions_AuthMethod] DEFAULT ('Password'),
        [SecurityStamp]          NVARCHAR(64)         NOT NULL,
        [BindingTokenHash]       VARBINARY(32)        NULL,
        [SessionGeneration]      NVARCHAR(64)         NOT NULL CONSTRAINT [DF_GP_UserSessions_SessionGeneration] DEFAULT (CONVERT(NVARCHAR(64), NEWID())),
        [IsActive]               BIT                  NOT NULL CONSTRAINT [DF_GP_UserSessions_IsActive] DEFAULT (1),
        CONSTRAINT [PK_GP_UserSessions] PRIMARY KEY CLUSTERED ([UserSessionID] ASC)
    );
    PRINT 'Created table [dbo].[GP_UserSessions].';
END
ELSE
BEGIN
    PRINT 'Table [dbo].[GP_UserSessions] already exists. Verifying columns and constraints...';
    
    -- Stage SessionTokenHash safely if missing
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'SessionTokenHash') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_UserSessions] ADD [SessionTokenHash] VARCHAR(64) NULL;
        PRINT 'Added nullable [SessionTokenHash] column.';
        
        -- Populate unique hashes for existing transient rows or purge legacy sessions via dynamic SQL to avoid compilation binding errors
        EXEC sp_executesql N'UPDATE [dbo].[GP_UserSessions] SET [SessionTokenHash] = LOWER(CONVERT(VARCHAR(64), HASHBYTES(''SHA2_256'', CONVERT(VARCHAR(36), NEWID()) + CONVERT(VARCHAR(30), [UserSessionID])), 2)) WHERE [SessionTokenHash] IS NULL;';
        
        EXEC sp_executesql N'ALTER TABLE [dbo].[GP_UserSessions] ALTER COLUMN [SessionTokenHash] VARCHAR(64) NOT NULL;';
        PRINT 'Enforced NOT NULL on [SessionTokenHash].';
    END

    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'LoginID') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [LoginID] NVARCHAR(50) NOT NULL DEFAULT '';
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'CreatedDateUtc') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [CreatedDateUtc] DATETIME2(7) NOT NULL DEFAULT (SYSUTCDATETIME());
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'LastActivityDateUtc') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [LastActivityDateUtc] DATETIME2(7) NOT NULL DEFAULT (SYSUTCDATETIME());
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'IdleExpiresDateUtc') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [IdleExpiresDateUtc] DATETIME2(7) NOT NULL DEFAULT (SYSUTCDATETIME());
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'AbsoluteExpiresDateUtc') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [AbsoluteExpiresDateUtc] DATETIME2(7) NOT NULL DEFAULT (SYSUTCDATETIME());
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'RevokedDateUtc') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [RevokedDateUtc] DATETIME2(7) NULL;
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'RevokedBy') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [RevokedBy] NVARCHAR(50) NULL;
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'RevocationReason') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [RevocationReason] NVARCHAR(255) NULL;
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'IPAddress') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [IPAddress] VARCHAR(50) NULL;
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'UserAgent') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [UserAgent] NVARCHAR(255) NULL;
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'AuthenticationMethod') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [AuthenticationMethod] NVARCHAR(50) NOT NULL DEFAULT ('Password');
    
    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'SecurityStamp') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_UserSessions] ADD [SecurityStamp] NVARCHAR(64) NULL;
        EXEC sp_executesql N'UPDATE [dbo].[GP_UserSessions] SET [SecurityStamp] = CONVERT(NVARCHAR(64), NEWID()) WHERE [SecurityStamp] IS NULL;';
        EXEC sp_executesql N'ALTER TABLE [dbo].[GP_UserSessions] ALTER COLUMN [SecurityStamp] NVARCHAR(64) NOT NULL;';
    END

    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'IsActive') IS NULL
        ALTER TABLE [dbo].[GP_UserSessions] ADD [IsActive] BIT NOT NULL DEFAULT (1);

    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'BindingTokenHash') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_UserSessions] ADD [BindingTokenHash] VARBINARY(32) NULL;
        PRINT 'Added [BindingTokenHash] VARBINARY(32) column to [dbo].[GP_UserSessions].';
    END

    IF COL_LENGTH(N'[dbo].[GP_UserSessions]', N'SessionGeneration') IS NULL
    BEGIN
        ALTER TABLE [dbo].[GP_UserSessions] ADD [SessionGeneration] NVARCHAR(64) NULL;
        EXEC sp_executesql N'UPDATE [dbo].[GP_UserSessions] SET [SessionGeneration] = CONVERT(NVARCHAR(64), NEWID()) WHERE [SessionGeneration] IS NULL;';
        EXEC sp_executesql N'ALTER TABLE [dbo].[GP_UserSessions] ALTER COLUMN [SessionGeneration] NVARCHAR(64) NOT NULL;';
        IF NOT EXISTS (
            SELECT 1 FROM sys.default_constraints dc
            JOIN sys.columns c ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
            WHERE dc.parent_object_id = OBJECT_ID(N'[dbo].[GP_UserSessions]') AND c.name = N'SessionGeneration'
        )
        BEGIN
            ALTER TABLE [dbo].[GP_UserSessions] ADD CONSTRAINT [DF_GP_UserSessions_SessionGeneration] DEFAULT (CONVERT(NVARCHAR(64), NEWID())) FOR [SessionGeneration];
        END
        PRINT 'Added [SessionGeneration] column to [dbo].[GP_UserSessions].';
    END
END
GO

-- 3. Create or rebuild required indexes
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'UQ_GP_UserSessions_TokenHash' AND object_id = OBJECT_ID(N'[dbo].[GP_UserSessions]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_UserSessions_TokenHash] 
    ON [dbo].[GP_UserSessions] ([SessionTokenHash]);
    PRINT 'Created index UQ_GP_UserSessions_TokenHash.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_UserSessions_LoginID_IsActive' AND object_id = OBJECT_ID(N'[dbo].[GP_UserSessions]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_UserSessions_LoginID_IsActive] 
    ON [dbo].[GP_UserSessions] ([LoginID], [IsActive]) 
    INCLUDE ([IdleExpiresDateUtc], [AbsoluteExpiresDateUtc], [SecurityStamp]);
    PRINT 'Created index IX_GP_UserSessions_LoginID_IsActive.';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'IX_GP_UserSessions_Active_Expiry' AND object_id = OBJECT_ID(N'[dbo].[GP_UserSessions]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_GP_UserSessions_Active_Expiry] 
    ON [dbo].[GP_UserSessions] ([IsActive], [IdleExpiresDateUtc], [AbsoluteExpiresDateUtc]);
    PRINT 'Created index IX_GP_UserSessions_Active_Expiry.';
END
GO

-- 4. Ensure [dbo].[GP_PasswordHistory] exists for password rotation tracking
IF OBJECT_ID(N'[dbo].[GP_PasswordHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_PasswordHistory] (
        [HistoryID]    BIGINT IDENTITY(1,1) NOT NULL,
        [LoginID]      NVARCHAR(50)         NOT NULL,
        [PasswordHash] NVARCHAR(500)        NOT NULL,
        [CreatedDate]  DATETIME             NOT NULL CONSTRAINT [DF_GP_PasswordHistory_CreatedDate] DEFAULT (GETDATE()),
        CONSTRAINT [PK_GP_PasswordHistory] PRIMARY KEY CLUSTERED ([HistoryID] ASC)
    );
    PRINT 'Created table [dbo].[GP_PasswordHistory].';
END
GO

PRINT '>>> Session table setup completed successfully.';
GO
