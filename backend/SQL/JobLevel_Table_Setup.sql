USE [GroupProject];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'[dbo].[GP_JobLevels]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_JobLevels]
    (
        [JobLevelID] INT NOT NULL CONSTRAINT [PK_GP_JobLevels] PRIMARY KEY,
        [JobLevelCode] NVARCHAR(20) NOT NULL,
        [JobLevelName] NVARCHAR(100) NOT NULL,
        [Description] NVARCHAR(500) NULL,
        [RankOrder] INT NOT NULL,
        [IsActive] BIT NOT NULL CONSTRAINT [DF_GP_JobLevels_IsActive] DEFAULT (1),
        [CreatedDate] DATETIME NOT NULL CONSTRAINT [DF_GP_JobLevels_CreatedDate] DEFAULT (GETDATE()),
        [CreatedBy] NVARCHAR(100) NULL,
        [UpdatedDate] DATETIME NULL,
        [UpdatedBy] NVARCHAR(100) NULL
    );
END;
GO

IF COL_LENGTH(N'[dbo].[GP_JobLevels]', N'UpdatedDate') IS NULL
    ALTER TABLE [dbo].[GP_JobLevels] ADD [UpdatedDate] DATETIME NULL;
GO

IF COL_LENGTH(N'[dbo].[GP_JobLevels]', N'UpdatedBy') IS NULL
    ALTER TABLE [dbo].[GP_JobLevels] ADD [UpdatedBy] NVARCHAR(100) NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'[dbo].[GP_JobLevels]') AND [name] = N'UQ_GP_JobLevels_Code')
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_JobLevels_Code] ON [dbo].[GP_JobLevels] ([JobLevelCode]);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE [object_id] = OBJECT_ID(N'[dbo].[GP_JobLevels]') AND [name] = N'UQ_GP_JobLevels_Name')
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_JobLevels_Name] ON [dbo].[GP_JobLevels] ([JobLevelName]);
GO

DECLARE @NextJobLevelID INT = ISNULL((SELECT MAX([JobLevelID]) + 1 FROM [dbo].[GP_JobLevels]), 1);

IF OBJECT_ID(N'[dbo].[Seq_GP_JobLevels]', N'SO') IS NULL
BEGIN
    DECLARE @CreateSequenceSql NVARCHAR(500) = N'CREATE SEQUENCE [dbo].[Seq_GP_JobLevels] AS INT START WITH '
        + CAST(@NextJobLevelID AS NVARCHAR(20)) + N' INCREMENT BY 1 MINVALUE 1 NO CYCLE CACHE 20;';
    EXEC sys.sp_executesql @CreateSequenceSql;
END
ELSE
BEGIN
    DECLARE @CurrentSequenceValue BIGINT = (SELECT TRY_CONVERT(BIGINT, [current_value]) FROM sys.sequences WHERE [object_id] = OBJECT_ID(N'[dbo].[Seq_GP_JobLevels]'));
    IF ISNULL(@CurrentSequenceValue, 0) < @NextJobLevelID - 1
    BEGIN
        DECLARE @RestartSequenceSql NVARCHAR(500) = N'ALTER SEQUENCE [dbo].[Seq_GP_JobLevels] RESTART WITH '
            + CAST(@NextJobLevelID AS NVARCHAR(20)) + N';';
        EXEC sys.sp_executesql @RestartSequenceSql;
    END;
END;
GO

IF OBJECT_ID(N'[dbo].[GP_AccessList]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_AccessList] WHERE [AccessID] = 4007)
    BEGIN
        INSERT INTO [dbo].[GP_AccessList] ([AccessID], [ModuleID], [ModuleName], [FunctionName], [NavigationURL], [MenuID], [DisplayOrder], [IsActive])
        VALUES (4007, 4, N'Human Resources', N'Job Level Management', N'/main/hr/job-levels', 4, 5, 1);
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_AccessList]
        SET [ModuleID] = 4, [ModuleName] = N'Human Resources', [FunctionName] = N'Job Level Management',
            [NavigationURL] = N'/main/hr/job-levels', [MenuID] = 4, [DisplayOrder] = 5, [IsActive] = 1
        WHERE [AccessID] = 4007;
    END;
END;
GO
