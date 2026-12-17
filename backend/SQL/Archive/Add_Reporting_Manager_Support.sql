-- ============================================================================
-- Script: Add_Reporting_Manager_Support.sql
-- Description: Adds full support for Reporting Manager (ManagerEmployeeID)
--              in GP_Employees, updating InsertOrUpdateEmployee, GetEmployeeList,
--              and GetEmployeeById stored procedures.
-- ============================================================================

USE [GroupProject];
GO

SET NOCOUNT ON;

-- 1. Ensure ManagerEmployeeID column exists in GP_Employees
IF NOT EXISTS (
    SELECT 1 FROM sys.columns 
    WHERE object_id = OBJECT_ID(N'[dbo].[GP_Employees]') 
      AND name = 'ManagerEmployeeID'
)
BEGIN
    ALTER TABLE [dbo].[GP_Employees] ADD [ManagerEmployeeID] INT NULL;
    PRINT 'Added [ManagerEmployeeID] column to [dbo].[GP_Employees].';
END
GO

-- 2. Update [dbo].[InsertOrUpdateEmployee] with @ManagerEmployeeID parameter
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdateEmployee]
(
    @Action             CHAR(1),           -- 'I' = Insert, 'U' = Update
    @EmployeeID         INT            = NULL,
    @EmployeeNumber     NVARCHAR(50),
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
    @BSPUserID          NVARCHAR(100)  = NULL,
    @IPAddress          VARCHAR(50)    = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Clean inputs
    SET @Action           = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @EmployeeNumber   = UPPER(LTRIM(RTRIM(ISNULL(@EmployeeNumber, ''))));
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

    -- Validation common to both Insert and Update
    IF @Action NOT IN ('I', 'U')
    BEGIN
        RAISERROR(N'Invalid Action parameter. Must be ''I'' (Insert) or ''U'' (Update).', 16, 1);
        RETURN;
    END

    IF LEN(@EmployeeNumber) = 0
    BEGIN
        RAISERROR(N'Employee Number is required.', 16, 1);
        RETURN;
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

    -- ------------------------------------------------------------------------
    -- ACTION: 'I' (INSERT)
    -- ------------------------------------------------------------------------
    IF @Action = 'I'
    BEGIN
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
                GETDATE(),
                @BSPUserID
            );

            SET @EmployeeID = SCOPE_IDENTITY();

            SET @AuditNarration = N'Created new employee: ' + @DisplayName + N' (Number: ' + @EmployeeNumber + ISNULL(N', Linked User: ' + @LoginID, N', No User Link') + N')';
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
                @DisplayName    AS [DisplayName],
                'Employee created successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            DECLARE @ErrMsgI NVARCHAR(4000) = ERROR_MESSAGE();
            RAISERROR(@ErrMsgI, 16, 1);
        END CATCH
    END

    -- ------------------------------------------------------------------------
    -- ACTION: 'U' (UPDATE)
    -- ------------------------------------------------------------------------
    ELSE IF @Action = 'U'
    BEGIN
        IF @EmployeeID IS NULL OR @EmployeeID <= 0
        BEGIN
            RAISERROR(N'EmployeeID is required for update action.', 16, 1);
            RETURN;
        END

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] WHERE [EmployeeID] = @EmployeeID)
        BEGIN
            RAISERROR(N'Employee with ID %d does not exist.', 16, 1, @EmployeeID);
            RETURN;
        END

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
                [EmployeeNumber]    = @EmployeeNumber,
                [LoginID]           = @LoginID,
                [FirstName]         = @FirstName,
                [LastName]          = @LastName,
                [DisplayName]       = @DisplayName,
                [NIC]               = @NIC,
                [DateOfBirth]       = @DateOfBirth,
                [Gender]            = @Gender,
                [Email]             = @Email,
                [ContactNumber]     = @ContactNumber,
                [Address]           = @Address,
                [DepartmentID]      = @DepartmentID,
                [DesignationID]     = @DesignationID,
                [ManagerEmployeeID] = @ManagerEmployeeID,
                [EmploymentType]    = @EmploymentType,
                [HireDate]          = ISNULL(@HireDate, [HireDate]),
                [EmploymentStatus]  = @EmploymentStatus,
                [IsActive]          = ISNULL(@IsActive, [IsActive]),
                [UpdatedDate]       = GETDATE(),
                [UpdatedBy]         = @BSPUserID
            WHERE [EmployeeID] = @EmployeeID;

            SET @AuditNarration = N'Updated employee profile: ' + @DisplayName + N' (Number: ' + @EmployeeNumber + ISNULL(N', Linked User: ' + @LoginID, N', No User Link') + N')';
            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName  = N'GP_Employees',
                @RecordId   = @EmployeeID,
                @ActionType = 'UPDATE_EMPLOYEE',
                @Module     = N'Human Resources',
                @Narration  = @AuditNarration,
                @UserId     = @BSPUserID,
                @IPAddress  = @IPAddress;

            COMMIT TRANSACTION;

            SELECT 
                @EmployeeID     AS [EmployeeID],
                @EmployeeNumber AS [EmployeeNumber],
                @DisplayName    AS [DisplayName],
                'Employee profile updated successfully' AS [Message];
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            DECLARE @ErrMsgU NVARCHAR(4000) = ERROR_MESSAGE();
            RAISERROR(@ErrMsgU, 16, 1);
        END CATCH
    END
END
GO
PRINT 'Updated stored procedure: [dbo].[InsertOrUpdateEmployee]';
GO

-- 3. Update [dbo].[GetEmployeeList] to include Manager details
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
          OR m.[DisplayName]    LIKE '%' + @SearchTerm + '%'
      )
    ORDER BY e.[EmployeeNumber] ASC;
END
GO
PRINT 'Updated stored procedure: [dbo].[GetEmployeeList]';
GO

-- 4. Update [dbo].[GetEmployeeById] to include Manager details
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
PRINT 'Updated stored procedure: [dbo].[GetEmployeeById]';
GO

PRINT 'Applied Add_Reporting_Manager_Support.sql successfully.';
GO
