USE [GroupProject];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[GetActiveJobLevelLookup]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [JobLevelID], [JobLevelCode], [JobLevelName], [Description], [RankOrder], [IsActive]
    FROM [dbo].[GP_JobLevels]
    WHERE [IsActive] = 1
    ORDER BY [RankOrder] ASC, [JobLevelName] ASC, [JobLevelID] ASC;
END;
GO

CREATE OR ALTER PROCEDURE [dbo].[GetJobLevelList]
    @SearchText NVARCHAR(100) = NULL,
    @IsActive BIT = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), N'');
    SET @PageNumber = CASE WHEN ISNULL(@PageNumber, 0) < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN ISNULL(@PageSize, 0) < 1 THEN 20 WHEN @PageSize > 100 THEN 100 ELSE @PageSize END;

    ;WITH [Filtered] AS
    (
        SELECT jl.[JobLevelID], jl.[JobLevelCode], jl.[JobLevelName], jl.[Description], jl.[RankOrder], jl.[IsActive],
               jl.[CreatedDate], jl.[CreatedBy], jl.[UpdatedDate], jl.[UpdatedBy],
               ISNULL(dc.[AssignedDesignationCount], 0) AS [AssignedDesignationCount]
        FROM [dbo].[GP_JobLevels] jl
        OUTER APPLY
        (
            SELECT COUNT_BIG(1) AS [AssignedDesignationCount]
            FROM [dbo].[GP_Designations] d
            WHERE d.[JobLevelID] = jl.[JobLevelID] AND d.[IsActive] = 1
        ) dc
        WHERE (@IsActive IS NULL OR jl.[IsActive] = @IsActive)
          AND (@SearchText IS NULL OR jl.[JobLevelCode] LIKE N'%' + @SearchText + N'%'
               OR jl.[JobLevelName] LIKE N'%' + @SearchText + N'%'
               OR jl.[Description] LIKE N'%' + @SearchText + N'%')
    )
    SELECT [JobLevelID], [JobLevelCode], [JobLevelName], [Description], [RankOrder], [IsActive],
           [CreatedDate], [CreatedBy], [UpdatedDate], [UpdatedBy],
           CONVERT(INT, [AssignedDesignationCount]) AS [AssignedDesignationCount],
           COUNT(1) OVER () AS [TotalRecords],
           CONVERT(INT, CEILING(COUNT(1) OVER () * 1.0 / @PageSize)) AS [TotalPages],
           @PageNumber AS [PageNumber], @PageSize AS [PageSize]
    FROM [Filtered]
    ORDER BY [RankOrder] ASC, [JobLevelName] ASC, [JobLevelID] ASC
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE [dbo].[GetJobLevelByID]
    @JobLevelID INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT jl.[JobLevelID], jl.[JobLevelCode], jl.[JobLevelName], jl.[Description], jl.[RankOrder], jl.[IsActive],
           jl.[CreatedDate], jl.[CreatedBy], jl.[UpdatedDate], jl.[UpdatedBy],
           CONVERT(INT, ISNULL(dc.[AssignedDesignationCount], 0)) AS [AssignedDesignationCount]
    FROM [dbo].[GP_JobLevels] jl
    OUTER APPLY
    (
        SELECT COUNT_BIG(1) AS [AssignedDesignationCount]
        FROM [dbo].[GP_Designations] d
        WHERE d.[JobLevelID] = jl.[JobLevelID] AND d.[IsActive] = 1
    ) dc
    WHERE jl.[JobLevelID] = @JobLevelID;
END;
GO

CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateJobLevel]
    @Action CHAR(1),
    @JobLevelID INT = NULL,
    @JobLevelCode NVARCHAR(20),
    @JobLevelName NVARCHAR(100),
    @Description NVARCHAR(500) = NULL,
    @RankOrder INT,
    @IsActive BIT = 1,
    @BSPUserID NVARCHAR(100),
    @IPAddress VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @Action = UPPER(LTRIM(RTRIM(@Action)));
    SET @JobLevelCode = UPPER(LTRIM(RTRIM(ISNULL(@JobLevelCode, N''))));
    SET @JobLevelName = LTRIM(RTRIM(ISNULL(@JobLevelName, N'')));
    SET @Description = NULLIF(LTRIM(RTRIM(@Description)), N'');
    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), N'');

    IF @Action NOT IN ('I', 'U') THROW 56501, 'Action must be I or U.', 1;
    IF @JobLevelCode = N'' THROW 56502, 'Job level code is required.', 1;
    IF LEN(@JobLevelCode) > 20 THROW 56503, 'Job level code cannot exceed 20 characters.', 1;
    IF @JobLevelName = N'' THROW 56504, 'Job level name is required.', 1;
    IF LEN(@JobLevelName) > 100 THROW 56505, 'Job level name cannot exceed 100 characters.', 1;
    IF LEN(ISNULL(@Description, N'')) > 500 THROW 56506, 'Description cannot exceed 500 characters.', 1;
    IF ISNULL(@RankOrder, 0) <= 0 THROW 56507, 'Rank order must be greater than zero.', 1;
    IF @BSPUserID IS NULL THROW 56508, 'Authenticated user context is required.', 1;
    IF @Action = 'U' AND ISNULL(@JobLevelID, 0) <= 0 THROW 56509, 'A valid Job Level is required for update.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;
        IF @Action = 'U' AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_JobLevels] WITH (UPDLOCK, HOLDLOCK) WHERE [JobLevelID] = @JobLevelID)
            THROW 56510, 'The selected job level no longer exists.', 1;
        IF EXISTS (SELECT 1 FROM [dbo].[GP_JobLevels] WITH (UPDLOCK, HOLDLOCK) WHERE UPPER([JobLevelCode]) = UPPER(@JobLevelCode) AND (@Action = 'I' OR [JobLevelID] <> @JobLevelID))
            THROW 56511, 'Job level code already exists.', 1;
        IF EXISTS (SELECT 1 FROM [dbo].[GP_JobLevels] WITH (UPDLOCK, HOLDLOCK) WHERE UPPER([JobLevelName]) = UPPER(@JobLevelName) AND (@Action = 'I' OR [JobLevelID] <> @JobLevelID))
            THROW 56512, 'Job level name already exists.', 1;

        DECLARE @AuditNarration NVARCHAR(MAX);
        IF @Action = 'I'
        BEGIN
            SET @JobLevelID = NEXT VALUE FOR [dbo].[Seq_GP_JobLevels];
            INSERT INTO [dbo].[GP_JobLevels] ([JobLevelID], [JobLevelCode], [JobLevelName], [Description], [RankOrder], [IsActive], [CreatedDate], [CreatedBy])
            VALUES (@JobLevelID, @JobLevelCode, @JobLevelName, @Description, @RankOrder, ISNULL(@IsActive, 1), GETDATE(), @BSPUserID);
            SET @AuditNarration = N'Created job level ' + @JobLevelCode + N' – ' + @JobLevelName + N'.';
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_JobLevels]
            SET [JobLevelCode] = @JobLevelCode, [JobLevelName] = @JobLevelName, [Description] = @Description,
                [RankOrder] = @RankOrder, [IsActive] = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate] = GETDATE(), [UpdatedBy] = @BSPUserID
            WHERE [JobLevelID] = @JobLevelID;
            SET @AuditNarration = N'Updated job level ' + @JobLevelCode + N' – ' + @JobLevelName + N'.';
        END;

        EXEC [dbo].[usp_InsertAuditTrail] @TableName = N'GP_JobLevels', @RecordId = @JobLevelID,
            @ActionType = @Action, @Module = N'Human Resources', @Narration = @AuditNarration,
            @UserId = @BSPUserID, @IPAddress = @IPAddress;
        COMMIT TRANSACTION;
        SELECT @JobLevelID AS [JobLevelID], @Action AS [Action];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE [dbo].[UpdateJobLevelStatus]
    @JobLevelID INT,
    @IsActive BIT,
    @BSPUserID NVARCHAR(100),
    @IPAddress VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), N'');
    IF ISNULL(@JobLevelID, 0) <= 0 THROW 56520, 'A valid Job Level is required.', 1;
    IF @BSPUserID IS NULL THROW 56521, 'Authenticated user context is required.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Code NVARCHAR(20), @Name NVARCHAR(100);
        SELECT @Code = [JobLevelCode], @Name = [JobLevelName]
        FROM [dbo].[GP_JobLevels] WITH (UPDLOCK, HOLDLOCK) WHERE [JobLevelID] = @JobLevelID;
        IF @Code IS NULL THROW 56522, 'The selected job level no longer exists.', 1;
        IF @IsActive = 0 AND EXISTS (SELECT 1 FROM [dbo].[GP_Designations] WHERE [JobLevelID] = @JobLevelID AND [IsActive] = 1)
            THROW 56523, 'This job level cannot be deactivated because it is assigned to active designations.', 1;

        UPDATE [dbo].[GP_JobLevels]
        SET [IsActive] = @IsActive, [UpdatedDate] = GETDATE(), [UpdatedBy] = @BSPUserID
        WHERE [JobLevelID] = @JobLevelID;

        DECLARE @StatusText NVARCHAR(20) = CASE WHEN @IsActive = 1 THEN N'activated' ELSE N'deactivated' END;
        DECLARE @AuditNarration NVARCHAR(MAX) = N'Job level ' + @Code + N' – ' + @Name + N' was ' + @StatusText + N'.';
        EXEC [dbo].[usp_InsertAuditTrail] @TableName = N'GP_JobLevels', @RecordId = @JobLevelID,
            @ActionType = 'UPDATE', @Module = N'Human Resources', @Narration = @AuditNarration,
            @UserId = @BSPUserID, @IPAddress = @IPAddress;
        COMMIT TRANSACTION;
        SELECT @JobLevelID AS [JobLevelID], @IsActive AS [IsActive];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO
