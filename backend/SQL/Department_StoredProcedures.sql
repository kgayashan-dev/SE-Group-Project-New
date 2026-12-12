-- ============================================================================
-- GroupProject Database - Department Stored Procedures
-- Script: backend/SQL/Department_StoredProcedures.sql
-- Description: Stored procedures for Department Management and Head Assignment
-- Procedures:
--   1. [dbo].[InsertOrUpdateDepartment]
--   2. [dbo].[GetDepartmentList]
--   3. [dbo].[GetDepartmentById]
--   4. [dbo].[UpdateDepartmentStatus]
--   5. [dbo].[GetActiveEmployeeLookup] (and [dbo].[GetEmployeeLookup])
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Department Management Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateDepartment]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Supports initial creation without department head, later assignment,
-- head replacement, and head removal (setting to NULL).
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateDepartment]
(
    @Action             CHAR(1),           -- 'I' = Insert, 'U' = Update
    @DepartmentID       INT            = NULL,
    @DepartmentCode     NVARCHAR(50),
    @DepartmentName     NVARCHAR(200),
    @Description        NVARCHAR(500)  = NULL,
    @ParentDepartmentID INT            = NULL,
    @DepartmentHeadID   INT            = NULL,
    @IsActive           BIT            = 1,
    @BSPUserID          NVARCHAR(100)  = NULL,
    @IPAddress          VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @Action         = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @DepartmentCode = UPPER(LTRIM(RTRIM(ISNULL(@DepartmentCode, ''))));
    SET @DepartmentName = LTRIM(RTRIM(ISNULL(@DepartmentName, '')));
    SET @Description    = NULLIF(LTRIM(RTRIM(ISNULL(@Description, ''))), '');
    SET @BSPUserID      = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress      = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @ParentDepartmentID <= 0 SET @ParentDepartmentID = NULL;
    IF @DepartmentHeadID <= 0   SET @DepartmentHeadID = NULL;

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        RAISERROR(N'Invalid Action parameter. Must be ''I'' (Insert) or ''U'' (Update).', 16, 1);
        RETURN;
    END

    IF LEN(@DepartmentCode) = 0
    BEGIN
        RAISERROR(N'Department Code is required.', 16, 1);
        RETURN;
    END

    IF LEN(@DepartmentName) = 0
    BEGIN
        RAISERROR(N'Department Name is required.', 16, 1);
        RETURN;
    END

    -- Enforce rule: new department must initially be created without a department head
    IF @Action = 'I' AND @DepartmentHeadID IS NOT NULL
    BEGIN
        RAISERROR(N'Department must initially be created without a department head. Please create the department first, assign employees to it, and then update the department head.', 16, 1);
        RETURN;
    END

    -- If DepartmentHeadID is provided, validate that the employee exists and is active
    IF @DepartmentHeadID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @DepartmentHeadID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'The selected department head (Employee ID %d) does not exist or is inactive.', 16, 1, @DepartmentHeadID);
            RETURN;
        END

        -- When updating an existing department, ensure the employee belongs to this department
        IF @Action = 'U' AND @DepartmentID IS NOT NULL
        BEGIN
            DECLARE @HeadDeptID INT;
            SELECT @HeadDeptID = [DepartmentID] FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @DepartmentHeadID;
            IF @HeadDeptID IS NOT NULL AND @HeadDeptID <> @DepartmentID
            BEGIN
                RAISERROR(N'Department head (Employee ID %d) is assigned to a different department (Department ID %d). Reassign the employee to this department first.', 16, 1, @DepartmentHeadID, @HeadDeptID);
                RETURN;
            END
            IF @HeadDeptID IS NULL
            BEGIN
                RAISERROR(N'Department head (Employee ID %d) is not assigned to this department. Reassign the employee to this department first.', 16, 1, @DepartmentHeadID);
                RETURN;
            END
        END
    END

    -- If ParentDepartmentID is provided, validate that parent department exists and is active
    IF @ParentDepartmentID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @ParentDepartmentID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'The specified parent department (ID %d) does not exist or is inactive.', 16, 1, @ParentDepartmentID);
            RETURN;
        END
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Reject duplicate active department code
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentCode] = @DepartmentCode AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'Department Code ''%s'' is already in use by an active department.', 16, 1, @DepartmentCode);
            RETURN;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_Departments]
            (
                [DepartmentCode],
                [DepartmentName],
                [Description],
                [ParentDepartmentID],
                [DepartmentHeadID],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @DepartmentCode,
                @DepartmentName,
                @Description,
                @ParentDepartmentID,
                @DepartmentHeadID,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @DepartmentID = SCOPE_IDENTITY();

            -- Audit: INSERT_DEPARTMENT
            SET @AuditNarration = N'Created department: ' + @DepartmentName + N' (Code: ' + @DepartmentCode + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Departments',
                @RecordId   = @DepartmentID,
                @ActionType = 'INSERT_DEPARTMENT',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            -- If head was assigned at creation, audit head assignment
            IF @DepartmentHeadID IS NOT NULL
            BEGIN
                SET @AuditNarration = N'Assigned Employee ID ' + CAST(@DepartmentHeadID AS NVARCHAR(20)) + N' as department head for ' + @DepartmentName;
                EXEC [dbo].[usp_InsertAuditTrail]
                    @TableName  = N'GP_Departments',
                    @RecordId   = @DepartmentID,
                    @ActionType = 'ASSIGN_DEPARTMENT_HEAD',
                    @Module     = N'Human Resources',
                    @Narration  = @AuditNarration,
                    @UserId     = @BSPUserID,
                    @IPAddress  = @IPAddress;
            END

            COMMIT TRANSACTION;

            SELECT 
                @DepartmentID AS [DepartmentID],
                @DepartmentCode AS [DepartmentCode],
                @DepartmentName AS [DepartmentName],
                'Department created successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END

    -- ========================================================================
    -- ACTION: 'U' (UPDATE)
    -- ========================================================================
    ELSE IF @Action = 'U'
    BEGIN
        IF @DepartmentID IS NULL OR @DepartmentID <= 0
        BEGIN
            RAISERROR(N'DepartmentID is required for update action.', 16, 1);
            RETURN;
        END

        -- Confirm department exists
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID)
        BEGIN
            RAISERROR(N'Department with ID %d does not exist.', 16, 1, @DepartmentID);
            RETURN;
        END

        -- Prevent self-parenting
        IF @ParentDepartmentID = @DepartmentID
        BEGIN
            RAISERROR(N'A department cannot be its own parent department.', 16, 1);
            RETURN;
        END

        -- Prevent circular department hierarchy and fail-closed on depth > 50
        IF @ParentDepartmentID IS NOT NULL
        BEGIN
            DECLARE @IsCircularDept BIT = 0;
            DECLARE @DeptDepthExceeded BIT = 0;

            ;WITH DeptChain AS (
                SELECT [DepartmentID], [ParentDepartmentID], 1 AS [Depth],
                       CAST(CONCAT('/', @DepartmentID, '/', @ParentDepartmentID, '/') AS VARCHAR(MAX)) AS [Path],
                       0 AS [CycleDetected]
                FROM [dbo].[GP_Departments]
                WHERE [DepartmentID] = @ParentDepartmentID

                UNION ALL

                SELECT d.[DepartmentID], d.[ParentDepartmentID], dc.[Depth] + 1,
                       CAST(CONCAT(dc.[Path], d.[DepartmentID], '/') AS VARCHAR(MAX)),
                       CASE WHEN dc.[Path] LIKE '%/' + CAST(d.[DepartmentID] AS VARCHAR(20)) + '/%' THEN 1 ELSE 0 END
                FROM [dbo].[GP_Departments] d
                INNER JOIN DeptChain dc ON d.[DepartmentID] = dc.[ParentDepartmentID]
                WHERE dc.[Depth] < 50 AND dc.[CycleDetected] = 0
            )
            SELECT
                @IsCircularDept = MAX(CASE WHEN [DepartmentID] = @DepartmentID OR [CycleDetected] = 1 THEN 1 ELSE 0 END),
                @DeptDepthExceeded = MAX(CASE WHEN [Depth] >= 50 THEN 1 ELSE 0 END)
            FROM DeptChain;

            IF @IsCircularDept = 1
            BEGIN
                RAISERROR(N'Circular department hierarchy detected. A department cannot have a parent that already descends from it.', 16, 1);
                RETURN;
            END

            IF @DeptDepthExceeded = 1
            BEGIN
                RAISERROR(N'Department hierarchy exceeds the maximum supported depth of 50.', 16, 1);
                RETURN;
            END
        END

        -- Reject duplicate code used by another department
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Departments] 
            WHERE [DepartmentCode] = @DepartmentCode 
              AND [DepartmentID] <> @DepartmentID 
              AND [IsActive] = 1
        )
        BEGIN
            RAISERROR(N'Department Code ''%s'' is already in use by another department.', 16, 1, @DepartmentCode);
            RETURN;
        END

        -- Deactivation validations if setting IsActive = 0
        IF @IsActive = 0
        BEGIN
            DECLARE @ActiveEmpCountU INT;
            SELECT @ActiveEmpCountU = COUNT(*) FROM [dbo].[GP_Employees] WHERE [DepartmentID] = @DepartmentID AND [IsActive] = 1;
            IF @ActiveEmpCountU > 0
            BEGIN
                RAISERROR(N'Cannot deactivate department %d. %d active employee(s) are currently assigned to it. Reassign employees first.', 16, 1, @DepartmentID, @ActiveEmpCountU);
                RETURN;
            END

            DECLARE @ActiveChildDeptCountU INT;
            SELECT @ActiveChildDeptCountU = COUNT(*) FROM [dbo].[GP_Departments] WHERE [ParentDepartmentID] = @DepartmentID AND [IsActive] = 1;
            IF @ActiveChildDeptCountU > 0
            BEGIN
                RAISERROR(N'Cannot deactivate department %d. %d active child department(s) report to it. Reparent or deactivate child departments first.', 16, 1, @DepartmentID, @ActiveChildDeptCountU);
                RETURN;
            END

            IF @DepartmentHeadID IS NOT NULL
            BEGIN
                RAISERROR(N'Cannot assign a department head to an inactive department.', 16, 1);
                RETURN;
            END
        END

        -- Activation validation if setting IsActive = 1
        IF @IsActive = 1
        BEGIN
            DECLARE @EffectiveParentID INT = ISNULL(@ParentDepartmentID, (SELECT [ParentDepartmentID] FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID));
            IF @EffectiveParentID IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @EffectiveParentID AND [IsActive] = 0)
                BEGIN
                    RAISERROR(N'Cannot activate department %d. Its parent department (ID %d) is inactive. Activate or reassign parent department first.', 16, 1, @DepartmentID, @EffectiveParentID);
                    RETURN;
                END
            END
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            DECLARE @PreviousHeadID INT;
            SELECT @PreviousHeadID = [DepartmentHeadID]
            FROM [dbo].[GP_Departments]
            WHERE [DepartmentID] = @DepartmentID;

            UPDATE [dbo].[GP_Departments]
            SET 
                [DepartmentCode]     = @DepartmentCode,
                [DepartmentName]     = @DepartmentName,
                [Description]        = @Description,
                [ParentDepartmentID] = @ParentDepartmentID,
                [DepartmentHeadID]   = @DepartmentHeadID,
                [IsActive]           = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]        = GETDATE(),
                [UpdatedBy]          = @BSPUserID
            WHERE [DepartmentID] = @DepartmentID;

            -- Audit: UPDATE_DEPARTMENT
            SET @AuditNarration = N'Updated department: ' + @DepartmentName + N' (Code: ' + @DepartmentCode + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Departments',
                @RecordId   = @DepartmentID,
                @ActionType = 'UPDATE_DEPARTMENT',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            -- Head assignment change audit
            IF ISNULL(@PreviousHeadID, 0) <> ISNULL(@DepartmentHeadID, 0)
            BEGIN
                IF @PreviousHeadID IS NULL AND @DepartmentHeadID IS NOT NULL
                BEGIN
                    SET @AuditNarration = N'Assigned Employee ID ' + CAST(@DepartmentHeadID AS NVARCHAR(20)) + N' as department head for ' + @DepartmentName;
                    EXEC [dbo].[usp_InsertAuditTrail]
                        @TableName  = N'GP_Departments',
                        @RecordId   = @DepartmentID,
                        @ActionType = 'ASSIGN_DEPARTMENT_HEAD',
                        @Module     = N'Human Resources',
                        @Narration  = @AuditNarration,
                        @UserId     = @BSPUserID,
                        @IPAddress  = @IPAddress;
                END
                ELSE IF @PreviousHeadID IS NOT NULL AND @DepartmentHeadID IS NULL
                BEGIN
                    SET @AuditNarration = N'Removed department head from department ' + @DepartmentName + N' (Previous Head Employee ID: ' + CAST(@PreviousHeadID AS NVARCHAR(20)) + N')';
                    EXEC [dbo].[usp_InsertAuditTrail]
                        @TableName  = N'GP_Departments',
                        @RecordId   = @DepartmentID,
                        @ActionType = 'REMOVE_DEPARTMENT_HEAD',
                        @Module     = N'Human Resources',
                        @Narration  = @AuditNarration,
                        @UserId     = @BSPUserID,
                        @IPAddress  = @IPAddress;
                END
                ELSE IF @PreviousHeadID IS NOT NULL AND @DepartmentHeadID IS NOT NULL AND @PreviousHeadID <> @DepartmentHeadID
                BEGIN
                    SET @AuditNarration = N'Changed department head for ' + @DepartmentName + N' from Employee ID ' + CAST(@PreviousHeadID AS NVARCHAR(20)) + N' to Employee ID ' + CAST(@DepartmentHeadID AS NVARCHAR(20));
                    EXEC [dbo].[usp_InsertAuditTrail]
                        @TableName  = N'GP_Departments',
                        @RecordId   = @DepartmentID,
                        @ActionType = 'CHANGE_DEPARTMENT_HEAD',
                        @Module     = N'Human Resources',
                        @Narration  = @AuditNarration,
                        @UserId     = @BSPUserID,
                        @IPAddress  = @IPAddress;
                END
            END

            COMMIT TRANSACTION;

            SELECT 
                @DepartmentID AS [DepartmentID],
                @DepartmentCode AS [DepartmentCode],
                @DepartmentName AS [DepartmentName],
                'Department updated successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END
END
GO
PRINT 'Created stored procedure: [dbo].[InsertOrUpdateDepartment]';
GO

-- ============================================================================
-- 2. [dbo].[GetDepartmentList]
-- Retrieves department records with optional filters.
-- Uses LEFT JOIN for ParentDepartment and DepartmentHead.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDepartmentList]
(
    @DepartmentID   INT           = NULL,
    @DepartmentCode NVARCHAR(50)  = NULL,
    @DepartmentName NVARCHAR(200) = NULL,
    @IsActive       BIT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @DepartmentCode = NULLIF(LTRIM(RTRIM(ISNULL(@DepartmentCode, ''))), '');
    SET @DepartmentName = NULLIF(LTRIM(RTRIM(ISNULL(@DepartmentName, ''))), '');

    SELECT 
        d.[DepartmentID],
        d.[DepartmentCode],
        d.[DepartmentName],
        d.[Description],
        d.[ParentDepartmentID],
        p.[DepartmentName] AS [ParentDepartmentName],
        d.[DepartmentHeadID],
        e.[EmployeeNumber] AS [DepartmentHeadEmployeeNumber],
        ISNULL(
            NULLIF(LTRIM(RTRIM(ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))), ''),
            'Not assigned'
        ) AS [DepartmentHeadName],
        d.[IsActive],
        CONVERT(VARCHAR(20), d.[CreatedDate], 120) AS [CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN d.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[CreatedBy] END, 'System') AS [CreatedBy],
        CONVERT(VARCHAR(20), d.[UpdatedDate], 120) AS [UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN d.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_Departments] d
    LEFT JOIN [dbo].[GP_Departments] p 
        ON d.[ParentDepartmentID] = p.[DepartmentID]
    LEFT JOIN [dbo].[GP_Employees] e 
        ON d.[DepartmentHeadID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON d.[CreatedBy] = cu.[LoginID] OR d.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON d.[UpdatedBy] = uu.[LoginID] OR d.[UpdatedBy] = uu.[UserName]
    WHERE (@DepartmentID IS NULL OR d.[DepartmentID] = @DepartmentID)
      AND (@DepartmentCode IS NULL OR d.[DepartmentCode] LIKE '%' + @DepartmentCode + '%')
      AND (@DepartmentName IS NULL OR d.[DepartmentName] LIKE '%' + @DepartmentName + '%')
      AND (@IsActive IS NULL OR d.[IsActive] = @IsActive)
    ORDER BY d.[DepartmentName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetDepartmentList]';
GO

-- ============================================================================
-- 3. [dbo].[GetDepartmentById]
-- Retrieves a single department record by primary key.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDepartmentById]
(
    @DepartmentID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @DepartmentID IS NULL OR @DepartmentID <= 0
    BEGIN
        RAISERROR(N'Valid DepartmentID is required.', 16, 1);
        RETURN;
    END

    SELECT 
        d.[DepartmentID],
        d.[DepartmentCode],
        d.[DepartmentName],
        d.[Description],
        d.[ParentDepartmentID],
        p.[DepartmentName] AS [ParentDepartmentName],
        d.[DepartmentHeadID],
        e.[EmployeeNumber] AS [DepartmentHeadEmployeeNumber],
        ISNULL(
            NULLIF(LTRIM(RTRIM(ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))), ''),
            'Not assigned'
        ) AS [DepartmentHeadName],
        d.[IsActive],
        CONVERT(VARCHAR(20), d.[CreatedDate], 120) AS [CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN d.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[CreatedBy] END, 'System') AS [CreatedBy],
        CONVERT(VARCHAR(20), d.[UpdatedDate], 120) AS [UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN d.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_Departments] d
    LEFT JOIN [dbo].[GP_Departments] p 
        ON d.[ParentDepartmentID] = p.[DepartmentID]
    LEFT JOIN [dbo].[GP_Employees] e 
        ON d.[DepartmentHeadID] = e.[EmployeeID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON d.[CreatedBy] = cu.[LoginID] OR d.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON d.[UpdatedBy] = uu.[LoginID] OR d.[UpdatedBy] = uu.[UserName]
    WHERE d.[DepartmentID] = @DepartmentID;
END
GO
PRINT 'Created stored procedure: [dbo].[GetDepartmentById]';
GO

-- ============================================================================
-- 4. [dbo].[UpdateDepartmentStatus]
-- Activates or deactivates a department (Soft toggle)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateDepartmentStatus]
(
    @DepartmentID INT,
    @IsActive     BIT,
    @BSPUserID    NVARCHAR(100) = NULL,
    @IPAddress    VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @DepartmentID IS NULL OR @DepartmentID <= 0
    BEGIN
        RAISERROR(N'Valid DepartmentID is required.', 16, 1);
        RETURN;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID)
    BEGIN
        RAISERROR(N'Department with ID %d does not exist.', 16, 1, @DepartmentID);
        RETURN;
    END

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    DECLARE @DeptName NVARCHAR(200);
    SELECT @DeptName = [DepartmentName] FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID;

    IF @IsActive = 0
    BEGIN
        DECLARE @DeptActiveEmpCount INT;
        SELECT @DeptActiveEmpCount = COUNT(*) FROM [dbo].[GP_Employees] WHERE [DepartmentID] = @DepartmentID AND [IsActive] = 1;
        IF @DeptActiveEmpCount > 0
        BEGIN
            RAISERROR(N'Cannot deactivate department %d. %d active employee(s) are currently assigned to it. Reassign employees first.', 16, 1, @DepartmentID, @DeptActiveEmpCount);
            RETURN;
        END

        DECLARE @ActiveChildDeptCount INT;
        SELECT @ActiveChildDeptCount = COUNT(*) FROM [dbo].[GP_Departments] WHERE [ParentDepartmentID] = @DepartmentID AND [IsActive] = 1;
        IF @ActiveChildDeptCount > 0
        BEGIN
            RAISERROR(N'Cannot deactivate department %d. %d active child department(s) report to it. Reparent or deactivate child departments first.', 16, 1, @DepartmentID, @ActiveChildDeptCount);
            RETURN;
        END
    END

    DECLARE @AuditAction VARCHAR(30);
    DECLARE @AuditNarration NVARCHAR(MAX);

    IF @IsActive = 1
    BEGIN
        DECLARE @ParentDeptID INT;
        SELECT @ParentDeptID = [ParentDepartmentID] FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID;
        IF @ParentDeptID IS NOT NULL
        BEGIN
            IF EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @ParentDeptID AND [IsActive] = 0)
            BEGIN
                RAISERROR(N'Cannot activate department %d. Its parent department (ID %d) is inactive. Activate or reassign parent department first.', 16, 1, @DepartmentID, @ParentDeptID);
                RETURN;
            END
        END

        SET @AuditAction = 'ACTIVATE_DEPARTMENT';
        SET @AuditNarration = N'Activated department: ' + @DeptName;
    END
    ELSE
    BEGIN
        SET @AuditAction = 'DEACTIVATE_DEPARTMENT';
        SET @AuditNarration = N'Deactivated department: ' + @DeptName;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Departments]
        SET 
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [DepartmentID] = @DepartmentID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Departments',
            @RecordId   = @DepartmentID,
            @ActionType = @AuditAction,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @DepartmentID AS [DepartmentID],
            @IsActive AS [IsActive],
            CASE WHEN @IsActive = 1 
                THEN 'Department activated successfully' 
                ELSE 'Department deactivated successfully' 
            END AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[UpdateDepartmentStatus]';
GO

-- ============================================================================
-- 5. [dbo].[GetActiveEmployeeLookup]
-- Returns active employees for assigning department heads and dropdowns.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActiveEmployeeLookup]
(
    @DepartmentID INT = NULL,
    @IsActive     BIT = 1
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @IsActive = ISNULL(@IsActive, 1);

    IF OBJECT_ID(N'[dbo].[GP_Employees]', N'U') IS NOT NULL
    BEGIN
        SELECT 
            e.[EmployeeID],
            ISNULL(e.[EmployeeNumber], 'EMP' + CAST(e.[EmployeeID] AS VARCHAR(10))) AS [EmployeeNumber],
            COALESCE(
                NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
                NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
                'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
            ) AS [EmployeeName],
            COALESCE(
                NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
                NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
                'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
            ) AS [FullName],
            e.[DepartmentID],
            d.[DepartmentName],
            e.[DesignationID],
            des.[DesignationName],
            e.[IsActive]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Departments] d
            ON e.[DepartmentID] = d.[DepartmentID]
        LEFT JOIN [dbo].[GP_Designations] des
            ON e.[DesignationID] = des.[DesignationID]
        WHERE (@IsActive IS NULL OR e.[IsActive] = @IsActive)
          AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
        ORDER BY [EmployeeName] ASC;
    END
    ELSE
    BEGIN
        SELECT 
            CAST(0 AS INT)            AS [EmployeeID],
            CAST('' AS NVARCHAR(50))  AS [EmployeeNumber],
            CAST('' AS NVARCHAR(200)) AS [EmployeeName],
            CAST('' AS NVARCHAR(200)) AS [FullName],
            CAST(NULL AS INT)         AS [DepartmentID],
            CAST('' AS NVARCHAR(200)) AS [DepartmentName],
            CAST(NULL AS INT)         AS [DesignationID],
            CAST('' AS NVARCHAR(200)) AS [DesignationName],
            CAST(1 AS BIT)            AS [IsActive]
        WHERE 1 = 0;
    END
END
GO
PRINT 'Created stored procedure: [dbo].[GetActiveEmployeeLookup]';
GO

-- Backward-compatible alias for existing callers
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeLookup]
(
    @IsActive     BIT = 1,
    @DepartmentID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    EXEC [dbo].[GetActiveEmployeeLookup] @DepartmentID = @DepartmentID, @IsActive = @IsActive;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeLookup]';
GO

PRINT '>>> All Department Management Stored Procedures deployed successfully.';
GO
