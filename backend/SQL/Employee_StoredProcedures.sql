-- ============================================================================
-- GroupProject Database - Employee Stored Procedures
-- Script: backend/SQL/Employee_StoredProcedures.sql
-- Description: Stored procedures for Employee Registration and Management
-- Procedures:
--   1. [dbo].[GetAvailableUsersForEmployee]
--   2. [dbo].[InsertOrUpdateEmployee]
--   3. [dbo].[GetEmployeeList]
--   4. [dbo].[GetEmployeeById]
--   5. [dbo].[UpdateEmployeeStatus]
--   6. [dbo].[GetDesignationLookup]
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Employee Management Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[GetAvailableUsersForEmployee]
-- Returns active users from GP_Users who do NOT yet have an employee profile.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetAvailableUsersForEmployee]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        u.[LoginID],
        u.[UserName],
        ISNULL(NULLIF(LTRIM(RTRIM(u.[FullName])), ''), u.[UserName]) AS [FullName],
        ISNULL(NULLIF(LTRIM(RTRIM(u.[DisplayName])), ''), u.[UserName]) AS [DisplayName],
        u.[Email],
        u.[ContactNumber],
        u.[NIC]
    FROM [dbo].[GP_Users] u
    LEFT JOIN [dbo].[GP_Employees] e
        ON e.[LoginID] = u.[LoginID]
    WHERE u.[IsActive] = 1
      AND e.[EmployeeID] IS NULL
    ORDER BY u.[UserName] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetAvailableUsersForEmployee]';
GO

-- ============================================================================
-- 2. [dbo].[InsertOrUpdateEmployee]
-- Handles both Insert (@Action = 'I') and Update (@Action = 'U')
-- Links an optional existing user (preventing duplicates), department,
-- and designation with full audit logging.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateEmployee]
(
    @Action             CHAR(1),           -- 'I' = Insert, 'U' = Update
    @EmployeeID         INT            = NULL,
    @EmployeeNumber     NVARCHAR(50)   = NULL, -- Auto-generated on Insert when omitted
    @LoginID            NVARCHAR(50)   = NULL, -- Nullable user link
    @FirstName          NVARCHAR(150),
    @LastName           NVARCHAR(150)  = NULL,
    @DisplayName        NVARCHAR(300)  = NULL,
    @NIC                NVARCHAR(20)   = NULL,
    @DateOfBirth        DATE           = NULL,
    @Gender             NVARCHAR(30)   = NULL,
    @Email              NVARCHAR(256)  = NULL,
    @ContactNumber      NVARCHAR(20)   = NULL,
    @Address            NVARCHAR(500)  = NULL,
    @DepartmentID       INT            = NULL,
    @DesignationID      INT            = NULL,
    @ManagerEmployeeID  INT            = NULL, -- Reporting Manager link
    @EmploymentType     NVARCHAR(50)   = NULL,
    @HireDate           DATE           = NULL,
    @EmploymentStatus   NVARCHAR(50)   = N'Active',
    @IsActive           BIT            = 1,
    @EPFNumber          NVARCHAR(50)   = NULL,
    @ETFNumber          NVARCHAR(50)   = NULL,
    @IsEpfApplicable    BIT            = 1,
    @IsEtfApplicable    BIT            = 1,
    @BSPUserID          NVARCHAR(100)  = NULL,
    @IPAddress          VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @Action           = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @EmployeeNumber   = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@EmployeeNumber, '')))), '');
    SET @LoginID          = NULLIF(LTRIM(RTRIM(ISNULL(@LoginID, ''))), '');
    SET @FirstName        = LTRIM(RTRIM(ISNULL(@FirstName, '')));
    SET @LastName         = NULLIF(LTRIM(RTRIM(ISNULL(@LastName, ''))), '');
    SET @DisplayName      = NULLIF(LTRIM(RTRIM(ISNULL(@DisplayName, ''))), '');
    SET @NIC              = NULLIF(LTRIM(RTRIM(ISNULL(@NIC, ''))), '');
    SET @Gender           = NULLIF(LTRIM(RTRIM(ISNULL(@Gender, ''))), '');
    SET @Email            = NULLIF(LTRIM(RTRIM(ISNULL(@Email, ''))), '');
    SET @ContactNumber    = NULLIF(LTRIM(RTRIM(ISNULL(@ContactNumber, ''))), '');
    SET @Address          = NULLIF(LTRIM(RTRIM(ISNULL(@Address, ''))), '');
    SET @EmploymentType   = NULLIF(LTRIM(RTRIM(ISNULL(@EmploymentType, ''))), '');
    SET @EmploymentStatus = ISNULL(NULLIF(LTRIM(RTRIM(@EmploymentStatus)), ''), N'Active');
    SET @EPFNumber        = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@EPFNumber, '')))), '');
    SET @ETFNumber        = NULLIF(UPPER(LTRIM(RTRIM(ISNULL(@ETFNumber, '')))), '');
    SET @BSPUserID        = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress        = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    IF @DepartmentID < 0       SET @DepartmentID = NULL;
    IF @DesignationID < 0      SET @DesignationID = NULL;
    IF @ManagerEmployeeID < 0  SET @ManagerEmployeeID = NULL;

    -- Prevent self-referential reporting manager
    IF @Action = 'U' AND @EmployeeID IS NOT NULL AND @ManagerEmployeeID = @EmployeeID
    BEGIN
        RAISERROR(N'An employee cannot be designated as their own reporting manager.', 16, 1);
        RETURN;
    END

    -- Prevent circular reporting chains and fail-closed on depth > 50
    IF @Action = 'U' AND @EmployeeID IS NOT NULL AND @ManagerEmployeeID IS NOT NULL
    BEGIN
        DECLARE @IsCircularManager BIT = 0;
        DECLARE @ManagerDepthExceeded BIT = 0;

        ;WITH ReportingChain AS (
            SELECT [EmployeeID], [ManagerEmployeeID], 1 AS [Depth],
                   CAST(CONCAT('/', @EmployeeID, '/', @ManagerEmployeeID, '/') AS VARCHAR(MAX)) AS [Path],
                   0 AS [CycleDetected]
            FROM [dbo].[GP_Employees]
            WHERE [EmployeeID] = @ManagerEmployeeID

            UNION ALL

            SELECT e.[EmployeeID], e.[ManagerEmployeeID], rc.[Depth] + 1,
                   CAST(CONCAT(rc.[Path], e.[EmployeeID], '/') AS VARCHAR(MAX)),
                   CASE WHEN rc.[Path] LIKE '%/' + CAST(e.[EmployeeID] AS VARCHAR(20)) + '/%' THEN 1 ELSE 0 END
            FROM [dbo].[GP_Employees] e
            INNER JOIN ReportingChain rc ON e.[EmployeeID] = rc.[ManagerEmployeeID]
            WHERE rc.[Depth] < 50 AND rc.[CycleDetected] = 0
        )
        SELECT
            @IsCircularManager = MAX(CASE WHEN [EmployeeID] = @EmployeeID OR [CycleDetected] = 1 THEN 1 ELSE 0 END),
            @ManagerDepthExceeded = MAX(CASE WHEN [Depth] >= 50 THEN 1 ELSE 0 END)
        FROM ReportingChain;

        IF @IsCircularManager = 1
        BEGIN
            RAISERROR(N'Circular reporting relationship detected. An employee cannot report to someone who already reports to them directly or indirectly.', 16, 1);
            RETURN;
        END

        IF @ManagerDepthExceeded = 1
        BEGIN
            RAISERROR(N'Reporting hierarchy exceeds the maximum supported depth of 50.', 16, 1);
            RETURN;
        END
    END

    -- Prevent deactivating an employee who is active manager or department head
    IF @Action = 'U' AND @EmployeeID IS NOT NULL AND @IsActive = 0
    BEGIN
        DECLARE @SubCountU INT;
        SELECT @SubCountU = COUNT(*)
        FROM [dbo].[GP_Employees]
        WHERE [ManagerEmployeeID] = @EmployeeID AND [IsActive] = 1;

        IF @SubCountU > 0
        BEGIN
            RAISERROR(N'Cannot deactivate employee %d. They are currently the active reporting manager for %d active employee(s). Reassign subordinates first.', 16, 1, @EmployeeID, @SubCountU);
            RETURN;
        END

        DECLARE @DeptHeadCountU INT;
        SELECT @DeptHeadCountU = COUNT(*)
        FROM [dbo].[GP_Departments]
        WHERE [DepartmentHeadID] = @EmployeeID AND [IsActive] = 1;

        IF @DeptHeadCountU > 0
        BEGIN
            RAISERROR(N'Cannot deactivate employee %d. They are currently the active department head for %d active department(s). Reassign department head first.', 16, 1, @EmployeeID, @DeptHeadCountU);
            RETURN;
        END
    END

    -- Prevent changing or removing department of an active department head
    IF @Action = 'U' AND @EmployeeID IS NOT NULL
    BEGIN
        DECLARE @CurrentHeadDeptID INT;
        SELECT TOP 1 @CurrentHeadDeptID = [DepartmentID]
        FROM [dbo].[GP_Departments]
        WHERE [DepartmentHeadID] = @EmployeeID AND [IsActive] = 1;

        IF @CurrentHeadDeptID IS NOT NULL AND (@DepartmentID IS NULL OR @DepartmentID <> @CurrentHeadDeptID)
        BEGIN
            RAISERROR(N'Cannot reassign or remove department for employee %d. They are currently the active department head for Department ID %d. Reassign or remove department head first.', 16, 1, @EmployeeID, @CurrentHeadDeptID);
            RETURN;
        END
    END

    -- Compute DisplayName if not provided
    IF @DisplayName IS NULL
    BEGIN
        SET @DisplayName = LTRIM(RTRIM(@FirstName + ' ' + ISNULL(@LastName, '')));
    END

    -- ------------------------------------------------------------------------
    -- Validation common to both Insert and Update
    -- ------------------------------------------------------------------------
    IF @Action NOT IN ('I', 'U')
    BEGIN
        RAISERROR(N'Invalid Action parameter. Must be ''I'' (Insert) or ''U'' (Update).', 16, 1);
        RETURN;
    END

    IF @Action = 'U' AND @EmployeeNumber IS NULL
    BEGIN
        SELECT @EmployeeNumber = [EmployeeNumber]
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @EmployeeID;
    END

    IF @EPFNumber IS NOT NULL
    BEGIN
        IF LEN(@EPFNumber) < 2 OR LEN(@EPFNumber) > 30 OR @EPFNumber LIKE '%[^A-Z0-9/-]%'
        BEGIN
            RAISERROR(N'EPF Number must be 2 to 30 alphanumeric characters (letters, numbers, hyphen, or slash).', 16, 1);
            RETURN;
        END

        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees]
            WHERE [EPFNumber] = @EPFNumber
              AND (@Action = 'I' OR [EmployeeID] <> @EmployeeID)
        )
        BEGIN
            RAISERROR(N'EPF Number ''%s'' is already assigned to another employee.', 16, 1, @EPFNumber);
            RETURN;
        END
    END

    IF LEN(@FirstName) = 0
    BEGIN
        RAISERROR(N'First Name is required.', 16, 1);
        RETURN;
    END

    -- Validate user link if provided
    IF @LoginID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Users] WHERE [LoginID] = @LoginID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'The selected user (LoginID: %s) does not exist or is inactive.', 16, 1, @LoginID);
            RETURN;
        END

        -- Check that user is not already linked to another employee
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees]
            WHERE [LoginID] = @LoginID
              AND (@Action = 'I' OR [EmployeeID] <> @EmployeeID)
        )
        BEGIN
            RAISERROR(N'User (LoginID: %s) is already linked to another employee profile.', 16, 1, @LoginID);
            RETURN;
        END
    END

    -- Validate Department if provided
    IF @DepartmentID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @DepartmentID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'Department (ID: %d) does not exist or is inactive.', 16, 1, @DepartmentID);
            RETURN;
        END
    END

    -- Validate Designation if provided
    IF @DesignationID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Designations] WHERE [DesignationID] = @DesignationID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'Designation (ID: %d) does not exist or is inactive.', 16, 1, @DesignationID);
            RETURN;
        END
    END

    -- Validate Reporting Manager if provided
    IF @ManagerEmployeeID IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @ManagerEmployeeID AND [IsActive] = 1)
        BEGIN
            RAISERROR(N'The selected reporting manager (EmployeeID: %d) does not exist or is inactive.', 16, 1, @ManagerEmployeeID);
            RETURN;
        END
    END

    DECLARE @AuditNarration NVARCHAR(MAX);

    -- ========================================================================
    -- ACTION: 'I' (INSERT)
    -- ========================================================================
    IF @Action = 'I'
    BEGIN
        -- Auto-generate internal EmployeeNumber when omitted
        IF @EmployeeNumber IS NULL
        BEGIN
            DECLARE @NextEmpSeq INT = 1;
            SELECT @NextEmpSeq = ISNULL(MAX(TRY_CAST(SUBSTRING([EmployeeNumber], 4, 20) AS INT)), 0) + 1
            FROM [dbo].[GP_Employees] WITH (UPDLOCK, HOLDLOCK)
            WHERE [EmployeeNumber] LIKE 'EMP[0-9]%'
              AND [EmployeeNumber] NOT LIKE '%[^0-9]%'
              AND SUBSTRING([EmployeeNumber], 4, 20) NOT LIKE '%[^0-9]%';

            IF @NextEmpSeq < 1 SET @NextEmpSeq = 1;
            SET @EmployeeNumber = N'EMP' + RIGHT('00000' + CAST(@NextEmpSeq AS NVARCHAR(10)), 5);

            WHILE EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] = @EmployeeNumber)
            BEGIN
                SET @NextEmpSeq = @NextEmpSeq + 1;
                SET @EmployeeNumber = N'EMP' + RIGHT('00000' + CAST(@NextEmpSeq AS NVARCHAR(10)), 5);
            END
        END

        -- Reject duplicate employee number
        IF EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeNumber] = @EmployeeNumber)
        BEGIN
            RAISERROR(N'Employee Number ''%s'' is already assigned to another employee.', 16, 1, @EmployeeNumber);
            RETURN;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            INSERT INTO [dbo].[GP_Employees]
            (
                [EmployeeNumber],
                [LoginID],
                [FirstName],
                [LastName],
                [DisplayName],
                [NIC],
                [DateOfBirth],
                [Gender],
                [Email],
                [ContactNumber],
                [Address],
                [DepartmentID],
                [DesignationID],
                [ManagerEmployeeID],
                [EmploymentType],
                [HireDate],
                [EmploymentStatus],
                [IsActive],
                [EPFNumber],
                [ETFNumber],
                [IsEpfApplicable],
                [IsEtfApplicable],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES
            (
                @EmployeeNumber,
                @LoginID,
                @FirstName,
                @LastName,
                @DisplayName,
                @NIC,
                @DateOfBirth,
                @Gender,
                @Email,
                @ContactNumber,
                @Address,
                @DepartmentID,
                @DesignationID,
                @ManagerEmployeeID,
                @EmploymentType,
                ISNULL(@HireDate, CAST(GETDATE() AS DATE)),
                @EmploymentStatus,
                ISNULL(@IsActive, 1),
                @EPFNumber,
                @ETFNumber,
                ISNULL(@IsEpfApplicable, 1),
                ISNULL(@IsEtfApplicable, 1),
                GETDATE(),
                @BSPUserID
            );

            SET @EmployeeID = SCOPE_IDENTITY();

            -- Audit: INSERT_EMPLOYEE
            SET @AuditNarration = N'Created employee profile: ' + @DisplayName + N' (Number: ' + @EmployeeNumber + ISNULL(N', Linked User: ' + @LoginID, N', No User Link') + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Employees',
                @RecordId   = @EmployeeID,
                @ActionType = 'INSERT_EMPLOYEE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @EmployeeID     AS [EmployeeID],
                @EmployeeNumber AS [EmployeeNumber],
                @EPFNumber      AS [EPFNumber],
                @DisplayName    AS [DisplayName],
                'Employee profile created successfully' AS [Message];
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
        IF @EmployeeID IS NULL OR @EmployeeID <= 0
        BEGIN
            RAISERROR(N'EmployeeID is required for update action.', 16, 1);
            RETURN;
        END

        -- Confirm employee exists and preserve historical EmployeeNumber
        DECLARE @ExistingEmpNum NVARCHAR(50), @OldEPFNumber NVARCHAR(50);
        SELECT @ExistingEmpNum = [EmployeeNumber], @OldEPFNumber = [EPFNumber]
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @EmployeeID;

        IF @ExistingEmpNum IS NULL
        BEGIN
            RAISERROR(N'Employee with ID %d does not exist.', 16, 1, @EmployeeID);
            RETURN;
        END

        SET @EmployeeNumber = @ExistingEmpNum;

        -- Reject duplicate employee number assigned to another employee
        IF EXISTS (
            SELECT 1 FROM [dbo].[GP_Employees]
            WHERE [EmployeeNumber] = @EmployeeNumber
              AND [EmployeeID] <> @EmployeeID
        )
        BEGIN
            RAISERROR(N'Employee Number ''%s'' is already assigned to another employee.', 16, 1, @EmployeeNumber);
            RETURN;
        END

        BEGIN TRY
            BEGIN TRANSACTION;

            UPDATE [dbo].[GP_Employees]
            SET 
                [EmployeeNumber]   = @EmployeeNumber,
                [LoginID]          = @LoginID,
                [FirstName]        = @FirstName,
                [LastName]         = @LastName,
                [DisplayName]      = @DisplayName,
                [NIC]              = @NIC,
                [DateOfBirth]      = @DateOfBirth,
                [Gender]           = @Gender,
                [Email]            = @Email,
                [ContactNumber]    = @ContactNumber,
                [Address]          = @Address,
                [DepartmentID]     = @DepartmentID,
                [DesignationID]    = @DesignationID,
                [ManagerEmployeeID]= @ManagerEmployeeID,
                [EmploymentType]   = @EmploymentType,
                [HireDate]         = ISNULL(@HireDate, [HireDate]),
                [EmploymentStatus] = @EmploymentStatus,
                [IsActive]         = ISNULL(@IsActive, [IsActive]),
                [EPFNumber]        = @EPFNumber,
                [ETFNumber]        = @ETFNumber,
                [IsEpfApplicable]  = ISNULL(@IsEpfApplicable, [IsEpfApplicable]),
                [IsEtfApplicable]  = ISNULL(@IsEtfApplicable, [IsEtfApplicable]),
                [UpdatedDate]      = GETDATE(),
                [UpdatedBy]        = @BSPUserID
            WHERE [EmployeeID] = @EmployeeID;

            -- Audit: UPDATE_EMPLOYEE (explicitly tracking EPFNumber changes)
            DECLARE @EpfAuditNote NVARCHAR(300) = CASE
                WHEN ISNULL(@OldEPFNumber, N'') <> ISNULL(@EPFNumber, N'')
                    THEN N', EPF Number: ' + ISNULL(@OldEPFNumber, N'(none)') + N' -> ' + ISNULL(@EPFNumber, N'(none)')
                ELSE N''
            END;
            DECLARE @OldAuditVals NVARCHAR(300) = CASE WHEN ISNULL(@OldEPFNumber, N'') <> ISNULL(@EPFNumber, N'') THEN N'EPFNumber=' + ISNULL(@OldEPFNumber, N'NULL') ELSE NULL END;
            DECLARE @NewAuditVals NVARCHAR(300) = CASE WHEN ISNULL(@OldEPFNumber, N'') <> ISNULL(@EPFNumber, N'') THEN N'EPFNumber=' + ISNULL(@EPFNumber, N'NULL') ELSE NULL END;

            SET @AuditNarration = N'Updated employee profile: ' + @DisplayName + N' (Number: ' + @EmployeeNumber + ISNULL(N', Linked User: ' + @LoginID, N', No User Link') + @EpfAuditNote + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Employees',
                @RecordId   = @EmployeeID,
                @ActionType = 'UPDATE_EMPLOYEE',
                @OldValues  = @OldAuditVals,
                @NewValues  = @NewAuditVals,
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @EmployeeID     AS [EmployeeID],
                @EmployeeNumber AS [EmployeeNumber],
                @EPFNumber      AS [EPFNumber],
                @DisplayName    AS [DisplayName],
                'Employee profile updated successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END
END
GO
PRINT 'Created stored procedure: [dbo].[InsertOrUpdateEmployee]';
GO

-- ============================================================================
-- 3. [dbo].[GetEmployeeList]
-- Retrieves employee records with filters and joined department & user info.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeList]
(
    @DepartmentID   INT            = NULL,
    @DesignationID  INT            = NULL,
    @SearchTerm     NVARCHAR(100)  = NULL,
    @IsActive       BIT            = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchTerm = NULLIF(LTRIM(RTRIM(ISNULL(@SearchTerm, ''))), '');

    SELECT 
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[LoginID],
        u.[UserName],
        e.[FirstName],
        e.[LastName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [DisplayName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [FullName],
        e.[NIC],
        CONVERT(VARCHAR(10), e.[DateOfBirth], 120) AS [DateOfBirth],
        e.[Gender],
        e.[Email],
        e.[ContactNumber],
        e.[Address],
        e.[DepartmentID],
        d.[DepartmentName],
        d.[DepartmentCode],
        e.[DesignationID],
        des.[DesignationName],
        e.[ManagerEmployeeID],
        m.[EmployeeNumber] AS [ManagerEmployeeNumber],
        ISNULL(NULLIF(LTRIM(RTRIM(m.[DisplayName])), ''), CONCAT(m.[FirstName], ' ', ISNULL(m.[LastName], ''))) AS [ManagerName],
        e.[EmploymentType],
        CONVERT(VARCHAR(10), e.[HireDate], 120) AS [HireDate],
        e.[EmploymentStatus],
        e.[IsActive],
        e.[EPFNumber],
        e.[ETFNumber],
        ISNULL(e.[IsEpfApplicable], 1) AS [IsEpfApplicable],
        ISNULL(e.[IsEtfApplicable], 1) AS [IsEtfApplicable],
        CONVERT(VARCHAR(20), e.[CreatedDate], 120) AS [CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN e.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE e.[CreatedBy] END, 'System') AS [CreatedBy],
        CONVERT(VARCHAR(20), e.[UpdatedDate], 120) AS [UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN e.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE e.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Users] u
        ON e.[LoginID] = u.[LoginID]
    LEFT JOIN [dbo].[GP_Departments] d
        ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des
        ON e.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_Employees] m
        ON e.[ManagerEmployeeID] = m.[EmployeeID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON e.[CreatedBy] = cu.[LoginID] OR e.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON e.[UpdatedBy] = uu.[LoginID] OR e.[UpdatedBy] = uu.[UserName]
    WHERE (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@DesignationID IS NULL OR e.[DesignationID] = @DesignationID)
      AND (@IsActive IS NULL OR e.[IsActive] = @IsActive)
      AND (
          @SearchTerm IS NULL 
          OR e.[EmployeeNumber] LIKE '%' + @SearchTerm + '%'
          OR e.[FirstName]      LIKE '%' + @SearchTerm + '%'
          OR e.[LastName]       LIKE '%' + @SearchTerm + '%'
          OR e.[DisplayName]    LIKE '%' + @SearchTerm + '%'
          OR u.[UserName]       LIKE '%' + @SearchTerm + '%'
          OR d.[DepartmentName] LIKE '%' + @SearchTerm + '%'
      )
    ORDER BY e.[EmployeeNumber] ASC;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeList]';
GO

-- ============================================================================
-- 4. [dbo].[GetEmployeeById]
-- Retrieves a single employee record by primary key.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeById]
(
    @EmployeeID INT
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        RAISERROR(N'Valid EmployeeID is required.', 16, 1);
        RETURN;
    END

    SELECT 
        e.[EmployeeID],
        e.[EmployeeNumber],
        e.[LoginID],
        u.[UserName],
        e.[FirstName],
        e.[LastName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [DisplayName],
        ISNULL(NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''), CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))) AS [FullName],
        e.[NIC],
        CONVERT(VARCHAR(10), e.[DateOfBirth], 120) AS [DateOfBirth],
        e.[Gender],
        e.[Email],
        e.[ContactNumber],
        e.[Address],
        e.[DepartmentID],
        d.[DepartmentName],
        d.[DepartmentCode],
        e.[DesignationID],
        des.[DesignationName],
        e.[ManagerEmployeeID],
        m.[EmployeeNumber] AS [ManagerEmployeeNumber],
        ISNULL(NULLIF(LTRIM(RTRIM(m.[DisplayName])), ''), CONCAT(m.[FirstName], ' ', ISNULL(m.[LastName], ''))) AS [ManagerName],
        e.[EmploymentType],
        CONVERT(VARCHAR(10), e.[HireDate], 120) AS [HireDate],
        e.[EmploymentStatus],
        e.[IsActive],
        e.[EPFNumber],
        e.[ETFNumber],
        ISNULL(e.[IsEpfApplicable], 1) AS [IsEpfApplicable],
        ISNULL(e.[IsEtfApplicable], 1) AS [IsEtfApplicable],
        CONVERT(VARCHAR(20), e.[CreatedDate], 120) AS [CreatedDate],
        COALESCE(cu.[UserName], cu.[DisplayName], CASE WHEN e.[CreatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE e.[CreatedBy] END, 'System') AS [CreatedBy],
        CONVERT(VARCHAR(20), e.[UpdatedDate], 120) AS [UpdatedDate],
        COALESCE(uu.[UserName], uu.[DisplayName], CASE WHEN e.[UpdatedBy] LIKE '________-____-____-____-____________' THEN 'System' ELSE e.[UpdatedBy] END, 'System') AS [UpdatedBy]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Users] u
        ON e.[LoginID] = u.[LoginID]
    LEFT JOIN [dbo].[GP_Departments] d
        ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des
        ON e.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_Employees] m
        ON e.[ManagerEmployeeID] = m.[EmployeeID]
    LEFT JOIN [dbo].[GP_Users] cu
        ON e.[CreatedBy] = cu.[LoginID] OR e.[CreatedBy] = cu.[UserName]
    LEFT JOIN [dbo].[GP_Users] uu
        ON e.[UpdatedBy] = uu.[LoginID] OR e.[UpdatedBy] = uu.[UserName]
    WHERE e.[EmployeeID] = @EmployeeID;
END
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeById]';
GO

-- ============================================================================
-- 5. [dbo].[UpdateEmployeeStatus]
-- Activates or deactivates an employee profile (Soft toggle)
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[UpdateEmployeeStatus]
(
    @EmployeeID INT,
    @IsActive   BIT,
    @BSPUserID  NVARCHAR(100) = NULL,
    @IPAddress  VARCHAR(50)   = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @EmployeeID IS NULL OR @EmployeeID <= 0
    BEGIN
        RAISERROR(N'Valid EmployeeID is required.', 16, 1);
        RETURN;
    END

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
    BEGIN
        RAISERROR(N'Employee with ID %d does not exist.', 16, 1, @EmployeeID);
        RETURN;
    END

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, 'System')));
    SET @IPAddress = NULLIF(LTRIM(RTRIM(ISNULL(@IPAddress, ''))), '');

    DECLARE @EmpName NVARCHAR(300);
    SELECT @EmpName = ISNULL([DisplayName], [FirstName]) FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID;

    IF @IsActive = 0
    BEGIN
        -- Block deactivation if employee is active reporting manager for active subordinates
        DECLARE @ActiveSubCount INT;
        SELECT @ActiveSubCount = COUNT(*)
        FROM [dbo].[GP_Employees]
        WHERE [ManagerEmployeeID] = @EmployeeID AND [IsActive] = 1;

        IF @ActiveSubCount > 0
        BEGIN
            RAISERROR(N'Cannot deactivate employee %d. They are currently the active reporting manager for %d active employee(s). Reassign subordinates first.', 16, 1, @EmployeeID, @ActiveSubCount);
            RETURN;
        END

        -- Block deactivation if employee is active department head for an active department
        DECLARE @ActiveDeptHeadCount INT;
        SELECT @ActiveDeptHeadCount = COUNT(*)
        FROM [dbo].[GP_Departments]
        WHERE [DepartmentHeadID] = @EmployeeID AND [IsActive] = 1;

        IF @ActiveDeptHeadCount > 0
        BEGIN
            RAISERROR(N'Cannot deactivate employee %d. They are currently the active department head for %d active department(s). Reassign department head first.', 16, 1, @EmployeeID, @ActiveDeptHeadCount);
            RETURN;
        END
    END

    DECLARE @AuditAction VARCHAR(30);
    DECLARE @AuditNarration NVARCHAR(MAX);

    IF @IsActive = 1
    BEGIN
        DECLARE @EmpDeptID INT;
        DECLARE @EmpMgrID INT;
        SELECT @EmpDeptID = [DepartmentID], @EmpMgrID = [ManagerEmployeeID]
        FROM [dbo].[GP_Employees]
        WHERE [EmployeeID] = @EmployeeID;

        IF @EmpDeptID IS NOT NULL AND EXISTS (SELECT 1 FROM [dbo].[GP_Departments] WHERE [DepartmentID] = @EmpDeptID AND [IsActive] = 0)
        BEGIN
            RAISERROR(N'Cannot activate employee %d. Their assigned department (ID %d) is inactive. Activate or reassign the department first.', 16, 1, @EmployeeID, @EmpDeptID);
            RETURN;
        END

        IF @EmpMgrID IS NOT NULL AND EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmpMgrID AND [IsActive] = 0)
        BEGIN
            RAISERROR(N'Cannot activate employee %d. Their reporting manager (ID %d) is inactive. Activate or reassign reporting manager first.', 16, 1, @EmployeeID, @EmpMgrID);
            RETURN;
        END

        SET @AuditAction = 'ACTIVATE_EMPLOYEE';
        SET @AuditNarration = N'Activated employee profile: ' + @EmpName;
    END
    ELSE
    BEGIN
        SET @AuditAction = 'DEACTIVATE_EMPLOYEE';
        SET @AuditNarration = N'Deactivated employee profile: ' + @EmpName;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE [dbo].[GP_Employees]
        SET 
            [IsActive]    = @IsActive,
            [UpdatedDate] = GETDATE(),
            [UpdatedBy]   = @BSPUserID
        WHERE [EmployeeID] = @EmployeeID;

        EXEC [dbo].[usp_InsertAuditTrail]
            @TableName  = N'GP_Employees',
            @RecordId   = @EmployeeID,
            @ActionType = @AuditAction,
            @Module     = N'Human Resources',
            @Narration  = @AuditNarration,
            @UserId     = @BSPUserID,
            @IPAddress  = @IPAddress;

        COMMIT TRANSACTION;

        SELECT 
            @EmployeeID AS [EmployeeID],
            @IsActive   AS [IsActive],
            CASE WHEN @IsActive = 1 
                THEN 'Employee activated successfully' 
                ELSE 'Employee deactivated successfully' 
            END AS [Message];
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
PRINT 'Created stored procedure: [dbo].[UpdateEmployeeStatus]';
GO

-- ============================================================================
-- 6. [dbo].[GetDesignationLookup]
-- Quick active designations lookup for dropdowns.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDesignationLookup]
(
    @DepartmentID INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF OBJECT_ID(N'[dbo].[GP_Designations]', N'U') IS NOT NULL
    BEGIN
        SELECT 
            d.[DesignationID],
            ISNULL(d.[DesignationCode], 'DES' + CAST(d.[DesignationID] AS VARCHAR(10))) AS [DesignationCode],
            d.[DesignationName],
            d.[DepartmentID],
            d.[IsActive]
        FROM [dbo].[GP_Designations] d
        WHERE d.[IsActive] = 1
          AND (@DepartmentID IS NULL OR d.[DepartmentID] = @DepartmentID)
        ORDER BY d.[DesignationName] ASC
    END
    ELSE
    BEGIN
        SELECT 
            CAST(0 AS INT)            AS [DesignationID],
            CAST('' AS NVARCHAR(50))  AS [DesignationCode],
            CAST('' AS NVARCHAR(200)) AS [DesignationName],
            CAST(NULL AS INT)         AS [DepartmentID],
            CAST(1 AS BIT)            AS [IsActive]
        WHERE 1 = 0;
    END
END
GO
PRINT 'Created stored procedure: [dbo].[GetDesignationLookup]';
GO

PRINT '>>> All Employee Management Stored Procedures deployed successfully.';
GO
