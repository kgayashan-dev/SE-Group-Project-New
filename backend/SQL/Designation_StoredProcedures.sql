-- ============================================================================
-- GroupProject Database - Designation Stored Procedures
-- Script: backend/SQL/Designation_StoredProcedures.sql
-- Description: Stored procedures for Designation Management with JobLevelID support
-- Procedures:
--   1. [dbo].[InsertOrUpdateDesignation]
--   2. [dbo].[GetDesignationList]
--   3. [dbo].[GetDesignationById]
--   4. [dbo].[GetActiveDesignationLookup]
--   5. [dbo].[GetDesignationLookup] (Compatibility Alias)
--   6. [dbo].[UpdateDesignationStatus]
--   7. [dbo].[AssignEmployeeDesignation]
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Designation Management Stored Procedures with JobLevelID...';
GO

-- ============================================================================
-- 1. [dbo].[InsertOrUpdateDesignation]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Validates unique codes, job levels against GP_JobLevels, and records audit trail.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateDesignation]
(
    @Action          CHAR(1),           -- 'I' = Insert, 'U' = Update
    @DesignationID   INT            = NULL,
    @DesignationCode NVARCHAR(50),
    @DesignationName NVARCHAR(200),
    @DepartmentID    INT            = NULL,
    @JobLevelID      INT,
    @Description     NVARCHAR(500)  = NULL,
    @IsActive        BIT            = 1,
    @BSPUserID       NVARCHAR(100)  = NULL,
    @IPAddress       VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean and trim inputs
    SET @Action          = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @DesignationCode = UPPER(LTRIM(RTRIM(ISNULL(@DesignationCode, ''))));
    SET @DesignationName = LTRIM(RTRIM(ISNULL(@DesignationName, '')));
    SET @Description     = NULLIF(LTRIM(RTRIM(ISNULL(@Description, ''))), '');
    SET @BSPUserID       = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress       = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DepartmentID <= 0 SET @DepartmentID = NULL;

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        THROW 50001, 'Invalid Action. Use I for insert or U for update.', 1;
    END

    IF LEN(@DesignationCode) = 0
    BEGIN
        THROW 50002, 'Designation Code is required.', 1;
    END

    IF LEN(@DesignationCode) > 50
    BEGIN
        THROW 50003, 'Designation Code cannot exceed 50 characters.', 1;
    END

    IF LEN(@DesignationName) = 0
    BEGIN
        THROW 50004, 'Designation Name is required.', 1;
    END

    IF LEN(@DesignationName) > 200
    BEGIN
        THROW 50005, 'Designation Name cannot exceed 200 characters.', 1;
    END

    IF @JobLevelID IS NULL OR @JobLevelID <= 0
    BEGIN
        THROW 50006, 'Job Level is required.', 1;
    END

    -- Confirm JobLevelID exists and is active in GP_JobLevels
    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_JobLevels] WHERE [JobLevelID] = @JobLevelID AND [IsActive] = 1)
    BEGIN
        THROW 50007, 'The specified JobLevelID does not exist or is inactive.', 1;
    END

    -- If DepartmentID is provided, validate existence and active status
    IF @DepartmentID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID)
        BEGIN
            THROW 50008, 'The specified department does not exist.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID AND [IsActive] = 1)
        BEGIN
            THROW 50009, 'The selected department is inactive and cannot accept new designations.', 1;
        END
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Reject duplicate active designation code
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Designations] WHERE [DesignationCode] = @DesignationCode AND [IsActive] = 1)
        BEGIN
            THROW 50010, 'Designation Code is already in use by an active designation.', 1;
        END

        -- Reject duplicate designation name within the same department
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Designations]
            WHERE [DesignationName] = @DesignationName
              AND ((@DepartmentID IS NULL AND [DepartmentID] IS NULL) OR ([DepartmentID] = @DepartmentID))
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50011, 'A designation with this name already exists in the selected department.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_Designations]
            (
                [DesignationCode],
                [DesignationName],
                [DepartmentID],
                [JobLevelID],
                [JobLevel],
                [Description],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @DesignationCode,
                @DesignationName,
                @DepartmentID,
                @JobLevelID,
                @JobLevelID,
                @Description,
                ISNULL(@IsActive, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @DesignationID = SCOPE_IDENTITY();

            -- Audit: INSERT_DESIGNATION
            SET @AuditNarration = N'Created designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N', JobLevelID: ' + CAST(@JobLevelID AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Designations',
                @RecordId   = @DesignationID,
                @ActionType = 'INSERT_DESIGNATION',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @DesignationID AS [DesignationID],
                'Designation created successfully.' AS [Message];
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
        -- If @DesignationID is missing or invalid, attempt fallback resolution by @DesignationCode
        IF (@DesignationID IS NULL OR @DesignationID <= 0) AND LEN(@DesignationCode) > 0
        BEGIN
            SELECT TOP 1 @DesignationID = [DesignationID]
            FROM [dbo].[GP_Designations]
            WHERE [DesignationCode] = @DesignationCode;
        END

        IF @DesignationID IS NULL OR @DesignationID <= 0
        BEGIN
            THROW 50012, 'Valid DesignationID is required for update.', 1;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Designations] WHERE [DesignationID] = @DesignationID)
        BEGIN
            THROW 50013, 'Designation record not found.', 1;
        END

        -- Reject duplicate active code by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Designations]
            WHERE [DesignationCode] = @DesignationCode
              AND [DesignationID] <> @DesignationID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50014, 'Designation Code is already in use by another active designation.', 1;
        END

        -- Reject duplicate name within the same department by another record
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Designations]
            WHERE [DesignationName] = @DesignationName
              AND ((@DepartmentID IS NULL AND [DepartmentID] IS NULL) OR ([DepartmentID] = @DepartmentID))
              AND [DesignationID] <> @DesignationID
              AND [IsActive] = 1
        )
        BEGIN
            THROW 50015, 'A designation with this name already exists in the selected department.', 1;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_Designations]
            SET 
                [DesignationCode] = @DesignationCode,
                [DesignationName] = @DesignationName,
                [DepartmentID]    = @DepartmentID,
                [JobLevelID]      = @JobLevelID,
                [JobLevel]        = @JobLevelID,
                [Description]     = @Description,
                [IsActive]        = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]     = GETDATE(),
                [UpdatedBy]       = @BSPUserID
            WHERE [DesignationID] = @DesignationID;

            -- Audit: UPDATE_DESIGNATION
            SET @AuditNarration = N'Updated designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N', JobLevelID: ' + CAST(@JobLevelID AS NVARCHAR(10)) + N')';

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Designations',
                @RecordId   = @DesignationID,
                @ActionType = 'UPDATE_DESIGNATION',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @DesignationID AS [DesignationID],
                'Designation updated successfully.' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
        RETURN;
    END
END
GO
PRINT 'Created stored procedure: [dbo].[InsertOrUpdateDesignation]';
GO

-- ============================================================================
-- 2. [dbo].[GetDesignationList]
-- Filterable designation search query with department and job level details
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDesignationList]
(
    @DesignationID   INT            = NULL,
    @DesignationCode NVARCHAR(50)   = NULL,
    @DesignationName NVARCHAR(200)  = NULL,
    @DepartmentID    INT            = NULL,
    @JobLevelID      INT            = NULL,
    @IsActive        BIT            = NULL,
    @SearchText      NVARCHAR(200)  = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @DesignationCode = NULLIF(LTRIM(RTRIM(@DesignationCode)), '');
    SET @DesignationName = NULLIF(LTRIM(RTRIM(@DesignationName)), '');
    SET @SearchText      = NULLIF(LTRIM(RTRIM(@SearchText)), '');

    SELECT 
        d.[DesignationID],
        d.[DesignationCode],
        d.[DesignationName],
        d.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        ISNULL(d.[JobLevelID], ISNULL(d.[JobLevel], 1)) AS [JobLevelID],
        ISNULL(jl.[JobLevelCode], 'L' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelCode],
        ISNULL(jl.[JobLevelName], 'Level ' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelName],
        jl.[Description] AS [JobLevelDescription],
        ISNULL(jl.[RankOrder], ISNULL(d.[JobLevelID], 1)) AS [RankOrder],
        d.[Description],
        d.[IsActive],
        ISNULL(emp.[AssignedEmployeeCount], 0) AS [AssignedEmployeeCount],
        d.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN d.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[CreatedBy] END, 'System') AS [CreatedBy],
        d.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN d.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_Designations] d
    LEFT JOIN [dbo].[GP_Departments] dept 
        ON dept.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_JobLevels] jl 
        ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
    LEFT JOIN (
        SELECT [DesignationID], COUNT(1) AS [AssignedEmployeeCount]
        FROM [dbo].[GP_Employees]
        WHERE [IsActive] = 1
        GROUP BY [DesignationID]
    ) emp ON emp.[DesignationID] = d.[DesignationID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON d.[CreatedBy] = cu.[LoginID] OR d.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON d.[UpdatedBy] = uu.[LoginID] OR d.[UpdatedBy] = uu.[UserName]
    WHERE 
        (@DesignationID IS NULL OR d.[DesignationID] = @DesignationID)
        AND (@DesignationCode IS NULL OR d.[DesignationCode] LIKE '%' + @DesignationCode + '%')
        AND (@DesignationName IS NULL OR d.[DesignationName] LIKE '%' + @DesignationName + '%')
        AND (@DepartmentID IS NULL OR d.[DepartmentID] = @DepartmentID)
        AND (@JobLevelID IS NULL OR ISNULL(d.[JobLevelID], d.[JobLevel]) = @JobLevelID)
        AND (@IsActive IS NULL OR d.[IsActive] = @IsActive)
        AND (
            @SearchText IS NULL 
            OR d.[DesignationCode] LIKE '%' + @SearchText + '%'
            OR d.[DesignationName] LIKE '%' + @SearchText + '%'
            OR dept.[DepartmentName] LIKE '%' + @SearchText + '%'
            OR dept.[DepartmentCode] LIKE '%' + @SearchText + '%'
            OR jl.[JobLevelName] LIKE '%' + @SearchText + '%'
            OR jl.[JobLevelCode] LIKE '%' + @SearchText + '%'
        )
    ORDER BY 
        ISNULL(jl.[RankOrder], 99) ASC,
        ISNULL(dept.[DepartmentName], '') ASC,
        d.[DesignationName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetDesignationList]';
GO

-- ============================================================================
-- 3. [dbo].[GetDesignationById]
-- Retrieves a single designation by DesignationID with complete detail
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDesignationById]
(
    @DesignationID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        d.[DesignationID],
        d.[DesignationCode],
        d.[DesignationName],
        d.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        ISNULL(d.[JobLevelID], ISNULL(d.[JobLevel], 1)) AS [JobLevelID],
        ISNULL(jl.[JobLevelCode], 'L' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelCode],
        ISNULL(jl.[JobLevelName], 'Level ' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelName],
        jl.[Description] AS [JobLevelDescription],
        ISNULL(jl.[RankOrder], ISNULL(d.[JobLevelID], 1)) AS [RankOrder],
        d.[Description],
        d.[IsActive],
        ISNULL(emp.[AssignedEmployeeCount], 0) AS [AssignedEmployeeCount],
        d.[CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN d.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[CreatedBy] END, 'System') AS [CreatedBy],
        d.[UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN d.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE d.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_Designations] d
    LEFT JOIN [dbo].[GP_Departments] dept 
        ON dept.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_JobLevels] jl 
        ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
    LEFT JOIN (
        SELECT [DesignationID], COUNT(1) AS [AssignedEmployeeCount]
        FROM [dbo].[GP_Employees]
        WHERE [IsActive] = 1
        GROUP BY [DesignationID]
    ) emp ON emp.[DesignationID] = d.[DesignationID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON d.[CreatedBy] = cu.[LoginID] OR d.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON d.[UpdatedBy] = uu.[LoginID] OR d.[UpdatedBy] = uu.[UserName]
    WHERE d.[DesignationID] = @DesignationID;
END
GO
PRINT 'Created stored procedure: [dbo].[GetDesignationById]';
GO

-- ============================================================================
-- 4. [dbo].[GetActiveDesignationLookup]
-- Returns active designations for dropdown selections.
-- Supports optional @DepartmentID and @JobLevelID filters.
-- Display: HR-MGR – HR Manager (L5 – Director / Head)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActiveDesignationLookup]
(
    @DepartmentID INT = NULL,
    @JobLevelID   INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @DepartmentID <= 0 SET @DepartmentID = NULL;
    IF @JobLevelID <= 0   SET @JobLevelID = NULL;

    SELECT 
        d.[DesignationID],
        d.[DesignationCode],
        d.[DesignationName],
        d.[DepartmentID],
        dept.[DepartmentName],
        ISNULL(d.[JobLevelID], ISNULL(d.[JobLevel], 1)) AS [JobLevelID],
        ISNULL(jl.[JobLevelCode], 'L' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelCode],
        ISNULL(jl.[JobLevelName], 'Level ' + CAST(ISNULL(d.[JobLevelID], 1) AS VARCHAR(10))) AS [JobLevelName],
        ISNULL(jl.[RankOrder], 99) AS [RankOrder],
        d.[DesignationCode] + N' – ' + d.[DesignationName] 
            + CASE 
                WHEN jl.[JobLevelCode] IS NOT NULL 
                THEN N' (' + jl.[JobLevelCode] + N' – ' + jl.[JobLevelName] + N')'
                ELSE N'' 
              END AS [DisplayName],
        d.[IsActive]
    FROM [dbo].[GP_Designations] d
    LEFT JOIN [dbo].[GP_Departments] dept 
        ON dept.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_JobLevels] jl 
        ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
    WHERE d.[IsActive] = 1
      AND (
          @DepartmentID IS NULL 
          OR d.[DepartmentID] = @DepartmentID 
          OR d.[DepartmentID] IS NULL
      )
      AND (
          @JobLevelID IS NULL 
          OR ISNULL(d.[JobLevelID], d.[JobLevel]) = @JobLevelID
      )
    ORDER BY 
        ISNULL(jl.[RankOrder], 99) DESC,
        d.[DesignationName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetActiveDesignationLookup]';
GO

-- ============================================================================
-- 5. [dbo].[GetDesignationLookup] (Compatibility Alias)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDesignationLookup]
(
    @DepartmentID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    EXEC [dbo].[GetActiveDesignationLookup] @DepartmentID = @DepartmentID, @JobLevelID = NULL;
END
GO
PRINT 'Created/Updated compatibility alias: [dbo].[GetDesignationLookup]';
GO

-- ============================================================================
-- 6. [dbo].[UpdateDesignationStatus]
-- Activates or deactivates a designation.
-- Rejects deactivation if active employees are currently assigned.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateDesignationStatus]
(
    @DesignationID INT,
    @IsActive      BIT,
    @BSPUserID     NVARCHAR(100) = NULL,
    @IPAddress     VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DesignationID IS NULL OR @DesignationID <= 0
    BEGIN
        THROW 50016, 'Valid DesignationID is required.', 1;
    END

    DECLARE @CurrentStatus BIT, @DesignationName NVARCHAR(200), @DesignationCode NVARCHAR(50);
    SELECT 
        @CurrentStatus   = [IsActive],
        @DesignationName = [DesignationName],
        @DesignationCode = [DesignationCode]
    FROM [dbo].[GP_Designations]
    WHERE [DesignationID] = @DesignationID;

    IF @DesignationName IS NULL
    BEGIN
        THROW 50017, 'Designation record not found.', 1;
    END

    -- If deactivating, confirm no active employees are assigned
    IF @IsActive = 0
    BEGIN
        DECLARE @ActiveEmpCount INT;
        SELECT @ActiveEmpCount = COUNT(1)
        FROM [dbo].[GP_Employees]
        WHERE [DesignationID] = @DesignationID AND [IsActive] = 1;

        IF @ActiveEmpCount > 0
        BEGIN
            THROW 50018, 'This designation cannot be deactivated because active employees are assigned to it. Please reassign the employees before deactivating.', 1;
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Designations]
        SET 
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [DesignationID] = @DesignationID;

        DECLARE @AuditActionType VARCHAR(50);
        DECLARE @AuditNarration  NVARCHAR(MAX);

        IF @IsActive = 1
        BEGIN
            SET @AuditActionType = 'ACTIVATE_DESIGNATION';
            SET @AuditNarration  = N'Activated designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N')';
        END
        ELSE
        BEGIN
            SET @AuditActionType = 'DEACTIVATE_DESIGNATION';
            SET @AuditNarration  = N'Deactivated designation ' + CAST(@DesignationID AS NVARCHAR(20)) + N': ' + @DesignationName + N' (Code: ' + @DesignationCode + N')';
        END

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Designations',
            @RecordId   = @DesignationID,
            @ActionType = @AuditActionType,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @DesignationID AS [DesignationID],
            @IsActive AS [IsActive],
            (CASE WHEN @IsActive = 1 THEN 'Designation activated successfully.' ELSE 'Designation deactivated successfully.' END) AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[UpdateDesignationStatus]';
GO

-- ============================================================================
-- 7. [dbo].[AssignEmployeeDesignation]
-- Assigns or changes an employee's designation.
-- Validates active status, department compatibility, and records audit trail.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[AssignEmployeeDesignation]
(
    @EmployeeID    INT,
    @DesignationID INT           = NULL,
    @BSPUserID     NVARCHAR(100) = NULL,
    @IPAddress     VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DesignationID < 0 SET @DesignationID = NULL;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        THROW 50019, 'Valid EmployeeID is required.', 1;
    END

    -- Confirm employee exists and is active
    DECLARE @EmpDeptID INT, @OldDesigID INT, @EmpNumber NVARCHAR(50), @EmpName NVARCHAR(300);
    SELECT 
        @EmpDeptID  = [DepartmentID],
        @OldDesigID = [DesignationID],
        @EmpNumber  = [EmployeeNumber],
        @EmpName    = ISNULL([DisplayName], [FirstName] + ' ' + ISNULL([LastName], ''))
    FROM [dbo].[GP_Employees]
    WHERE [EmployeeID] = @EmployeeID AND [IsActive] = 1;

    IF @EmpNumber IS NULL
    BEGIN
        THROW 50020, 'The specified employee does not exist or is inactive.', 1;
    END

    -- If DesignationID is supplied, validate designation exists, is active, and matches department
    DECLARE @DesigDeptID INT, @DesigCode NVARCHAR(50), @DesigName NVARCHAR(200), @DesigJobLevelID INT;
    IF @DesignationID IS NOT NULL
    BEGIN
        SELECT 
            @DesigDeptID     = [DepartmentID],
            @DesigCode       = [DesignationCode],
            @DesigName       = [DesignationName],
            @DesigJobLevelID = ISNULL([JobLevelID], [JobLevel])
        FROM [dbo].[GP_Designations]
        WHERE [DesignationID] = @DesignationID AND [IsActive] = 1;

        IF @DesigCode IS NULL
        BEGIN
            THROW 50021, 'The selected designation does not exist or is inactive.', 1;
        END

        -- Confirm designation's job level is active
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_JobLevels] WHERE [JobLevelID] = @DesigJobLevelID AND [IsActive] = 1)
        BEGIN
            THROW 50022, 'The selected designation has an inactive job level and cannot be assigned.', 1;
        END

        -- If designation belongs to a specific department, validate that it matches the employee's department
        IF @DesigDeptID IS NOT NULL AND (@EmpDeptID IS NULL OR @DesigDeptID <> @EmpDeptID)
        BEGIN
            THROW 50023, 'The selected designation belongs to a specific department that does not match the employee''s department.', 1;
        END
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Employees]
        SET 
            [DesignationID] = @DesignationID,
            [UpdatedDate]   = GETDATE(),
            [UpdatedBy]     = @BSPUserID
        WHERE [EmployeeID] = @EmployeeID;

        -- Audit trail
        DECLARE @AuditActionType VARCHAR(50);
        DECLARE @AuditNarration  NVARCHAR(MAX);

        IF @OldDesigID IS NULL AND @DesignationID IS NOT NULL
        BEGIN
            SET @AuditActionType = 'ASSIGN_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Assigned designation ' + @DesigName + N' (ID: ' + CAST(@DesignationID AS NVARCHAR(20)) + N') to employee ' + @EmpName + N' (' + @EmpNumber + N')';
        END
        ELSE IF @OldDesigID IS NOT NULL AND @DesignationID IS NOT NULL AND @OldDesigID <> @DesignationID
        BEGIN
            SET @AuditActionType = 'CHANGE_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Changed designation of employee ' + @EmpName + N' (' + @EmpNumber + N') from ID ' + CAST(@OldDesigID AS NVARCHAR(20)) + N' to ' + @DesigName + N' (ID: ' + CAST(@DesignationID AS NVARCHAR(20)) + N')';
        END
        ELSE IF @OldDesigID IS NOT NULL AND @DesignationID IS NULL
        BEGIN
            SET @AuditActionType = 'REMOVE_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Removed designation (previously ID ' + CAST(@OldDesigID AS NVARCHAR(20)) + N') from employee ' + @EmpName + N' (' + @EmpNumber + N')';
        END
        ELSE
        BEGIN
            SET @AuditActionType = 'UPDATE_EMPLOYEE_DESIGNATION';
            SET @AuditNarration  = N'Reconfirmed designation for employee ' + @EmpName + N' (' + @EmpNumber + N')';
        END

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Employees',
            @RecordId   = @EmployeeID,
            @ActionType = @AuditActionType,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        -- Return updated employee information with department and job level details
        SELECT 
            e.[EmployeeID],
            e.[EmployeeNumber],
            e.[DisplayName],
            e.[DepartmentID],
            dept.[DepartmentName],
            e.[DesignationID],
            d.[DesignationCode],
            d.[DesignationName],
            ISNULL(d.[JobLevelID], 1) AS [JobLevelID],
            jl.[JobLevelCode],
            jl.[JobLevelName],
            jl.[RankOrder],
            'Employee designation updated successfully.' AS [Message]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Departments] dept ON dept.[DepartmentID] = e.[DepartmentID]
        LEFT JOIN [dbo].[GP_Designations] d ON d.[DesignationID] = e.[DesignationID]
        LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = ISNULL(d.[JobLevelID], d.[JobLevel])
        WHERE e.[EmployeeID] = @EmployeeID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[AssignEmployeeDesignation]';
GO

PRINT '>>> All Designation Management Stored Procedures deployed successfully.';
GO
