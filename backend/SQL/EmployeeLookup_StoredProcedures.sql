-- ============================================================================
-- Script Name: EmployeeLookup_StoredProcedures.sql
-- Description: Authoritative stored procedure for Search-and-Select Employee Lookup:
--   dbo.SearchEmployeesLookup
--   (Table schema & legacy column reconciliations reside exclusively in Employee_Table_Setup.sql)
-- Target DB  : GroupProject (SQL Server)
-- Module     : Shared Core / Human Resources & Payroll
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying EmployeeLookup_StoredProcedures.sql...';
PRINT '==================================================================';
GO

-- ============================================================================
-- PROCEDURE: dbo.SearchEmployeesLookup
-- Supports case-insensitive partial search, pagination, and active-only filtering.
-- Returns total record count and total pages via window aggregates for efficient paging.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SearchEmployeesLookup]
    @Search            NVARCHAR(100) = NULL,
    @PageNumber        INT           = 1,
    @PageSize          INT           = 20,
    @ActiveOnly        BIT           = 1,
    @DepartmentID      INT           = NULL,
    @ExcludeEmployeeID INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Clean, normalize and clamp inputs
    SET @Search = NULLIF(LTRIM(RTRIM(ISNULL(@Search, ''))), '');
    SET @PageNumber = CASE WHEN @PageNumber IS NULL OR @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize IS NULL OR @PageSize < 1 THEN 20 ELSE @PageSize END;
    IF @PageSize > 100 SET @PageSize = 100;
    SET @ActiveOnly = ISNULL(@ActiveOnly, 1);

    DECLARE @OffsetRows INT = (@PageNumber - 1) * @PageSize;

    IF @DepartmentID <= 0 SET @DepartmentID = NULL;
    IF @ExcludeEmployeeID <= 0 SET @ExcludeEmployeeID = NULL;

    ;WITH ReportingDescendants AS
    (
        SELECT e.[EmployeeID], 1 AS [Depth],
               CAST(CONCAT('/', @ExcludeEmployeeID, '/', e.[EmployeeID], '/') AS VARCHAR(MAX)) AS [Path],
               CAST(0 AS BIT) AS [CycleDetected]
        FROM [dbo].[GP_Employees] e
        WHERE @ExcludeEmployeeID IS NOT NULL
          AND e.[ManagerEmployeeID] = @ExcludeEmployeeID

        UNION ALL

        SELECT child.[EmployeeID], parent.[Depth] + 1,
               CAST(CONCAT(parent.[Path], child.[EmployeeID], '/') AS VARCHAR(MAX)),
               CAST(CASE WHEN parent.[Path] LIKE '%/' + CAST(child.[EmployeeID] AS VARCHAR(20)) + '/%' THEN 1 ELSE 0 END AS BIT)
        FROM [dbo].[GP_Employees] child
        INNER JOIN ReportingDescendants parent
            ON child.[ManagerEmployeeID] = parent.[EmployeeID]
        WHERE parent.[Depth] < 50
          AND parent.[CycleDetected] = 0
    )
    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        COALESCE(
            NULLIF(LTRIM(RTRIM(e.[DisplayName])), ''),
            NULLIF(LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], '')))), ''),
            'Employee #' + CAST(e.[EmployeeID] AS VARCHAR(10))
        ) AS [EmployeeName],
        e.[FirstName],
        e.[LastName],
        e.[Email],
        e.[DepartmentID],
        ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
        e.[DesignationID],
        ISNULL(des.[DesignationName], 'Unassigned') AS [DesignationName],
        ISNULL(e.[EmploymentStatus], CASE WHEN e.[IsActive] = 1 THEN 'Active' ELSE 'Inactive' END) AS [EmploymentStatus],
        e.[IsActive],
        COUNT(*) OVER() AS [TotalRecords],
        CAST(CEILING(CAST(COUNT(*) OVER() AS FLOAT) / @PageSize) AS INT) AS [TotalPages]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    WHERE (@ActiveOnly = 0 OR e.[IsActive] = 1)
      AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)
      AND (@ExcludeEmployeeID IS NULL OR e.[EmployeeID] <> @ExcludeEmployeeID)
      AND NOT EXISTS
      (
          SELECT 1
          FROM ReportingDescendants rd
          WHERE rd.[EmployeeID] = e.[EmployeeID]
      )
      AND (
          @Search IS NULL
          OR e.[EmployeeNumber] LIKE '%' + @Search + '%'
          OR e.[FirstName] LIKE '%' + @Search + '%'
          OR e.[LastName] LIKE '%' + @Search + '%'
          OR e.[DisplayName] LIKE '%' + @Search + '%'
          OR CONCAT(e.[FirstName], ' ', e.[LastName]) LIKE '%' + @Search + '%'
          OR d.[DepartmentName] LIKE '%' + @Search + '%'
          OR des.[DesignationName] LIKE '%' + @Search + '%'
          OR e.[Email] LIKE '%' + @Search + '%'
          OR e.[LoginID] LIKE '%' + @Search + '%'
      )
    ORDER BY
        e.[EmployeeNumber] ASC,
        e.[EmployeeID] ASC
    OFFSET @OffsetRows ROWS
    FETCH NEXT @PageSize ROWS ONLY
    OPTION (MAXRECURSION 50);
END
GO
PRINT '  + Created procedure dbo.SearchEmployeesLookup';
GO

PRINT '==================================================================';
PRINT 'EmployeeLookup_StoredProcedures.sql deployed successfully.';
PRINT '==================================================================';
GO
