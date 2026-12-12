-- ============================================================================
-- GroupProject Database - Leave Type Stored Procedures
-- Script: backend/SQL/LeaveType_StoredProcedures.sql
-- Description: Stored procedures for Leave Type Management with Carry-Forward support
-- Procedures:
--   1. [dbo].[InsertOrUpdateLeaveType]
--   2. [dbo].[GetLeaveTypeList]
--   3. [dbo].[GetLeaveTypeById]
--   4. [dbo].[GetActiveLeaveTypeLookup]
--   5. [dbo].[UpdateLeaveTypeStatus]
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Leave Type Management Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateLeaveType]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Validates unique codes, default days, carry forward rules, and logs audit trail.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateLeaveType]
(
    @Action             CHAR(1),           -- 'I' = Insert, 'U' = Update
    @LeaveTypeID        INT            = NULL,
    @LeaveTypeCode      NVARCHAR(100),
    @LeaveTypeName      NVARCHAR(300),
    @DefaultDays        DECIMAL(10,2)  = 0.00,
    @IsPaid             BIT            = 1,
    @RequiresDocument   BIT            = 0,
    @AllowHalfDay       BIT            = 1,
    @AllowCarryForward  BIT            = 0,
    @CarryForwardDays   DECIMAL(10,2)  = 0.00,
    @Description        NVARCHAR(1000) = NULL,
    @IsActive           BIT            = 1,
    @BSPUserID          NVARCHAR(100)  = NULL,
    @IPAddress          VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean and trim inputs
    SET @Action            = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @LeaveTypeCode      = UPPER(LTRIM(RTRIM(ISNULL(@LeaveTypeCode, ''))));
    SET @LeaveTypeName      = LTRIM(RTRIM(ISNULL(@LeaveTypeName, '')));
    SET @Description       = NULLIF(LTRIM(RTRIM(ISNULL(@Description, ''))), '');
    SET @BSPUserID         = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress         = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');
    SET @DefaultDays       = ISNULL(@DefaultDays, 0.00);
    SET @CarryForwardDays  = ISNULL(@CarryForwardDays, 0.00);
    SET @IsPaid            = ISNULL(@IsPaid, 1);
    SET @RequiresDocument  = ISNULL(@RequiresDocument, 0);
    SET @AllowHalfDay      = ISNULL(@AllowHalfDay, 1);
    SET @AllowCarryForward = ISNULL(@AllowCarryForward, 0);

    -- Auto-adjust carry forward flag if days > 0
    IF @CarryForwardDays > 0.00
    BEGIN
        SET @AllowCarryForward = 1;
    END
    ELSE IF @AllowCarryForward = 0
    BEGIN
        SET @CarryForwardDays = 0.00;
    END

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 50001, 'Invalid Action. Use I for insert or U for update.', 1;
    END

    IF LEN(@LeaveTypeCode) = 0
    BEGIN
        THROW 50002, 'Leave Type Code is required.', 1;
    END

    IF LEN(@LeaveTypeCode) > 100
    BEGIN
        THROW 50003, 'Leave Type Code cannot exceed 100 characters.', 1;
    END

    IF LEN(@LeaveTypeName) = 0
    BEGIN
        THROW 50004, 'Leave Type Name is required.', 1;
    END

    IF LEN(@LeaveTypeName) > 300
    BEGIN
        THROW 50005, 'Leave Type Name cannot exceed 300 characters.', 1;
    END

    IF @DefaultDays < 0.00
    BEGIN
        THROW 50006, 'Default annual allocation cannot be negative.', 1;
    END

    IF @CarryForwardDays < 0.00
    BEGIN
        THROW 50007, 'Carry forward days cannot be negative.', 1;
    END

    IF @AllowCarryForward = 1 AND @CarryForwardDays > @DefaultDays AND @DefaultDays > 0.00
    BEGIN
        THROW 50008, 'Maximum carry forward days cannot exceed the default annual allocation.', 1;
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Reject duplicate active leave type code
        IF EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeCode] = @LeaveTypeCode AND [IsActive] = 1)
        BEGIN
            THROW 50010, 'Leave Type Code is already in use by an active leave type.', 1;
        END

        -- Reject duplicate active leave type name
        IF EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeName] = @LeaveTypeName AND [IsActive] = 1)
        BEGIN
            THROW 50011, 'A leave type with this name already exists.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_LeaveTypes]
            (
                [LeaveTypeCode],
                [LeaveTypeName],
                [DefaultDays],
                [IsPaid],
                [RequiresDocument],
                [AllowHalfDay],
                [AllowCarryForward],
                [CarryForwardDays],
                [Description],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @LeaveTypeCode,
                @LeaveTypeName,
                @DefaultDays,
                @IsPaid,
                @RequiresDocument,
                @AllowHalfDay,
                @AllowCarryForward,
                @CarryForwardDays,
                @Description,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @LeaveTypeID = SCOPE_IDENTITY();

            -- Audit: INSERT_LEAVETYPE
            SET @AuditNarration = N'Created leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N': ' + @LeaveTypeName + N' (' + @LeaveTypeCode + N', DefaultDays: ' + CAST(@DefaultDays AS NVARCHAR(10)) + N', Paid: ' + CASE WHEN @IsPaid = 1 THEN N'Yes' ELSE N'No' END + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveTypes',
                @RecordId   = @LeaveTypeID,
                @ActionType = 'INSERT_LEAVETYPE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @LeaveTypeID AS [LeaveTypeID],
                'Leave type created successfully.' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END

    -- ========================================================================
    -- ACTION: 'U' (UPDATE)
    -- ========================================================================
    IF @Action = 'U'
    BEGIN
        IF @LeaveTypeID IS NULL OR @LeaveTypeID <= 0
        BEGIN
            THROW 50012, 'Valid positive LeaveTypeID is required for update.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID)
        BEGIN
            THROW 50013, 'Leave type record not found.', 1;
        END

        -- Reject duplicate active code by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeCode] = @LeaveTypeCode
              AND [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50014, 'Leave Type Code is already in use by another active leave type.', 1;
        END

        -- Reject duplicate active name by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeName] = @LeaveTypeName
              AND [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50015, 'Leave Type Name is already in use by another active leave type.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_LeaveTypes]
            SET 
                [LeaveTypeCode]      = @LeaveTypeCode,
                [LeaveTypeName]      = @LeaveTypeName,
                [DefaultDays]        = @DefaultDays,
                [IsPaid]             = @IsPaid,
                [RequiresDocument]   = @RequiresDocument,
                [AllowHalfDay]       = @AllowHalfDay,
                [AllowCarryForward]  = @AllowCarryForward,
                [CarryForwardDays]   = @CarryForwardDays,
                [Description]        = @Description,
                [IsActive]           = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @BSPUserID
            WHERE [LeaveTypeID] = @LeaveTypeID;

            -- Audit: UPDATE_LEAVETYPE
            SET @AuditNarration = N'Updated leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N': ' + @LeaveTypeName + N' (' + @LeaveTypeCode + N', DefaultDays: ' + CAST(@DefaultDays AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_LeaveTypes',
                @RecordId   = @LeaveTypeID,
                @ActionType = 'UPDATE_LEAVETYPE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @LeaveTypeID AS [LeaveTypeID],
                'Leave type updated successfully.' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END
END
GO
PRINT 'Created stored procedure: [dbo].[InsertOrUpdateLeaveType]';
GO

-- ============================================================================
-- 2. [dbo].[GetLeaveTypeList]
-- Filterable leave type search query with balance usage statistics
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveTypeList]
(
    @LeaveTypeID   INT           = NULL,
    @LeaveTypeCode NVARCHAR(100) = NULL,
    @LeaveTypeName NVARCHAR(300) = NULL,
    @IsActive      BIT           = NULL,
    @SearchText    NVARCHAR(200) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @LeaveTypeCode = NULLIF(LTRIM(RTRIM(@LeaveTypeCode)), '');
    SET @LeaveTypeName = NULLIF(LTRIM(RTRIM(@LeaveTypeName)), '');
    SET @SearchText    = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT 
        lt.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[DefaultDays],
        lt.[IsPaid],
        lt.[RequiresDocument],
        lt.[AllowHalfDay],
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END) AS [AllowCarryForward],
        lt.[CarryForwardDays],
        lt.[Description],
        lt.[IsActive],
        ISNULL(bal.[AssignedBalanceCount], 0) AS [AssignedBalanceCount],
        lt.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN lt.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE lt.[CreatedBy] END, 'System') AS [CreatedBy],
        lt.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN lt.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE lt.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_LeaveTypes] lt
    LEFT JOIN (
        SELECT [LeaveTypeID], COUNT(1) AS [AssignedBalanceCount]
        FROM [dbo].[GP_EmployeeLeaveBalances]
        WHERE [IsActive] = 1
        GROUP BY [LeaveTypeID]
    ) bal ON bal.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON lt.[CreatedBy] = cu.[LoginID] OR lt.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON lt.[UpdatedBy] = uu.[LoginID] OR lt.[UpdatedBy] = uu.[UserName]
    WHERE 
        (@LeaveTypeID IS NULL OR lt.[LeaveTypeID] = @LeaveTypeID)
        AND (@LeaveTypeCode IS NULL OR lt.[LeaveTypeCode] LIKE '%' + @LeaveTypeCode + '%')
        AND (@LeaveTypeName IS NULL OR lt.[LeaveTypeName] LIKE '%' + @LeaveTypeName + '%')
        AND (@IsActive IS NULL OR lt.[IsActive] = @IsActive)
        AND (
            @SearchText IS NULL 
            OR lt.[LeaveTypeCode] LIKE '%' + @SearchText + '%'
            OR lt.[LeaveTypeName] LIKE '%' + @SearchText + '%'
            OR lt.[Description] LIKE '%' + @SearchText + '%'
        )
    ORDER BY 
        lt.[IsActive] DESC,
        lt.[LeaveTypeName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveTypeList]';
GO

-- ============================================================================
-- 3. [dbo].[GetLeaveTypeById]
-- Retrieves a single leave type by LeaveTypeID
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetLeaveTypeById]
(
    @LeaveTypeID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @LeaveTypeID IS NULL OR @LeaveTypeID < 0
    BEGIN
        THROW 50020, 'Valid LeaveTypeID is required.', 1;
    END

    SELECT 
        lt.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[DefaultDays],
        lt.[IsPaid],
        lt.[RequiresDocument],
        lt.[AllowHalfDay],
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END) AS [AllowCarryForward],
        lt.[CarryForwardDays],
        lt.[Description],
        lt.[IsActive],
        ISNULL(bal.[AssignedBalanceCount], 0) AS [AssignedBalanceCount],
        lt.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN lt.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE lt.[CreatedBy] END, 'System') AS [CreatedBy],
        lt.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN lt.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE lt.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_LeaveTypes] lt
    LEFT JOIN (
        SELECT [LeaveTypeID], COUNT(1) AS [AssignedBalanceCount]
        FROM [dbo].[GP_EmployeeLeaveBalances]
        WHERE [IsActive] = 1
        GROUP BY [LeaveTypeID]
    ) bal ON bal.[LeaveTypeID] = lt.[LeaveTypeID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON lt.[CreatedBy] = cu.[LoginID] OR lt.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON lt.[UpdatedBy] = uu.[LoginID] OR lt.[UpdatedBy] = uu.[UserName]
    WHERE lt.[LeaveTypeID] = @LeaveTypeID;
END
GO
PRINT 'Created stored procedure: [dbo].[GetLeaveTypeById]';
GO

-- ============================================================================
-- 4. [dbo].[GetActiveLeaveTypeLookup]
-- Fast dropdown lookup returning active leave types
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActiveLeaveTypeLookup]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        lt.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[DefaultDays],
        lt.[IsPaid],
        lt.[RequiresDocument],
        lt.[AllowHalfDay],
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END) AS [AllowCarryForward],
        lt.[CarryForwardDays],
        lt.[LeaveTypeName] + ISNULL(' (' + lt.[LeaveTypeCode] + ')', '') AS [DisplayName]
    FROM [dbo].[GP_LeaveTypes] lt
    WHERE lt.[IsActive] = 1
    ORDER BY lt.[LeaveTypeName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetActiveLeaveTypeLookup]';
GO

-- ============================================================================
-- 5. [dbo].[UpdateLeaveTypeStatus]
-- Toggles IsActive flag for a Leave Type with safety validations and audit logging
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateLeaveTypeStatus]
(
    @LeaveTypeID INT,
    @IsActive    BIT,
    @BSPUserID   NVARCHAR(100) = NULL,
    @IPAddress   VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @LeaveTypeID IS NULL OR @LeaveTypeID <= 0
    BEGIN
        THROW 50030, 'Valid positive LeaveTypeID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID)
    BEGIN
        THROW 50031, 'Leave type record not found.', 1;
    END

    DECLARE @CurrentCode NVARCHAR(100), @LeaveTypeName NVARCHAR(300);
    SELECT 
        @CurrentCode   = [LeaveTypeCode],
        @LeaveTypeName = [LeaveTypeName] 
    FROM [dbo].[GP_LeaveTypes] 
    WHERE [LeaveTypeID] = @LeaveTypeID;

    -- Prevent activation if another active record shares the same code or name
    IF @IsActive = 1
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
              AND UPPER(LTRIM(RTRIM([LeaveTypeCode]))) = UPPER(LTRIM(RTRIM(@CurrentCode)))
        )
        BEGIN
            THROW 50032, 'Cannot activate leave type: another active leave type with the same code already exists.', 1;
        END

        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_LeaveTypes]
            WHERE [LeaveTypeID] <> @LeaveTypeID
              AND [IsActive] = 1
              AND UPPER(LTRIM(RTRIM([LeaveTypeName]))) = UPPER(LTRIM(RTRIM(@LeaveTypeName)))
        )
        BEGIN
            THROW 50033, 'Cannot activate leave type: another active leave type with the same name already exists.', 1;
        END
    END

    -- Check if attempting deactivation when active balances with pending or unused days exist for current/future years
    IF @IsActive = 0
    BEGIN
        DECLARE @CurrentYear INT = YEAR(GETDATE());
        IF EXISTS (
            SELECT 1 
            FROM [dbo].[GP_EmployeeLeaveBalances]
            WHERE [LeaveTypeID] = @LeaveTypeID 
              AND [LeaveYear] >= @CurrentYear 
              AND [IsActive] = 1
              AND ([PendingDays] > 0 OR ([AllocatedDays] + [CarriedDays] + [AdjustedDays] - [UsedDays] - [PendingDays]) > 0)
        )
        BEGIN
            -- Informational/business rule: If active balances have remaining days, we allow deactivation of new allocations,
            -- but log a distinct audit warning note.
            PRINT 'Notice: Deactivating leave type with existing employee balances for active or upcoming years.';
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_LeaveTypes]
        SET 
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [LeaveTypeID] = @LeaveTypeID;

        DECLARE @ActionType VARCHAR(30) = CASE WHEN @IsActive = 1 THEN 'ACTIVATE_LEAVETYPE' ELSE 'DEACTIVATE_LEAVETYPE' END;
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = CASE WHEN @IsActive = 1 
            THEN N'Activated leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N' (' + @LeaveTypeName + N')'
            ELSE N'Deactivated leave type ' + CAST(@LeaveTypeID AS NVARCHAR(20)) + N' (' + @LeaveTypeName + N')'
        END;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_LeaveTypes',
            @RecordId   = @LeaveTypeID,
            @ActionType = @ActionType,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @LeaveTypeID AS [LeaveTypeID],
            CASE WHEN @IsActive = 1 THEN 'Leave type activated successfully.' ELSE 'Leave type deactivated successfully.' END AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[UpdateLeaveTypeStatus]';
GO

PRINT '>>> Leave Type Management Stored Procedures compiled successfully.';
GO
