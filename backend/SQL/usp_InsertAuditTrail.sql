-- ============================================================================
-- Procedure: [dbo].[usp_InsertAuditTrail]
-- Architecture: FINNECT-DIGITAL-CENTRAL COMPLIANT
-- Exact Match: 14 Columns in [dbo].[AuditTrail]
-- Safe: Handles transaction isolation and never fails host business logic
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Ensure Table [dbo].[AuditTrail] Exists (Exact 14 Columns)
IF OBJECT_ID(N'[dbo].[AuditTrail]', N'U') IS NULL
    BEGIN
        CREATE TABLE [dbo].[AuditTrail] (
        [AuditId]           BIGINT IDENTITY(1,1)    NOT NULL PRIMARY KEY,
        [TableName]         NVARCHAR(100)           NOT NULL,
        [RecordId]          NVARCHAR(100)           NOT NULL DEFAULT 'N/A',
        [ActionType]        VARCHAR(20)             NOT NULL,
        [OldValues]         NVARCHAR(MAX)           NULL,
        [NewValues]         NVARCHAR(MAX)           NULL,
        [AffectedColumns]   NVARCHAR(MAX)           NULL,
        [Module]            NVARCHAR(100)           NULL DEFAULT 'General',
        [Narration]         NVARCHAR(MAX)           NULL,
        [UserId]            NVARCHAR(100)           NULL,
        [UserRole]          NVARCHAR(50)            NULL,
        [IPAddress]         VARCHAR(50)             NULL,
        [UserAgent]         NVARCHAR(255)           NULL,
        [TimestampUtc]      DATETIME2(7)            NOT NULL DEFAULT SYSUTCDATETIME()
        );
        CREATE NONCLUSTERED INDEX IX_AuditTrail_Table ON [dbo].[AuditTrail]([TableName], [TimestampUtc] DESC);
        CREATE NONCLUSTERED INDEX IX_AuditTrail_User  ON [dbo].[AuditTrail]([UserId], [TimestampUtc] DESC);
        PRINT 'Created table: dbo.AuditTrail';
    END
GO

-- 2. Procedure: [dbo].[usp_InsertAuditTrail]
CREATE OR ALTER PROCEDURE [dbo].[usp_InsertAuditTrail]
(
    @TableName          NVARCHAR(100),
    @RecordId           NVARCHAR(100)       = 'N/A',
    @ActionType         VARCHAR(20)         = 'EXECUTE',
    @OldValues          NVARCHAR(MAX)       = NULL,
    @NewValues          NVARCHAR(MAX)       = NULL,
    @AffectedColumns    NVARCHAR(MAX)       = NULL,
    @Module             NVARCHAR(100)       = 'General',
    @Narration          NVARCHAR(MAX)       = NULL,
    @UserId             NVARCHAR(100)       = NULL,
    @UserRole           NVARCHAR(50)        = NULL,
    @IPAddress          VARCHAR(50)         = NULL,
    @UserAgent          NVARCHAR(255)       = NULL,
    @AuditId            BIGINT              = NULL OUTPUT,
    @ReturnRecord       BIT                 = 0,
    @Description        NVARCHAR(MAX)       = NULL  -- Backward compatibility alias for @Narration
)
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        -- Normalize parameter values
        SET @TableName  = LTRIM(RTRIM(ISNULL(@TableName, 'General')));
        SET @RecordId   = LTRIM(RTRIM(ISNULL(@RecordId, 'N/A')));
        SET @ActionType = UPPER(LTRIM(RTRIM(ISNULL(@ActionType, 'EXECUTE'))));
        SET @Narration  = ISNULL(@Narration, @Description);
        SET @Module     = ISNULL(@Module, 'General');

        -- Map shorthand actions
        IF @ActionType NOT IN ('INSERT', 'UPDATE', 'DELETE', 'VIEW', 'LOGIN', 'LOGOUT', 'EXECUTE', 'I', 'U', 'D')
            SET @ActionType = 'EXECUTE';

        SET @ActionType = CASE
            WHEN @ActionType = 'I' THEN 'INSERT'
            WHEN @ActionType = 'U' THEN 'UPDATE'
            WHEN @ActionType = 'D' THEN 'DELETE'
            ELSE @ActionType
        END;

        -- Insert audit record
        INSERT INTO [dbo].[AuditTrail] (
            [TableName],
            [RecordId],
            [ActionType],
            [OldValues],
            [NewValues],
            [AffectedColumns],
            [Module],
            [Narration],
            [UserId],
            [UserRole],
            [IPAddress],
            [UserAgent],
            [TimestampUtc]
        )
        VALUES (
            @TableName,
            @RecordId,
            @ActionType,
            @OldValues,
            @NewValues,
            @AffectedColumns,
            @Module,
            @Narration,
            @UserId,
            @UserRole,
            @IPAddress,
            @UserAgent,
            SYSUTCDATETIME()
        );

        SET @AuditId = SCOPE_IDENTITY();

        -- Return record if requested
        IF @ReturnRecord = 1
        BEGIN
            SELECT 
                [AuditId],
                [TableName],
                [RecordId],
                [ActionType],
                [OldValues],
                [NewValues],
                [AffectedColumns],
                [Module],
                [Narration],
                [UserId],
                [UserRole],
                [IPAddress],
                [UserAgent],
                [TimestampUtc]
            FROM [dbo].[AuditTrail]
            WHERE [AuditId] = @AuditId;
        END
    END TRY
    BEGIN CATCH
        -- Suppress audit logging errors to prevent failing the host transaction
    END CATCH
END
GO

-- 3. Legacy compatibility wrapper: [dbo].[InsertToAuditTrail]
CREATE OR ALTER PROCEDURE [dbo].[InsertToAuditTrail]
(
    @TableName      NVARCHAR(100),
    @RecordID       NVARCHAR(100)       = 'N/A',
    @ActionType     VARCHAR(20)         = 'EXECUTE',
    @Description    NVARCHAR(MAX)       = NULL,
    @UserID         NVARCHAR(100)       = NULL,
    @IPAddress      VARCHAR(50)         = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    EXEC [dbo].[usp_InsertAuditTrail]
        @TableName   = @TableName,
        @RecordId    = @RecordID,
        @ActionType  = @ActionType,
        @Narration   = @Description,
        @UserId      = @UserID,
        @IPAddress   = @IPAddress;
END
GO

PRINT '>>> usp_InsertAuditTrail and InsertToAuditTrail created successfully.';
GO
