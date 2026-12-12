-- ============================================================================
-- GroupProject Database - Eligible Leave Types & Balance Reconciliation
-- Script: backend/SQL/LeaveRequest_EligibleTypes_StoredProcedures.sql
-- Description: Employee-facing eligible leave type discovery (AccessID 5001)
--              and idempotent balance initialization/reconciliation procedures.
-- Safety: Fully idempotent. Never drops tables or corrupts existing balances.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Deploying Eligible Leave Types & Balance Reconciliation procedures...';
GO

-- ----------------------------------------------------------------------------
-- 1. PROCEDURE: [dbo].[GetEmployeeEligibleLeaveTypes]
-- Purpose: Returns all active leave types with employee-specific balance status,
--          eligibility, and selectability for the given leave year.
-- Access: AccessID 5001 (Apply for Leave)
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeEligibleLeaveTypes]
(
    @BSPUserID  NVARCHAR(100),
    @LeaveYear  INT = NULL,
    @EmployeeID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    IF @LeaveYear IS NULL OR @LeaveYear <= 0
        SET @LeaveYear = YEAR(GETDATE());

    -- Resolve EmployeeID from BSPUserID if not provided
    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        SELECT TOP 1 @EmployeeID = e.[EmployeeID]
        FROM [dbo].[GP_Employees] e
        WHERE (
            e.[LoginID] = @BSPUserID 
            OR e.[LoginID] IN (
                SELECT u.[LoginID] 
                FROM [dbo].[GP_Users] u 
                WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
                   OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)))
            )
        )
        AND e.[IsActive] = 1;
    END

    -- If still not resolved, query as unlinked or fallback
    SELECT 
        lt.[LeaveTypeID],
        lt.[LeaveTypeCode],
        lt.[LeaveTypeName],
        lt.[Description],
        lt.[IsPaid],
        lt.[AllowHalfDay],
        lt.[RequiresDocument],
        ISNULL(lt.[AllowCarryForward], CASE WHEN lt.[CarryForwardDays] > 0 THEN 1 ELSE 0 END) AS [AllowCarryForward],
        lt.[DefaultDays],
        CAST(CASE WHEN b.[LeaveBalanceID] IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS [HasBalance],
        CAST(1 AS BIT) AS [IsEligible],
        CAST(
            CASE 
                -- When employee has an active balance row: Selectable
                WHEN b.[LeaveBalanceID] IS NOT NULL THEN 1
                -- When no balance row exists: Not selectable until HR initializes
                ELSE 0
            END AS BIT
        ) AS [IsSelectable],
        ISNULL(b.[AllocatedDays], CASE WHEN lt.[IsPaid] = 1 THEN lt.[DefaultDays] ELSE 0.00 END) AS [AllocatedDays],
        ISNULL(b.[CarriedDays], 0.00) AS [CarriedDays],
        ISNULL(b.[AdjustedDays], 0.00) AS [AdjustedDays],
        ISNULL(b.[UsedDays], 0.00) AS [UsedDays],
        ISNULL(b.[PendingDays], 0.00) AS [PendingDays],
        ISNULL(b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays], CASE WHEN lt.[IsPaid] = 1 THEN lt.[DefaultDays] ELSE 0.00 END) AS [TotalEntitlement],
        ISNULL(b.[AllocatedDays] + b.[CarriedDays] + b.[AdjustedDays] - b.[UsedDays] - b.[PendingDays], CASE WHEN lt.[IsPaid] = 1 THEN lt.[DefaultDays] ELSE 0.00 END) AS [RemainingDays],
        CASE 
            WHEN b.[LeaveBalanceID] IS NULL THEN N'Your leave balance has not been initialized. Please contact HR.'
            ELSE NULL
        END AS [UnavailableReason]
    FROM [dbo].[GP_LeaveTypes] lt
    LEFT JOIN [dbo].[GP_EmployeeLeaveBalances] b 
        ON lt.[LeaveTypeID] = b.[LeaveTypeID] 
       AND b.[EmployeeID] = @EmployeeID 
       AND b.[LeaveYear] = @LeaveYear 
       AND b.[IsActive] = 1
    WHERE lt.[IsActive] = 1
    ORDER BY 
        lt.[IsPaid] DESC,
        lt.[LeaveTypeName] ASC;
END
GO
PRINT '  + Created procedure: [dbo].[GetEmployeeEligibleLeaveTypes]';
GO

-- ----------------------------------------------------------------------------
-- 2. PROCEDURE: [dbo].[GetEmployeeLeaveApplicationSummary] (Reconciled)
-- Purpose: Returns Dashboard summary:
--          Result 1: Employee info
--          Result 2: Request counts
--          Result 3: Available balances (backward compatible)
--          Result 4: Eligible leave types with selectability & unavailable reasons
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLeaveApplicationSummary]
(
    @BSPUserID NVARCHAR(100),
    @LeaveYear INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'')));
    IF @LeaveYear IS NULL OR @LeaveYear <= 0
        SET @LeaveYear = YEAR(GETDATE());

    -- Result Set 1: Employee Information
    DECLARE @EmployeeID INT, @EmpNumber NVARCHAR(50), @EmpName NVARCHAR(200);
    DECLARE @DeptName NVARCHAR(100), @DesigName NVARCHAR(100), @Email NVARCHAR(100);

    SELECT TOP 1 
        @EmployeeID = e.[EmployeeID],
        @EmpNumber  = e.[EmployeeNumber],
        @EmpName    = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')),
        @DeptName   = d.[DepartmentName],
        @DesigName  = des.[DesignationName],
        @Email      = e.[Email]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] d  ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    WHERE (
        e.[LoginID] = @BSPUserID 
        OR e.[LoginID] IN (
            SELECT u.[LoginID] 
            FROM [dbo].[GP_Users] u 
            WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@BSPUserID)))
               OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@BSPUserID)))
        )
    )
      AND e.[IsActive] = 1;

    SELECT 
        ISNULL(@EmployeeID, 0) AS [EmployeeID],
        ISNULL(@EmpNumber, N'')  AS [EmployeeNumber],
        ISNULL(@EmpName, @BSPUserID) AS [EmployeeName],
        ISNULL(@DeptName, N'N/A') AS [DepartmentName],
        ISNULL(@DesigName, N'N/A') AS [DesignationName],
        ISNULL(@Email, N'') AS [EmployeeEmail],
        @LeaveYear AS [LeaveYear];

    -- Result Set 2: Request Status Counts
    SELECT 
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'DRAFT' THEN 1 ELSE 0 END), 0) AS [DraftCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) IN (N'PENDING_MANAGER', N'PENDING_HR', N'PENDING') THEN 1 ELSE 0 END), 0) AS [PendingCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'APPROVED' THEN 1 ELSE 0 END), 0) AS [ApprovedCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'REJECTED' THEN 1 ELSE 0 END), 0) AS [RejectedCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'RETURNED' THEN 1 ELSE 0 END), 0) AS [ReturnedCount],
        ISNULL(SUM(CASE WHEN UPPER(r.[RequestStatus]) = N'CANCELLED' THEN 1 ELSE 0 END), 0) AS [CancelledCount],
        COUNT(r.[LeaveRequestID]) AS [TotalRequestsCount]
    FROM [dbo].[GP_LeaveRequests] r
    WHERE r.[EmployeeID] = @EmployeeID
      AND YEAR(r.[StartDate]) = @LeaveYear
      AND r.[IsActive] = 1;

    -- Result Set 3: Available Leave Balances (Backward compatibility)
    SELECT 
        b.[LeaveBalanceID],
        b.[EmployeeID],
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
        b.[IsActive]
    FROM [dbo].[GP_EmployeeLeaveBalances] b
    JOIN [dbo].[GP_LeaveTypes] lt ON b.[LeaveTypeID] = lt.[LeaveTypeID]
    WHERE b.[EmployeeID] = @EmployeeID
      AND b.[LeaveYear] = @LeaveYear
      AND b.[IsActive] = 1
      AND lt.[IsActive] = 1
    ORDER BY lt.[LeaveTypeName];

    -- Result Set 4: Full Eligible Leave Types (Including uninitialized types with status)
    EXEC [dbo].[GetEmployeeEligibleLeaveTypes]
        @BSPUserID  = @BSPUserID,
        @LeaveYear  = @LeaveYear,
        @EmployeeID = @EmployeeID;
END
GO
PRINT '  + Reconciled procedure: [dbo].[GetEmployeeLeaveApplicationSummary]';
GO

-- ----------------------------------------------------------------------------
-- 3. PROCEDURE: [dbo].[ReconcileMissingEmployeeLeaveBalances]
-- Purpose: Identifies or creates missing employee leave balance rows for active
--          eligible employees and active leave types.
--          Supports dry-run preview mode and administrative audit logging.
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dbo].[ReconcileMissingEmployeeLeaveBalances]
(
    @LeaveYear    INT,
    @LeaveTypeID  INT           = NULL,
    @DepartmentID INT           = NULL,
    @EmployeeID   INT           = NULL,
    @DryRun       BIT           = 0,
    @BSPUserID    NVARCHAR(100) = NULL,
    @IPAddress    VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, N'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, N''))), N'');
    SET @DryRun    = ISNULL(@DryRun, 0);

    IF @LeaveYear IS NULL OR @LeaveYear < 2000 OR @LeaveYear > 2100
    BEGIN
        THROW 50050, 'Valid Leave Year between 2000 and 2100 is required.', 1;
    END

    -- Candidates for balance assignment
    CREATE TABLE #TargetCombinations
    (
        [EmployeeID]   INT           NOT NULL,
        [LeaveTypeID]  INT           NOT NULL,
        [DefaultDays]  DECIMAL(10,2) NOT NULL DEFAULT 0.00,
        [IsPaid]       BIT           NOT NULL DEFAULT 1,
        [ExistsInDb]   BIT           NOT NULL DEFAULT 0
    );

    INSERT INTO #TargetCombinations ([EmployeeID], [LeaveTypeID], [DefaultDays], [IsPaid], [ExistsInDb])
    SELECT 
        e.[EmployeeID],
        lt.[LeaveTypeID],
        ISNULL(lt.[DefaultDays], 0.00),
        lt.[IsPaid],
        CASE WHEN b.[LeaveBalanceID] IS NOT NULL THEN 1 ELSE 0 END
    FROM [dbo].[GP_Employees] e
    CROSS JOIN [dbo].[GP_LeaveTypes] lt
    LEFT JOIN [dbo].[GP_EmployeeLeaveBalances] b
        ON b.[EmployeeID] = e.[EmployeeID]
       AND b.[LeaveTypeID] = lt.[LeaveTypeID]
       AND b.[LeaveYear] = @LeaveYear
       AND b.[IsActive] = 1
    WHERE e.[IsActive] = 1
      AND lt.[IsActive] = 1
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@EmployeeID IS NULL OR e.[EmployeeID] = @EmployeeID)
      AND (@LeaveTypeID IS NULL OR lt.[LeaveTypeID] = @LeaveTypeID);

    DECLARE @TotalExpected INT, @ExistingCount INT, @MissingCount INT;
    SELECT 
        @TotalExpected = COUNT(1),
        @ExistingCount = SUM(CASE WHEN [ExistsInDb] = 1 THEN 1 ELSE 0 END),
        @MissingCount  = SUM(CASE WHEN [ExistsInDb] = 0 THEN 1 ELSE 0 END)
    FROM #TargetCombinations;

    SET @TotalExpected = ISNULL(@TotalExpected, 0);
    SET @ExistingCount = ISNULL(@ExistingCount, 0);
    SET @MissingCount  = ISNULL(@MissingCount, 0);

    IF @DryRun = 1
    BEGIN
        DROP TABLE #TargetCombinations;

        SELECT 
            @LeaveYear     AS [LeaveYear],
            @TotalExpected AS [TotalExpectedCombinations],
            @ExistingCount AS [ExistingActiveBalances],
            @MissingCount  AS [MissingBalances],
            0              AS [RecordsCreated],
            CAST(1 AS BIT) AS [IsDryRun],
            'Dry-run completed. No changes written to database.' AS [Message];
        RETURN;
    END

    -- Execution mode: Create missing rows safely
    DECLARE @CreatedCount INT = 0;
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
            CASE WHEN c.[IsPaid] = 1 THEN c.[DefaultDays] ELSE 0.00 END,
            0.00,
            0.00,
            0.00,
            0.00,
            1,
            GETDATE(),
            @BSPUserID
        FROM #TargetCombinations c
        WHERE c.[ExistsInDb] = 0
          AND NOT EXISTS (
              SELECT 1 
              FROM [dbo].[GP_EmployeeLeaveBalances] b WITH (UPDLOCK, HOLDLOCK)
              WHERE b.[EmployeeID] = c.[EmployeeID] 
                AND b.[LeaveTypeID] = c.[LeaveTypeID] 
                AND b.[LeaveYear] = @LeaveYear
          );

        SET @CreatedCount = @@ROWCOUNT;

        -- Audit trail entry
        DECLARE @Narration NVARCHAR(MAX);
        SET @Narration = N'Reconciled missing employee leave balances for year ' + CAST(@LeaveYear AS NVARCHAR(10)) 
            + N'. Created: ' + CAST(@CreatedCount AS NVARCHAR(10)) 
            + N', Existing: ' + CAST(@ExistingCount AS NVARCHAR(10)) 
            + ISNULL(N' (Type: ' + CAST(@LeaveTypeID AS NVARCHAR(10)) + N')', N' (All Types)')
            + ISNULL(N' (Emp: ' + CAST(@EmployeeID AS NVARCHAR(10)) + N')', N'');

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_EmployeeLeaveBalances',
            @RecordId   = @LeaveYear,
            @ActionType = 'RECONCILE_LEAVEBALANCES',
            @Module     = N'Human Resources',
            @Narration  = @Narration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        DROP TABLE #TargetCombinations;

        SELECT 
            @LeaveYear     AS [LeaveYear],
            @TotalExpected AS [TotalExpectedCombinations],
            @ExistingCount AS [ExistingActiveBalances],
            @CreatedCount  AS [RecordsCreated],
            (@ExistingCount + @CreatedCount) AS [TotalActiveBalances],
            CAST(0 AS BIT) AS [IsDryRun],
            'Employee leave balances reconciled successfully.' AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        IF OBJECT_ID(N'tempdb..#TargetCombinations') IS NOT NULL DROP TABLE #TargetCombinations;
        THROW;
    END CATCH
END
GO
PRINT '  + Created procedure: [dbo].[ReconcileMissingEmployeeLeaveBalances]';
GO

PRINT '>>> Eligible Leave Types & Balance Reconciliation procedures deployed.';
GO
