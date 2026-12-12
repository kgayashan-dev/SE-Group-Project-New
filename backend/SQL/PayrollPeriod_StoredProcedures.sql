-- ============================================================================
-- Script Name: PayrollPeriod_StoredProcedures.sql
-- Description: Authoritative stored procedures for Payroll Period Management.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Management (AccessID: 7003)
-- Procedures :
--   1. dbo.InsertOrUpdatePayrollPeriod
--   2. dbo.GetPayrollPeriodList
--   3. dbo.GetPayrollPeriodById
--   4. dbo.ChangePayrollPeriodStatus
--   5. dbo.SetPayrollPeriodActiveStatus
--   6. dbo.GetPayrollPeriodStatusHistory
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying PayrollPeriod_StoredProcedures.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.InsertOrUpdatePayrollPeriod
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdatePayrollPeriod]
    @Action          CHAR(1),                    -- 'I' (Insert) or 'U' (Update)
    @PayrollPeriodID INT              = NULL,    -- Required for 'U'
    @PeriodCode      NVARCHAR(50),
    @PeriodName      NVARCHAR(100),
    @PayrollYear     INT,
    @PayrollMonth    INT,
    @StartDate       DATE,
    @EndDate         DATE,
    @PaymentDate     DATE             = NULL,
    @Notes           NVARCHAR(500)    = NULL,
    @IsActive        BIT              = 1,
    @BSPUserID       NVARCHAR(100),
    @IPAddress       VARCHAR(50)      = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Normalize inputs
    SET @Action = UPPER(LTRIM(RTRIM(@Action)));
    SET @PeriodCode = UPPER(LTRIM(RTRIM(@PeriodCode)));
    SET @PeriodName = LTRIM(RTRIM(@PeriodName));
    SET @Notes = NULLIF(LTRIM(RTRIM(@Notes)), '');
    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');
    SET @IsActive = ISNULL(@IsActive, 1);

    -- 1. Validate Action
    IF @Action IS NULL OR (@Action <> 'I' AND @Action <> 'U')
    BEGIN
        THROW 58001, 'Invalid Action specified. Must be ''I'' (Insert) or ''U'' (Update).', 1;
    END

    -- 2. Validate User Context
    IF @BSPUserID IS NULL
    BEGIN
        THROW 58002, 'User context (BSPUserID) is required.', 1;
    END

    -- 3. Validate Period Code
    IF @PeriodCode IS NULL OR @PeriodCode = ''
    BEGIN
        THROW 58003, 'Period code is required.', 1;
    END

    -- 4. Validate Period Name
    IF @PeriodName IS NULL OR @PeriodName = ''
    BEGIN
        THROW 58004, 'Period name is required.', 1;
    END

    -- 5. Validate Year and Month
    IF @PayrollYear IS NULL OR @PayrollYear < 2000 OR @PayrollYear > 2100
    BEGIN
        THROW 58005, 'Valid Payroll Year between 2000 and 2100 is required.', 1;
    END

    IF @PayrollMonth IS NULL OR @PayrollMonth < 1 OR @PayrollMonth > 12
    BEGIN
        THROW 58006, 'Valid Payroll Month between 1 and 12 is required.', 1;
    END

    -- 6. Validate Dates
    IF @StartDate IS NULL
    BEGIN
        THROW 58007, 'StartDate is required.', 1;
    END

    IF @EndDate IS NULL
    BEGIN
        THROW 58008, 'EndDate is required.', 1;
    END

    IF @StartDate > @EndDate
    BEGIN
        THROW 58009, 'StartDate must be earlier than or equal to EndDate.', 1;
    END

    IF @PaymentDate IS NOT NULL AND @PaymentDate < @EndDate
    BEGIN
        THROW 58010, 'PaymentDate must not be earlier than EndDate.', 1;
    END

    -- 7. Unique PeriodCode Check
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_PayrollPeriods]
        WHERE [PeriodCode] = @PeriodCode
          AND (@Action = 'I' OR [PayrollPeriodID] <> @PayrollPeriodID)
    )
    BEGIN
        THROW 58011, 'A payroll period with this Period Code already exists.', 1;
    END

    -- 8. Unique Year/Month Combination Check
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_PayrollPeriods]
        WHERE [PayrollYear] = @PayrollYear
          AND [PayrollMonth] = @PayrollMonth
          AND (@Action = 'I' OR [PayrollPeriodID] <> @PayrollPeriodID)
    )
    BEGIN
        THROW 58012, 'A payroll period already exists for the specified Year and Month.', 1;
    END

    -- 9. Overlapping Date Range Check (for active periods)
    IF @IsActive = 1
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_PayrollPeriods]
            WHERE [IsActive] = 1
              AND (@Action = 'I' OR [PayrollPeriodID] <> @PayrollPeriodID)
              AND [StartDate] <= @EndDate
              AND [EndDate] >= @StartDate
        )
        BEGIN
            THROW 58013, 'The specified date range overlaps with an existing active payroll period.', 1;
        END
    END

    -- 10. Update-Specific Validations
    IF @Action = 'U'
    BEGIN
        IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
        BEGIN
            THROW 58014, 'Valid positive PayrollPeriodID is required for update.', 1;
        END

        DECLARE @CurrentStatus NVARCHAR(30);
        DECLARE @CurrentStartDate DATE;
        DECLARE @CurrentEndDate DATE;

        SELECT 
            @CurrentStatus = UPPER(ISNULL([Status], [PeriodStatus])),
            @CurrentStartDate = [StartDate],
            @CurrentEndDate = [EndDate]
        FROM [dbo].[GP_PayrollPeriods]
        WHERE [PayrollPeriodID] = @PayrollPeriodID;

        IF @CurrentStatus IS NULL
        BEGIN
            THROW 58014, 'Payroll period record not found.', 1;
        END

        IF @CurrentStatus = 'FINALIZED'
        BEGIN
            THROW 58015, 'Cannot edit a finalized payroll period. Finalized periods are immutable.', 1;
        END

        IF @CurrentStatus IN ('PROCESSING', 'REVIEWED')
        BEGIN
            THROW 58016, 'Cannot edit a payroll period that is currently in PROCESSING or REVIEWED status.', 1;
        END

        IF @CurrentStatus = 'OPEN'
        BEGIN
            IF @StartDate <> @CurrentStartDate OR @EndDate <> @CurrentEndDate
            BEGIN
                THROW 58017, 'Date boundaries (StartDate and EndDate) cannot be changed on an OPEN payroll period.', 1;
            END
        END
    END

    -- Execute Write Operation inside Transaction
    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @ResultID INT;
        DECLARE @AuditAction NVARCHAR(100);
        DECLARE @AuditNarration NVARCHAR(500);

        IF @Action = 'I'
        BEGIN
            INSERT INTO [dbo].[GP_PayrollPeriods] (
                [PeriodCode],
                [PeriodName],
                [PayrollYear],
                [PayrollMonth],
                [Year],
                [Month],
                [StartDate],
                [EndDate],
                [PaymentDate],
                [Status],
                [PeriodStatus],
                [Notes],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @PeriodCode,
                @PeriodName,
                @PayrollYear,
                @PayrollMonth,
                @PayrollYear,
                @PayrollMonth,
                @StartDate,
                @EndDate,
                @PaymentDate,
                'DRAFT',
                'DRAFT',
                @Notes,
                @IsActive,
                GETDATE(),
                @BSPUserID
            );

            SET @ResultID = SCOPE_IDENTITY();
            SET @AuditAction = 'INSERT';
            SET @AuditNarration = 'Created new payroll period: ' + @PeriodCode + ' (' + @PeriodName + ') for ' + CAST(@PayrollYear AS VARCHAR) + '/' + CAST(@PayrollMonth AS VARCHAR) + ' in DRAFT status.';

            -- Initial Status History entry
            INSERT INTO [dbo].[GP_PayrollPeriodStatusHistory] (
                [PayrollPeriodID],
                [FromStatus],
                [ToStatus],
                [TransitionDate],
                [TransitionBy],
                [Notes],
                [IPAddress]
            )
            VALUES (
                @ResultID,
                NULL,
                'DRAFT',
                GETDATE(),
                @BSPUserID,
                ISNULL(@Notes, 'Initial period creation'),
                @IPAddress
            );
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_PayrollPeriods]
            SET [PeriodCode]   = @PeriodCode,
                [PeriodName]   = @PeriodName,
                [PayrollYear]  = @PayrollYear,
                [PayrollMonth] = @PayrollMonth,
                [Year]         = @PayrollYear,
                [Month]        = @PayrollMonth,
                [StartDate]    = @StartDate,
                [EndDate]      = @EndDate,
                [PaymentDate]  = @PaymentDate,
                [Notes]        = @Notes,
                [IsActive]     = @IsActive,
                [UpdatedDate]  = GETDATE(),
                [UpdatedBy]    = @BSPUserID
            WHERE [PayrollPeriodID] = @PayrollPeriodID;

            SET @ResultID = @PayrollPeriodID;
            SET @AuditAction = 'UPDATE';
            SET @AuditNarration = 'Updated payroll period: ' + @PeriodCode + ' (ID: ' + CAST(@PayrollPeriodID AS VARCHAR) + ').';
        END

        -- Insert Audit Trail Entry
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @RecordIDStr NVARCHAR(100) = CAST(@ResultID AS NVARCHAR(100));
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_PayrollPeriods',
                @RecordId   = @RecordIDStr,
                @ActionType = @AuditAction,
                @Module     = N'Payroll',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        EXEC [dbo].[GetPayrollPeriodById] @PayrollPeriodID = @ResultID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.InsertOrUpdatePayrollPeriod';
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.GetPayrollPeriodList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollPeriodList]
    @SearchText    NVARCHAR(100) = NULL,
    @PayrollYear   INT           = NULL,
    @PayrollMonth  INT           = NULL,
    @StatusFilter  VARCHAR(30)   = 'ALL', -- 'ALL', 'DRAFT', 'OPEN', 'PROCESSING', 'REVIEWED', 'FINALIZED'
    @ActiveFilter  VARCHAR(10)   = 'ALL'  -- 'ALL', 'ACTIVE', 'INACTIVE'
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');
    SET @StatusFilter = ISNULL(NULLIF(UPPER(LTRIM(RTRIM(@StatusFilter))), ''), 'ALL');
    SET @ActiveFilter = ISNULL(NULLIF(UPPER(LTRIM(RTRIM(@ActiveFilter))), ''), 'ALL');

    SELECT
        p.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
        UPPER(ISNULL(p.[Status], p.[PeriodStatus])) AS [Status],
        p.[PeriodStatus],
        p.[Notes],
        p.[IsActive],
        p.[CreatedDate],
        p.[CreatedBy],
        p.[UpdatedDate],
        p.[UpdatedBy],
        p.[OpenedBy],
        p.[OpenedDate],
        p.[ProcessingStartedBy],
        p.[ProcessingStartedDate],
        p.[ReviewedBy],
        p.[ReviewedDate],
        p.[FinalizedBy],
        p.[FinalizedDate]
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE 
        (@PayrollYear IS NULL OR p.[PayrollYear] = @PayrollYear)
        AND (@PayrollMonth IS NULL OR p.[PayrollMonth] = @PayrollMonth)
        AND (
            @SearchText IS NULL
            OR p.[PeriodCode] LIKE '%' + @SearchText + '%'
            OR p.[PeriodName] LIKE '%' + @SearchText + '%'
            OR p.[Notes] LIKE '%' + @SearchText + '%'
        )
        AND (
            @StatusFilter = 'ALL'
            OR UPPER(ISNULL(p.[Status], p.[PeriodStatus])) = @StatusFilter
        )
        AND (
            @ActiveFilter = 'ALL'
            OR (@ActiveFilter = 'ACTIVE' AND p.[IsActive] = 1)
            OR (@ActiveFilter = 'INACTIVE' AND p.[IsActive] = 0)
        )
    ORDER BY 
        p.[PayrollYear] DESC,
        p.[PayrollMonth] DESC,
        p.[StartDate] DESC,
        p.[PayrollPeriodID] DESC;
END
GO
PRINT '  + Created procedure dbo.GetPayrollPeriodList';
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetPayrollPeriodById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollPeriodById]
    @PayrollPeriodID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
    BEGIN
        THROW 58014, 'Valid positive PayrollPeriodID is required.', 1;
    END

    SELECT TOP 1
        p.[PayrollPeriodID],
        p.[PeriodCode],
        p.[PeriodName],
        p.[PayrollYear],
        p.[PayrollMonth],
        p.[StartDate],
        p.[EndDate],
        p.[PaymentDate],
        UPPER(ISNULL(p.[Status], p.[PeriodStatus])) AS [Status],
        p.[PeriodStatus],
        p.[Notes],
        p.[IsActive],
        p.[CreatedDate],
        p.[CreatedBy],
        p.[UpdatedDate],
        p.[UpdatedBy],
        p.[OpenedBy],
        p.[OpenedDate],
        p.[ProcessingStartedBy],
        p.[ProcessingStartedDate],
        p.[ReviewedBy],
        p.[ReviewedDate],
        p.[FinalizedBy],
        p.[FinalizedDate]
    FROM [dbo].[GP_PayrollPeriods] p
    WHERE p.[PayrollPeriodID] = @PayrollPeriodID;
END
GO
PRINT '  + Created procedure dbo.GetPayrollPeriodById';
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.ChangePayrollPeriodStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ChangePayrollPeriodStatus]
    @PayrollPeriodID INT,
    @NewStatus       NVARCHAR(30),
    @Notes           NVARCHAR(500) = NULL,
    @BSPUserID       NVARCHAR(100),
    @IPAddress       VARCHAR(50)   = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @NewStatus = UPPER(LTRIM(RTRIM(@NewStatus)));
    SET @Notes = NULLIF(LTRIM(RTRIM(@Notes)), '');
    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
    BEGIN
        THROW 58014, 'Valid positive PayrollPeriodID is required.', 1;
    END

    IF @BSPUserID IS NULL
    BEGIN
        THROW 58002, 'User context (BSPUserID) is required.', 1;
    END

    IF @NewStatus IS NULL OR @NewStatus NOT IN ('DRAFT', 'OPEN', 'PROCESSING', 'REVIEWED', 'FINALIZED')
    BEGIN
        THROW 58018, 'Invalid target Status specified. Permitted states: DRAFT, OPEN, PROCESSING, REVIEWED, FINALIZED.', 1;
    END

    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @CurrentStatus NVARCHAR(30);
        DECLARE @IsActive BIT;
        DECLARE @PeriodCode NVARCHAR(50);

        SELECT 
            @CurrentStatus = UPPER(ISNULL([Status], [PeriodStatus])),
            @IsActive      = [IsActive],
            @PeriodCode    = [PeriodCode]
        FROM [dbo].[GP_PayrollPeriods] WITH (UPDLOCK, ROWLOCK)
        WHERE [PayrollPeriodID] = @PayrollPeriodID;

        IF @CurrentStatus IS NULL
        BEGIN
            THROW 58014, 'Payroll period record not found.', 1;
        END

        IF @CurrentStatus = 'FINALIZED'
        BEGIN
            THROW 58020, 'Finalized payroll periods are immutable and cannot be transitioned or modified.', 1;
        END

        -- Strict Lifecycle Transitions Validation:
        -- DRAFT -> OPEN -> PROCESSING -> REVIEWED -> FINALIZED
        IF @CurrentStatus = 'DRAFT'
        BEGIN
            IF @NewStatus <> 'OPEN'
            BEGIN
                THROW 58021, 'Invalid status transition. DRAFT payroll periods can only transition to OPEN.', 1;
            END

            IF @IsActive = 0
            BEGIN
                THROW 58019, 'Cannot open an inactive payroll period. Please activate the period first.', 1;
            END

            UPDATE [dbo].[GP_PayrollPeriods]
            SET [Status]       = 'OPEN',
                [PeriodStatus] = 'OPEN',
                [OpenedBy]     = @BSPUserID,
                [OpenedDate]   = GETDATE(),
                [UpdatedDate]  = GETDATE(),
                [UpdatedBy]    = @BSPUserID
            WHERE [PayrollPeriodID] = @PayrollPeriodID;
        END
        ELSE IF @CurrentStatus = 'OPEN'
        BEGIN
            IF @NewStatus <> 'PROCESSING'
            BEGIN
                THROW 58021, 'Invalid status transition. OPEN payroll periods can only transition to PROCESSING.', 1;
            END

            UPDATE [dbo].[GP_PayrollPeriods]
            SET [Status]                = 'PROCESSING',
                [PeriodStatus]          = 'PROCESSING',
                [ProcessingStartedBy]   = @BSPUserID,
                [ProcessingStartedDate] = GETDATE(),
                [UpdatedDate]           = GETDATE(),
                [UpdatedBy]             = @BSPUserID
            WHERE [PayrollPeriodID] = @PayrollPeriodID;
        END
        ELSE IF @CurrentStatus = 'PROCESSING'
        BEGIN
            IF @NewStatus <> 'REVIEWED'
            BEGIN
                THROW 58021, 'Invalid status transition. PROCESSING payroll periods can only transition to REVIEWED.', 1;
            END

            UPDATE [dbo].[GP_PayrollPeriods]
            SET [Status]        = 'REVIEWED',
                [PeriodStatus]  = 'REVIEWED',
                [ReviewedBy]    = @BSPUserID,
                [ReviewedDate]  = GETDATE(),
                [UpdatedDate]   = GETDATE(),
                [UpdatedBy]     = @BSPUserID
            WHERE [PayrollPeriodID] = @PayrollPeriodID;
        END
        ELSE IF @CurrentStatus = 'REVIEWED'
        BEGIN
            IF @NewStatus <> 'FINALIZED'
            BEGIN
                THROW 58021, 'Invalid status transition. REVIEWED payroll periods can only transition to FINALIZED.', 1;
            END

            UPDATE [dbo].[GP_PayrollPeriods]
            SET [Status]        = 'FINALIZED',
                [PeriodStatus]  = 'FINALIZED',
                [FinalizedBy]   = @BSPUserID,
                [FinalizedDate] = GETDATE(),
                [ApprovedBy]    = @BSPUserID,
                [ApprovedDate]  = GETDATE(),
                [UpdatedDate]   = GETDATE(),
                [UpdatedBy]     = @BSPUserID
            WHERE [PayrollPeriodID] = @PayrollPeriodID;
        END
        ELSE
        BEGIN
            THROW 58021, 'Invalid status transition requested.', 1;
        END

        -- Record History
        INSERT INTO [dbo].[GP_PayrollPeriodStatusHistory] (
            [PayrollPeriodID],
            [FromStatus],
            [ToStatus],
            [TransitionDate],
            [TransitionBy],
            [Notes],
            [IPAddress]
        )
        VALUES (
            @PayrollPeriodID,
            @CurrentStatus,
            @NewStatus,
            GETDATE(),
            @BSPUserID,
            @Notes,
            @IPAddress
        );

        -- Audit Trail
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @RecordIDStr NVARCHAR(100) = CAST(@PayrollPeriodID AS NVARCHAR(100));
            DECLARE @Narration NVARCHAR(500) = 'Payroll period ' + @PeriodCode + ' transitioned from ' + @CurrentStatus + ' to ' + @NewStatus + '.' + ISNULL(' Notes: ' + @Notes, '');
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_PayrollPeriods',
                @RecordId   = @RecordIDStr,
                @ActionType = 'STATUS_CHANGE',
                @Module     = N'Payroll',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        EXEC [dbo].[GetPayrollPeriodById] @PayrollPeriodID = @PayrollPeriodID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.ChangePayrollPeriodStatus';
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.SetPayrollPeriodActiveStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SetPayrollPeriodActiveStatus]
    @PayrollPeriodID INT,
    @IsActive        BIT,
    @Notes           NVARCHAR(500) = NULL,
    @BSPUserID       NVARCHAR(100),
    @IPAddress       VARCHAR(50)   = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @Notes = NULLIF(LTRIM(RTRIM(@Notes)), '');
    SET @BSPUserID = NULLIF(LTRIM(RTRIM(@BSPUserID)), '');

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
    BEGIN
        THROW 58014, 'Valid positive PayrollPeriodID is required.', 1;
    END

    IF @IsActive IS NULL
    BEGIN
        THROW 58024, 'Active status flag (IsActive) is required.', 1;
    END

    IF @BSPUserID IS NULL
    BEGIN
        THROW 58002, 'User context (BSPUserID) is required.', 1;
    END

    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @CurrentStatus NVARCHAR(30);
        DECLARE @CurrentActive BIT;
        DECLARE @StartDate DATE;
        DECLARE @EndDate DATE;
        DECLARE @PeriodCode NVARCHAR(50);

        SELECT 
            @CurrentStatus = UPPER(ISNULL([Status], [PeriodStatus])),
            @CurrentActive = [IsActive],
            @StartDate     = [StartDate],
            @EndDate       = [EndDate],
            @PeriodCode    = [PeriodCode]
        FROM [dbo].[GP_PayrollPeriods] WITH (UPDLOCK, ROWLOCK)
        WHERE [PayrollPeriodID] = @PayrollPeriodID;

        IF @CurrentStatus IS NULL
        BEGIN
            THROW 58014, 'Payroll period record not found.', 1;
        END

        IF @CurrentStatus = 'FINALIZED'
        BEGIN
            THROW 58022, 'Finalized payroll periods cannot be deactivated or have their active status changed.', 1;
        END

        IF @CurrentStatus <> 'DRAFT'
        BEGIN
            THROW 58023, 'Only DRAFT payroll periods can be activated or deactivated.', 1;
        END

        -- If reactivating, ensure it doesn't overlap with another active period
        IF @IsActive = 1 AND @CurrentActive = 0
        BEGIN
            IF EXISTS (
                SELECT 1 FROM [dbo].[GP_PayrollPeriods]
                WHERE [IsActive] = 1
                  AND [PayrollPeriodID] <> @PayrollPeriodID
                  AND [StartDate] <= @EndDate
                  AND [EndDate] >= @StartDate
            )
            BEGIN
                THROW 58013, 'Cannot activate payroll period: Date range overlaps with an existing active payroll period.', 1;
            END
        END

        UPDATE [dbo].[GP_PayrollPeriods]
        SET [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [PayrollPeriodID] = @PayrollPeriodID;

        -- Audit Trail
        IF OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P') IS NOT NULL
        BEGIN
            DECLARE @RecordIDStr NVARCHAR(100) = CAST(@PayrollPeriodID AS NVARCHAR(100));
            DECLARE @Narration NVARCHAR(500) = 'Payroll period ' + @PeriodCode + ' active status changed to ' + CASE WHEN @IsActive = 1 THEN 'Active' ELSE 'Inactive' END + '.' + ISNULL(' Notes: ' + @Notes, '');
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_PayrollPeriods',
                @RecordId   = @RecordIDStr,
                @ActionType = 'STATUS_CHANGE',
                @Module     = N'Payroll',
                @Narration  = @Narration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;
        END

        COMMIT TRANSACTION;

        EXEC [dbo].[GetPayrollPeriodById] @PayrollPeriodID = @PayrollPeriodID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure dbo.SetPayrollPeriodActiveStatus';
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.GetPayrollPeriodStatusHistory
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollPeriodStatusHistory]
    @PayrollPeriodID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @PayrollPeriodID IS NULL OR @PayrollPeriodID <= 0
    BEGIN
        THROW 58014, 'Valid positive PayrollPeriodID is required.', 1;
    END

    SELECT
        h.[HistoryID],
        h.[PayrollPeriodID],
        h.[FromStatus],
        h.[ToStatus],
        h.[TransitionDate],
        h.[TransitionBy],
        h.[Notes],
        h.[IPAddress]
    FROM [dbo].[GP_PayrollPeriodStatusHistory] h
    WHERE h.[PayrollPeriodID] = @PayrollPeriodID
    ORDER BY h.[TransitionDate] DESC, h.[HistoryID] DESC;
END
GO
PRINT '  + Created procedure dbo.GetPayrollPeriodStatusHistory';
GO

PRINT '==================================================================';
PRINT 'PayrollPeriod_StoredProcedures.sql execution completed.';
PRINT '==================================================================';
GO
