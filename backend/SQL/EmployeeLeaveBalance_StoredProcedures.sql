-- ============================================================================
-- GroupProject Database - Employee Leave Balance Stored Procedures
-- Script: backend/SQL/EmployeeLeaveBalance_StoredProcedures.sql
-- Description: Stored procedures for Employee Leave Balance Management,
--              balance tracking, adjustments, and automated yearly initialization.
-- Procedures:
--   1. [dbo].[InsertOrUpdateEmployeeLeaveBalance]
--   2. [dbo].[InsertOrUpdateLeaveBalance] (Wrapper)
--   3. [dbo].[GetEmployeeLeaveBalanceList]
--   4. [dbo].[GetEmployeeLeaveBalanceById]
--   5. [dbo].[GetEmployeeLeaveBalancesByEmployee]
--   6. [dbo].[GetBalancesByEmployee] (Wrapper)
--   7. [dbo].[AdjustEmployeeLeaveBalance]
--   8. [dbo].[InitializeEmployeeLeaveBalances]
--   9. [dbo].[InitializeYearlyLeaveBalances] (Wrapper)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Employee Leave Balance Management Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateEmployeeLeaveBalance]
-- Handles manual balance allocation (@Action = 'I') and update (@Action = 'U')
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateEmployeeLeaveBalance]
(
    @Action         CHAR(1),           -- 'I' = Insert, 'U' = Update
    @LeaveBalanceID BIGINT         = NULL,
    @EmployeeID     INT,
    @LeaveTypeID    INT,
    @LeaveYear      INT,
    @AllocatedDays  DECIMAL(10,2)  = NULL,
    @CarriedDays    DECIMAL(10,2)  = 0.00,
    @AdjustedDays   DECIMAL(10,2)  = 0.00,
    @IsActive       BIT            = 1,
    @BSPUserID      NVARCHAR(100)  = NULL,
    @IPAddress      VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @Action       = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @CarriedDays  = ISNULL(@CarriedDays, 0.00);
    SET @AdjustedDays = ISNULL(@AdjustedDays, 0.00);
    SET @BSPUserID    = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress    = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    -- ------------------------------------------------------------------------
    -- Validation
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 50001, 'Invalid Action. Use I for insert or U for update.', 1;
    END

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 50002, 'Valid EmployeeID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        THROW 50003, 'Employee record not found.', 1;
    END

    IF @LeaveTypeID IS NULL OR @LeaveTypeID <= 0
    BEGIN
        THROW 50004, 'Valid LeaveTypeID is required.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID)
    BEGIN
        THROW 50005, 'Leave type record not found.', 1;
    END

    IF @LeaveYear IS NULL OR @LeaveYear < 2000 OR @LeaveYear > 2100
    BEGIN
        THROW 50006, 'Valid Leave Year between 2000 and 2100 is required.', 1;
    END

    -- Retrieve Leave Type rules and default allocation
    DECLARE @AllowCarryForward BIT;
    DECLARE @MaxCarryForwardDays DECIMAL(10,2);
    DECLARE @DefaultDays DECIMAL(10,2);
    DECLARE @LeaveTypeName NVARCHAR(300);

    SELECT 
        @AllowCarryForward   = ISNULL([AllowCarryForward], CASE WHEN [CarryForwardDays] > 0 THEN 1 ELSE 0 END),
        @MaxCarryForwardDays = ISNULL([CarryForwardDays], 0.00),
        @DefaultDays         = ISNULL([DefaultDays], 0.00),
        @LeaveTypeName       = [LeaveTypeName]
    FROM [dbo].[GP_LeaveTypes]
    WHERE [LeaveTypeID] = @LeaveTypeID;

    -- If allocated days was not supplied, use configured default allocation
    IF @AllocatedDays IS NULL
    BEGIN
        SET @AllocatedDays = @DefaultDays;
    END

    IF @AllocatedDays < 0.00
    BEGIN
        THROW 50007, 'Allocated days cannot be negative.', 1;
    END

    IF @CarriedDays < 0.00
    BEGIN
        THROW 50008, 'Carried forward days cannot be negative.', 1;
    END

    IF @CarriedDays > 0.00 AND @AllowCarryForward = 0
    BEGIN
        THROW 50009, 'This leave type does not permit carry-forward days.', 1;
    END

    IF @AllowCarryForward = 1 AND @MaxCarryForwardDays > 0.00 AND @CarriedDays > @MaxCarryForwardDays
    BEGIN
        THROW 50010, 'Carried days exceed the maximum allowable carry-forward limit for this leave type.', 1;
    END

    DECLARE @AuditNarration NVARCHAR(MAX);
    DECLARE @EmpCode NVARCHAR(100), @EmpName NVARCHAR(200);
    SELECT 
        @EmpCode = [EmployeeNumber], 
        @EmpName = ISNULL(NULLIF([DisplayName], ''), [FirstName] + ISNULL(' ' + [LastName], '')) 
    FROM [dbo].[GP_Employees] 
    WHERE [EmployeeID] = @EmployeeID;

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances] 
            WHERE [EmployeeID] = @EmployeeID 
              AND [LeaveTypeID] = @LeaveTypeID 
              AND [LeaveYear] = @LeaveYear
        )
        BEGIN
            THROW 50011, 'A leave balance record already exists for this employee, leave type, and year.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_EmployeeLeaveBalances]
            (
                [EmployeeID],
                [LeaveTypeID],
                [LeaveYear],
                [AllocatedDays],
                [CarriedDays],
                [UsedDays],
                [PendingDays],
                [AdjustedDays],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @EmployeeID,
                @LeaveTypeID,
                @LeaveYear,
                @AllocatedDays,
                @CarriedDays,
                0.00,
                0.00,
                @AdjustedDays,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @LeaveBalanceID = SCOPE_IDENTITY();

            -- Audit: INSERT_LEAVEBALANCE
            SET @AuditNarration = N'Created leave balance ' + CAST(@LeaveBalanceID AS NVARCHAR(20)) + N' for ' + @EmpName + N' (' + @EmpCode + N') - ' + @LeaveTypeName + N' for year ' + CAST(@LeaveYear AS NVARCHAR(10)) + N' (Allocated: ' + CAST(@AllocatedDays AS NVARCHAR(10)) + N', Carried: ' + CAST(@CarriedDays AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeLeaveBalances',
                @RecordId   = @LeaveBalanceID,
                @ActionType = 'INSERT_LEAVEBALANCE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @LeaveBalanceID AS [LeaveBalanceID],
                'Employee leave balance created successfully.' AS [Message];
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
        IF @LeaveBalanceID IS NULL OR @LeaveBalanceID <= 0
        BEGIN
            THROW 50012, 'Valid positive LeaveBalanceID is required for update.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances] WHERE [LeaveBalanceID] = @LeaveBalanceID)
        BEGIN
            THROW 50013, 'Leave balance record not found.', 1;
        END

        -- Reject duplicate record for another row
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances]
            WHERE [EmployeeID] = @EmployeeID
              AND [LeaveTypeID] = @LeaveTypeID
              AND [LeaveYear] = @LeaveYear
              AND [LeaveBalanceID] <> @LeaveBalanceID
        )
        BEGIN
            THROW 50014, 'Another balance record already exists for this employee, leave type, and year.', 1;
        END

        -- Check resulting balance does not cause negative remaining days with current used/pending days
        DECLARE @CurrentUsed DECIMAL(10,2), @CurrentPending DECIMAL(10,2);
        SELECT 
            @CurrentUsed = [UsedDays],
            @CurrentPending = [PendingDays]
        FROM [dbo].[GP_EmployeeLeaveBalances]
        WHERE [LeaveBalanceID] = @LeaveBalanceID;

        DECLARE @ProjectedRemaining DECIMAL(10,2) = (@AllocatedDays + @CarriedDays + @AdjustedDays) - @CurrentUsed - @CurrentPending;
        IF @ProjectedRemaining < 0.00
        BEGIN
            THROW 50015, 'Updated allocations would result in a negative remaining leave balance with current used/pending days.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_EmployeeLeaveBalances]
            SET 
                [EmployeeID]    = @EmployeeID,
                [LeaveTypeID]   = @LeaveTypeID,
                [LeaveYear]     = @LeaveYear,
                [AllocatedDays] = @AllocatedDays,
                [CarriedDays]   = @CarriedDays,
                [AdjustedDays]  = @AdjustedDays,
                [IsActive]      = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]   = GETDATE(),
                [UpdatedBy]     = @BSPUserID
            WHERE [LeaveBalanceID] = @LeaveBalanceID;

            -- Audit: UPDATE_LEAVEBALANCE
            SET @AuditNarration = N'Updated leave balance ' + CAST(@LeaveBalanceID AS NVARCHAR(20)) + N' for ' + @EmpName + N' (' + @EmpCode + N') - ' + @LeaveTypeName + N' for year ' + CAST(@LeaveYear AS NVARCHAR(10)) + N' (Allocated: ' + CAST(@AllocatedDays AS NVARCHAR(10)) + N', Carried: ' + CAST(@CarriedDays AS NVARCHAR(10)) + N', Adjusted: ' + CAST(@AdjustedDays AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_EmployeeLeaveBalances',
                @RecordId   = @LeaveBalanceID,
                @ActionType = 'UPDATE_LEAVEBALANCE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @LeaveBalanceID AS [LeaveBalanceID],
                'Employee leave balance updated successfully.' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END
END
GO
PRINT 'Created stored procedure: [dbo].[InsertOrUpdateEmployeeLeaveBalance]';
GO

-- ============================================================================
-- 2. [dbo].[InsertOrUpdateLeaveBalance] (Backward-compatible wrapper)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateLeaveBalance]
(
    @Action         CHAR(1),
    @LeaveBalanceID BIGINT         = NULL,
    @EmployeeID     INT,
    @LeaveTypeID    INT,
    @LeaveYear      INT,
    @AllocatedDays  DECIMAL(10,2)  = NULL,
    @CarriedDays    DECIMAL(10,2)  = 0.00,
    @AdjustedDays   DECIMAL(10,2)  = 0.00,
    @IsActive       BIT            = 1,
    @BSPUserID      NVARCHAR(100)  = NULL,
    @IPAddress      VARCHAR(50)    = NULL
)
AS
BEGIN
    EXEC [dbo].[InsertOrUpdateEmployeeLeaveBalance]
        @Action         = @Action,
        @LeaveBalanceID = @LeaveBalanceID,
        @EmployeeID     = @EmployeeID,
        @LeaveTypeID    = @LeaveTypeID,
        @LeaveYear      = @LeaveYear,
        @AllocatedDays  = @AllocatedDays,
        @CarriedDays    = @CarriedDays,
        @AdjustedDays   = @AdjustedDays,
        @IsActive       = @IsActive,
        @BSPUserID      = @BSPUserID,
        @IPAddress      = @IPAddress;
END
GO
PRINT 'Created stored procedure: [dbo].[InsertOrUpdateLeaveBalance] (Wrapper)';
GO

-- ============================================================================
-- 3. [dbo].[GetEmployeeLeaveBalanceList]
-- Retrieves list of balances with filtering and calculated remaining days
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLeaveBalanceList]
(
    @LeaveBalanceID BIGINT         = NULL,
    @EmployeeID     INT            = NULL,
    @DepartmentID   INT            = NULL,
    @LeaveTypeID    INT            = NULL,
    @LeaveYear      INT            = NULL,
    @IsActive       BIT            = NULL,
    @SearchText     NVARCHAR(100)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT 
        b.[LeaveBalanceID],
        b.[EmployeeID],
        emp.[EmployeeNumber] AS [EmployeeCode],
        emp.[EmployeeNumber],
        ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')) AS [EmployeeName],
        emp.[Email] AS [EmployeeEmail],
        emp.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        b.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        b.[LeaveYear],
        b.[AllocatedDays],
        b.[CarriedDays],
        b.[UsedDays],
        b.[PendingDays],
        b.[AdjustedDays],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays]) AS [TotalEntitlement],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays],
        b.[LastAdjustmentReason],
        b.[LastAdjustmentDate],
        b.[IsActive],
        b.[CreatedDate],
        b.[CreatedBy],
        b.[UpdatedDate],
        b.[UpdatedBy]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN [dbo].[GP_Employees] emp 
        ON emp.[EmployeeID] = b.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept 
        ON dept.[DepartmentID] = emp.[DepartmentID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt 
        ON lt.[LeaveTypeID] = b.[LeaveTypeID]
    WHERE 
        (@LeaveBalanceID IS NULL OR b.[LeaveBalanceID] = @LeaveBalanceID)
        AND (@EmployeeID IS NULL OR b.[EmployeeID] = @EmployeeID)
        AND (@DepartmentID IS NULL OR emp.[DepartmentID] = @DepartmentID)
        AND (@LeaveTypeID IS NULL OR b.[LeaveTypeID] = @LeaveTypeID)
        AND (@LeaveYear IS NULL OR b.[LeaveYear] = @LeaveYear)
        AND (@IsActive IS NULL OR b.[IsActive] = @IsActive)
        AND (
            @SearchText IS NULL 
            OR emp.[EmployeeNumber] LIKE '%' + @SearchText + '%'
            OR emp.[FirstName] LIKE '%' + @SearchText + '%'
            OR emp.[LastName] LIKE '%' + @SearchText + '%'
            OR emp.[DisplayName] LIKE '%' + @SearchText + '%'
            OR lt.[LeaveTypeName] LIKE '%' + @SearchText + '%'
            OR lt.[LeaveTypeCode] LIKE '%' + @SearchText + '%'
            OR dept.[DepartmentName] LIKE '%' + @SearchText + '%'
        )
    ORDER BY 
        b.[LeaveYear] DESC,
        emp.[EmployeeNumber] ASC,
        lt.[LeaveTypeName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeLeaveBalanceList]';
GO

-- ============================================================================
-- 4. [dbo].[GetEmployeeLeaveBalanceById]
-- Retrieves a single balance record with full contextual metadata
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLeaveBalanceById]
(
    @LeaveBalanceID BIGINT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @LeaveBalanceID IS NULL OR @LeaveBalanceID <= 0
    BEGIN
        THROW 50020, 'Valid positive LeaveBalanceID is required.', 1;
    END

    SELECT 
        b.[LeaveBalanceID],
        b.[EmployeeID],
        emp.[EmployeeNumber] AS [EmployeeCode],
        emp.[EmployeeNumber],
        ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')) AS [EmployeeName],
        emp.[Email] AS [EmployeeEmail],
        emp.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        b.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        b.[LeaveYear],
        b.[AllocatedDays],
        b.[CarriedDays],
        b.[UsedDays],
        b.[PendingDays],
        b.[AdjustedDays],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays]) AS [TotalEntitlement],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays],
        b.[LastAdjustmentReason],
        b.[LastAdjustmentDate],
        b.[IsActive],
        b.[CreatedDate],
        b.[CreatedBy],
        b.[UpdatedDate],
        b.[UpdatedBy]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN [dbo].[GP_Employees] emp 
        ON emp.[EmployeeID] = b.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] dept 
        ON dept.[DepartmentID] = emp.[DepartmentID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt 
        ON lt.[LeaveTypeID] = b.[LeaveTypeID]
    WHERE b.[LeaveBalanceID] = @LeaveBalanceID;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeLeaveBalanceById]';
GO

-- ============================================================================
-- 5. [dbo].[GetEmployeeLeaveBalancesByEmployee]
-- Retrieves active leave balances for a specific employee and year
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLeaveBalancesByEmployee]
(
    @EmployeeID INT,
    @LeaveYear  INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 50030, 'Valid EmployeeID is required.', 1;
    END

    IF @LeaveYear IS NULL OR @LeaveYear <= 0
    BEGIN
        SET @LeaveYear = YEAR(GETDATE());
    END

    SELECT 
        b.[LeaveBalanceID],
        b.[EmployeeID],
        emp.[EmployeeNumber] AS [EmployeeCode],
        emp.[EmployeeNumber],
        ISNULL(NULLIF(emp.[DisplayName], ''), emp.[FirstName] + ISNULL(' ' + emp.[LastName], '')) AS [EmployeeName],
        b.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        b.[LeaveYear],
        b.[AllocatedDays],
        b.[CarriedDays],
        b.[UsedDays],
        b.[PendingDays],
        b.[AdjustedDays],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays]) AS [TotalEntitlement],
        (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays],
        b.[LastAdjustmentReason],
        b.[LastAdjustmentDate],
        b.[IsActive]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    INNER JOIN [dbo].[GP_Employees] emp 
        ON emp.[EmployeeID] = b.[EmployeeID]
    INNER JOIN [dbo].[GP_LeaveTypes] lt 
        ON lt.[LeaveTypeID] = b.[LeaveTypeID]
    WHERE 
        b.[EmployeeID] = @EmployeeID
        AND b.[LeaveYear] = @LeaveYear
        AND b.[IsActive] = 1
    ORDER BY lt.[LeaveTypeName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeLeaveBalancesByEmployee]';
GO

-- ============================================================================
-- 6. [dbo].[GetBalancesByEmployee] (Backward-compatible wrapper)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetBalancesByEmployee]
(
    @EmployeeID INT,
    @LeaveYear  INT = NULL
)
AS
BEGIN
    EXEC [dbo].[GetEmployeeLeaveBalancesByEmployee]
        @EmployeeID = @EmployeeID,
        @LeaveYear  = @LeaveYear;
END
GO
PRINT 'Created stored procedure: [dbo].[GetBalancesByEmployee] (Wrapper)';
GO

-- ============================================================================
-- 7. [dbo].[AdjustEmployeeLeaveBalance]
-- Safely applies a manual delta adjustment (+ or -) with mandatory audit reason.
-- Records entry in dbo.GP_LeaveBalanceAdjustments and dbo.AuditTrail.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[AdjustEmployeeLeaveBalance]
(
    @LeaveBalanceID   BIGINT,
    @AdjustmentDays   DECIMAL(10,2),
    @AdjustmentReason NVARCHAR(500),
    @BSPUserID        NVARCHAR(100) = NULL,
    @IPAddress        VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @AdjustmentReason = LTRIM(RTRIM(ISNULL(@AdjustmentReason, '')));
    SET @BSPUserID        = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress        = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @LeaveBalanceID IS NULL OR @LeaveBalanceID <= 0
    BEGIN
        THROW 50040, 'Valid positive LeaveBalanceID is required.', 1;
    END

    IF @AdjustmentDays IS NULL OR @AdjustmentDays = 0.00
    BEGIN
        THROW 50041, 'Adjustment days must be a non-zero value.', 1;
    END

    IF LEN(@AdjustmentReason) = 0
    BEGIN
        THROW 50042, 'A valid reason for the balance adjustment is mandatory.', 1;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_EmployeeLeaveBalances] WHERE [LeaveBalanceID] = @LeaveBalanceID)
    BEGIN
        THROW 50043, 'Leave balance record not found.', 1;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Safe lock on target balance row during transaction
        DECLARE @EmployeeID INT, @LeaveTypeID INT, @LeaveYear INT;
        DECLARE @Allocated DECIMAL(10,2), @Carried DECIMAL(10,2), @CurrentAdjusted DECIMAL(10,2);
        DECLARE @Used DECIMAL(10,2), @Pending DECIMAL(10,2);

        SELECT 
            @EmployeeID      = [EmployeeID],
            @LeaveTypeID     = [LeaveTypeID],
            @LeaveYear       = [LeaveYear],
            @Allocated       = [AllocatedDays],
            @Carried         = [CarriedDays],
            @CurrentAdjusted = [AdjustedDays],
            @Used            = [UsedDays],
            @Pending         = [PendingDays]
        FROM [dbo].[GP_EmployeeLeaveBalances] WITH (UPDLOCK, ROWLOCK)
        WHERE [LeaveBalanceID] = @LeaveBalanceID;

        DECLARE @NewAdjusted DECIMAL(10,2) = @CurrentAdjusted + @AdjustmentDays;
        DECLARE @NewRemaining DECIMAL(10,2) = (@Allocated + @Carried + @NewAdjusted) - @Used - @Pending;

        IF @NewRemaining < 0.00
        BEGIN
            THROW 50044, 'This adjustment would result in a negative remaining leave balance. Action rejected.', 1;
        END

        DECLARE @EmpCode NVARCHAR(100), @EmpName NVARCHAR(200), @LeaveTypeName NVARCHAR(300);
        SELECT 
            @EmpCode = [EmployeeNumber], 
            @EmpName = ISNULL(NULLIF([DisplayName], ''), [FirstName] + ISNULL(' ' + [LastName], '')) 
        FROM [dbo].[GP_Employees] 
        WHERE [EmployeeID] = @EmployeeID;

        SELECT @LeaveTypeName = [LeaveTypeName] FROM [dbo].[GP_LeaveTypes] WHERE [LeaveTypeID] = @LeaveTypeID;

        -- Update main balance table
        UPDATE [dbo].[GP_EmployeeLeaveBalances]
        SET 
            [AdjustedDays]         = @NewAdjusted,
            [LastAdjustmentReason] = @AdjustmentReason,
            [LastAdjustmentDate]   = GETDATE(),
            [UpdatedDate]          = GETDATE(),
            [UpdatedBy]            = @BSPUserID
        WHERE [LeaveBalanceID] = @LeaveBalanceID;

        -- Insert history into dbo.GP_LeaveBalanceAdjustments if table exists
        IF OBJECT_ID(N'[dbo].[GP_LeaveBalanceAdjustments]', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[GP_LeaveBalanceAdjustments]
            (
                [LeaveBalanceID],
                [EmployeeID],
                [LeaveTypeID],
                [LeaveYear],
                [PreviousAdjustmentDays],
                [AdjustmentDays],
                [NewAdjustmentDays],
                [Reason],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @LeaveBalanceID,
                @EmployeeID,
                @LeaveTypeID,
                @LeaveYear,
                @CurrentAdjusted,
                @AdjustmentDays,
                @NewAdjusted,
                @AdjustmentReason,
                GETDATE(),
                @BSPUserID
            );
        END

        -- Audit: ADJUST_LEAVEBALANCE
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = N'Adjusted balance ' + CAST(@LeaveBalanceID AS NVARCHAR(20)) + N' for ' + @EmpName + N' (' + @EmpCode + N') - ' + @LeaveTypeName + N' (' + CAST(@LeaveYear AS NVARCHAR(10)) + N'): Delta ' + CASE WHEN @AdjustmentDays > 0 THEN N'+' ELSE N'' END + CAST(@AdjustmentDays AS NVARCHAR(10)) + N' days (Prev Adj: ' + CAST(@CurrentAdjusted AS NVARCHAR(10)) + N', New Adj: ' + CAST(@NewAdjusted AS NVARCHAR(10)) + N', New Remaining: ' + CAST(@NewRemaining AS NVARCHAR(10)) + N'). Reason: ' + @AdjustmentReason;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_EmployeeLeaveBalances',
            @RecordId   = @LeaveBalanceID,
            @ActionType = 'ADJUST_LEAVEBALANCE',
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @LeaveBalanceID AS [LeaveBalanceID],
            @NewAdjusted    AS [AdjustedDays],
            @NewRemaining   AS [RemainingDays],
            'Leave balance adjusted successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[AdjustEmployeeLeaveBalance]';
GO

-- ============================================================================
-- 8. [dbo].[InitializeEmployeeLeaveBalances]
-- Automated batch initialization of leave balances for active eligible employees.
-- Calculates allowable carry forward from previous year if permitted by leave type.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InitializeEmployeeLeaveBalances]
(
    @LeaveYear           INT,
    @DepartmentID        INT           = NULL,
    @EmployeeID          INT           = NULL,
    @ProcessCarryForward BIT           = 1,
    @BSPUserID           NVARCHAR(100) = NULL,
    @IPAddress           VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID           = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress           = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');
    SET @ProcessCarryForward = ISNULL(@ProcessCarryForward, 1);

    IF @LeaveYear IS NULL OR @LeaveYear < 2000 OR @LeaveYear > 2100
    BEGIN
        THROW 50050, 'Valid Leave Year between 2000 and 2100 is required.', 1;
    END

    DECLARE @PreviousYear INT = @LeaveYear - 1;
    DECLARE @CreatedCount INT = 0;
    DECLARE @SkippedCount INT = 0;

    -- Temporary table to hold candidates for insertion
    CREATE TABLE #Candidates
    (
        [EmployeeID]         INT,
        [LeaveTypeID]        INT,
        [DefaultDays]        DECIMAL(10,2),
        [AllowCarryForward]  BIT,
        [MaxCarryDays]       DECIMAL(10,2),
        [CarriedDays]        DECIMAL(10,2) NOT NULL DEFAULT 0.00
    );

    -- Find all active eligible employee + active leave type combinations
    INSERT INTO #Candidates ([EmployeeID], [LeaveTypeID], [DefaultDays], [AllowCarryForward], [MaxCarryDays], [CarriedDays])
    SELECT 
        e.[EmployeeID],
        lt.[LeaveTypeID],
        ISNULL(lt.[DefaultDays], 0.00),
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END),
        ISNULL(lt.[CarryForwardDays], 0.00),
        0.00
    FROM [dbo].[GP_Employees] e
    CROSS JOIN [dbo].[GP_LeaveTypes] lt
    WHERE e.[IsActive] = 1
      AND lt.[IsActive] = 1
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@EmployeeID IS NULL OR e.[EmployeeID] = @EmployeeID);

    -- Calculate Carry Forward from previous year if requested and permitted
    IF @ProcessCarryForward = 1
    BEGIN
        UPDATE c
        SET c.[CarriedDays] = CASE 
            WHEN prev.[RemainingDays] > c.[MaxCarryDays] THEN c.[MaxCarryDays] 
            ELSE prev.[RemainingDays] 
        END
        FROM #Candidates c
        INNER JOIN (
            SELECT 
                b.[EmployeeID],
                b.[LeaveTypeID],
                (b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays]) AS [RemainingDays]
            FROM [dbo].[GP_EmployeeLeaveBalances] b
            WHERE b.[LeaveYear] = @PreviousYear AND b.[IsActive] = 1
        ) prev ON prev.[EmployeeID] = c.[EmployeeID] AND prev.[LeaveTypeID] = c.[LeaveTypeID]
        WHERE c.[AllowCarryForward] = 1 
          AND c.[MaxCarryDays] > 0.00 
          AND prev.[RemainingDays] > 0.00;
    END

    -- Count records that already exist and will be skipped
    SELECT @SkippedCount = COUNT(1)
    FROM #Candidates c
    INNER JOIN [dbo].[GP_EmployeeLeaveBalances] b
        ON b.[EmployeeID] = c.[EmployeeID] 
       AND b.[LeaveTypeID] = c.[LeaveTypeID] 
       AND b.[LeaveYear] = @LeaveYear;

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO [dbo].[GP_EmployeeLeaveBalances]
        (
            [EmployeeID],
            [LeaveTypeID],
            [LeaveYear],
            [AllocatedDays],
            [CarriedDays],
            [UsedDays],
            [PendingDays],
            [AdjustedDays],
            [IsActive],
            [CreatedDate],
            [CreatedBy]
        )
        SELECT 
            c.[EmployeeID],
            c.[LeaveTypeID],
            @LeaveYear,
            c.[DefaultDays],
            c.[CarriedDays],
            0.00,
            0.00,
            0.00,
            1,
            GETDATE(),
            @BSPUserID
        FROM #Candidates c
        WHERE NOT EXISTS (
            SELECT 1 
            FROM [dbo].[GP_EmployeeLeaveBalances] b
            WHERE b.[EmployeeID] = c.[EmployeeID] 
              AND b.[LeaveTypeID] = c.[LeaveTypeID] 
              AND b.[LeaveYear] = @LeaveYear
        );

        SET @CreatedCount = @@ROWCOUNT;

        -- Audit: INITIALIZE_LEAVEBALANCES
        DECLARE @AuditNarration NVARCHAR(MAX);
        SET @AuditNarration = N'Initialized yearly leave balances for year ' + CAST(@LeaveYear AS NVARCHAR(10)) + N'. Created: ' + CAST(@CreatedCount AS NVARCHAR(10)) + N', Skipped: ' + CAST(@SkippedCount AS NVARCHAR(10)) + ISNULL(N' (Dept: ' + CAST(@DepartmentID AS NVARCHAR(10)) + N')', N' (All Departments)') + ISNULL(N' (Emp: ' + CAST(@EmployeeID AS NVARCHAR(10)) + N')', N'') + N' (CarryForward: ' + CASE WHEN @ProcessCarryForward = 1 THEN N'Yes' ELSE N'No' END + N')';

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_EmployeeLeaveBalances',
            @RecordId   = @LeaveYear,
            @ActionType = 'INITIALIZE_LEAVEBALANCES',
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        DROP TABLE #Candidates;

        SELECT 
            @LeaveYear      AS [LeaveYear],
            @CreatedCount   AS [CreatedCount],
            @CreatedCount   AS [RecordsCreated],
            @SkippedCount   AS [SkippedCount],
            @SkippedCount   AS [RecordsSkipped],
            0               AS [RecordsFailed],
            (@CreatedCount + @SkippedCount) AS [TotalProcessed],
            'Yearly leave balance initialization completed successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        IF OBJECT_ID(N'tempdb..#Candidates') IS NOT NULL DROP TABLE #Candidates;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[InitializeEmployeeLeaveBalances]';
GO

-- ============================================================================
-- 9. [dbo].[InitializeYearlyLeaveBalances] (Backward-compatible wrapper)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InitializeYearlyLeaveBalances]
(
    @LeaveYear           INT,
    @DepartmentID        INT           = NULL,
    @EmployeeID          INT           = NULL,
    @ProcessCarryForward BIT           = 1,
    @BSPUserID           NVARCHAR(100) = NULL,
    @IPAddress           VARCHAR(50)   = NULL
)
AS
BEGIN
    EXEC [dbo].[InitializeEmployeeLeaveBalances]
        @LeaveYear           = @LeaveYear,
        @DepartmentID        = @DepartmentID,
        @EmployeeID          = @EmployeeID,
        @ProcessCarryForward = @ProcessCarryForward,
        @BSPUserID           = @BSPUserID,
        @IPAddress           = @IPAddress;
END
GO
PRINT 'Created stored procedure: [dbo].[InitializeYearlyLeaveBalances] (Wrapper)';
GO

PRINT '>>> All Employee Leave Balance stored procedures created or updated successfully.';
GO
