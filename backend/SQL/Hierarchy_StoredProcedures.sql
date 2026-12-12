-- ============================================================================
-- GroupProject Database - Organization & Employee Hierarchy Stored Procedures
-- Script: backend/SQL/Hierarchy_StoredProcedures.sql
-- Description: Canonical procedures for Department and Employee reporting hierarchy,
--              graph traversal, cycle detection, node details, and integrity analysis.
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> Initializing Organization & Employee Hierarchy Stored Procedures...';
GO

-- ============================================================================
-- 1. [dbo].[GetDepartmentHierarchy]
-- Returns deterministic department tree with path-based cycle detection,
-- depth protection, head details, employee counts, and child counts.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetDepartmentHierarchy]
    @RootDepartmentID   INT             = NULL,
    @IncludeInactive    BIT             = 0,
    @MaximumDepth       INT             = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @MaximumDepth IS NULL OR @MaximumDepth < 1 SET @MaximumDepth = 50;

    -- Temporary table to hold traversed hierarchy
    CREATE TABLE #DeptHierarchy (
        [DepartmentID]          INT NOT NULL,
        [DepartmentCode]        NVARCHAR(50) NOT NULL,
        [DepartmentName]        NVARCHAR(200) NOT NULL,
        [Description]           NVARCHAR(500) NULL,
        [ParentDepartmentID]    INT NULL,
        [ParentDepartmentName]  NVARCHAR(200) NULL,
        [HierarchyLevel]        INT NOT NULL,
        [SortPath]              VARCHAR(800) NOT NULL,
        [VisitedPath]           VARCHAR(MAX) NOT NULL,
        [IsActive]              BIT NOT NULL,
        [DepartmentHeadID]      INT NULL,
        [CycleDetected]         BIT NOT NULL,
        [IntegrityWarning]      NVARCHAR(500) NULL
    );

    -- Anchor + Recursive CTE
    ;WITH DeptCTE AS (
        -- Anchor member: root departments (no parent, self-parent, or invalid parent)
        SELECT
            d.[DepartmentID],
            d.[DepartmentCode],
            d.[DepartmentName],
            d.[Description],
            d.[ParentDepartmentID],
            CAST(NULL AS NVARCHAR(200)) AS [ParentDepartmentName],
            1 AS [HierarchyLevel],
            CAST(RIGHT('0000000000' + CAST(d.[DepartmentID] AS VARCHAR(10)), 10) AS VARCHAR(800)) AS [SortPath],
            CAST('/' + CAST(d.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [VisitedPath],
            d.[IsActive],
            d.[DepartmentHeadID],
            CASE
                WHEN d.[ParentDepartmentID] = d.[DepartmentID] THEN CAST(1 AS BIT)
                ELSE CAST(0 AS BIT)
            END AS [CycleDetected],
            CASE
                WHEN d.[ParentDepartmentID] = d.[DepartmentID] THEN CAST('Department cannot be its own parent.' AS NVARCHAR(500))
                WHEN d.[ParentDepartmentID] IS NOT NULL AND d.[ParentDepartmentID] > 0 
                     AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] p WHERE p.[DepartmentID] = d.[ParentDepartmentID])
                     THEN CAST('Orphaned department: referenced parent department does not exist.' AS NVARCHAR(500))
                ELSE NULL
            END AS [IntegrityWarning]
        FROM [dbo].[GP_Departments] d
        WHERE (@IncludeInactive = 1 OR d.[IsActive] = 1)
          AND (
            (@RootDepartmentID IS NOT NULL AND d.[DepartmentID] = @RootDepartmentID)
            OR
            (@RootDepartmentID IS NULL AND (
                d.[ParentDepartmentID] IS NULL
                OR d.[ParentDepartmentID] = 0
                OR d.[ParentDepartmentID] = d.[DepartmentID]
                OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] p WHERE p.[DepartmentID] = d.[ParentDepartmentID])
            ))
          )

        UNION ALL

        -- Recursive member: child departments
        SELECT
            child.[DepartmentID],
            child.[DepartmentCode],
            child.[DepartmentName],
            child.[Description],
            child.[ParentDepartmentID],
            parent.[DepartmentName] AS [ParentDepartmentName],
            parent.[HierarchyLevel] + 1 AS [HierarchyLevel],
            CAST(parent.[SortPath] + '/' + RIGHT('0000000000' + CAST(child.[DepartmentID] AS VARCHAR(10)), 10) AS VARCHAR(800)) AS [SortPath],
            CAST(parent.[VisitedPath] + CAST(child.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [VisitedPath],
            child.[IsActive],
            child.[DepartmentHeadID],
            CASE
                WHEN CHARINDEX('/' + CAST(child.[DepartmentID] AS VARCHAR(10)) + '/', parent.[VisitedPath]) > 0 THEN CAST(1 AS BIT)
                ELSE CAST(0 AS BIT)
            END AS [CycleDetected],
            CASE
                WHEN CHARINDEX('/' + CAST(child.[DepartmentID] AS VARCHAR(10)) + '/', parent.[VisitedPath]) > 0 
                     THEN CAST('Circular department parent reference detected.' AS NVARCHAR(500))
                WHEN parent.[HierarchyLevel] + 1 >= @MaximumDepth 
                     THEN CAST('Maximum department hierarchy depth limit reached.' AS NVARCHAR(500))
                ELSE NULL
            END AS [IntegrityWarning]
        FROM [dbo].[GP_Departments] child
        INNER JOIN DeptCTE parent ON child.[ParentDepartmentID] = parent.[DepartmentID]
        WHERE (@IncludeInactive = 1 OR child.[IsActive] = 1)
          AND parent.[HierarchyLevel] < @MaximumDepth
          AND parent.[CycleDetected] = 0
    )
    INSERT INTO #DeptHierarchy
    SELECT
        [DepartmentID], [DepartmentCode], [DepartmentName], [Description],
        [ParentDepartmentID], [ParentDepartmentName], [HierarchyLevel],
        [SortPath], [VisitedPath], [IsActive], [DepartmentHeadID],
        [CycleDetected], [IntegrityWarning]
    FROM DeptCTE;

    -- Capture any unvisited departments trapped in circular reference chains without a root
    IF @RootDepartmentID IS NULL
    BEGIN
        INSERT INTO #DeptHierarchy (
            [DepartmentID], [DepartmentCode], [DepartmentName], [Description],
            [ParentDepartmentID], [ParentDepartmentName], [HierarchyLevel],
            [SortPath], [VisitedPath], [IsActive], [DepartmentHeadID],
            [CycleDetected], [IntegrityWarning]
        )
        SELECT
            d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName], d.[Description],
            d.[ParentDepartmentID], p.[DepartmentName], 1,
            CAST('9999999999/' + RIGHT('0000000000' + CAST(d.[DepartmentID] AS VARCHAR(10)), 10) AS VARCHAR(800)),
            CAST('/' + CAST(d.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
            d.[IsActive], d.[DepartmentHeadID],
            CAST(1 AS BIT),
            CAST('Circular department parent reference detected (disconnected cycle).' AS NVARCHAR(500))
        FROM [dbo].[GP_Departments] d
        LEFT JOIN [dbo].[GP_Departments] p ON d.[ParentDepartmentID] = p.[DepartmentID]
        WHERE (@IncludeInactive = 1 OR d.[IsActive] = 1)
          AND d.[DepartmentID] NOT IN (SELECT [DepartmentID] FROM #DeptHierarchy);
    END

    -- Final projection with aggregated counts and department head metadata
    SELECT
        dh.[DepartmentID],
        dh.[DepartmentCode],
        dh.[DepartmentName],
        dh.[Description],
        dh.[ParentDepartmentID],
        dh.[ParentDepartmentName],
        dh.[HierarchyLevel],
        dh.[SortPath],
        dh.[IsActive],
        dh.[DepartmentHeadID],
        head.[EmployeeNumber] AS [DepartmentHeadEmployeeNumber],
        head.[DisplayName]    AS [DepartmentHeadName],
        des.[DesignationName] AS [DepartmentHeadDesignation],
        head.[IsActive]       AS [DepartmentHeadIsActive],
        ISNULL(empCount.[ActiveEmployeeCount], 0) AS [ActiveEmployeeCount],
        ISNULL(childCount.[ChildDepartmentCount], 0) AS [ChildDepartmentCount],
        dh.[IntegrityWarning],
        dh.[CycleDetected]
    FROM #DeptHierarchy dh
    LEFT JOIN [dbo].[GP_Employees] head ON dh.[DepartmentHeadID] = head.[EmployeeID]
    LEFT JOIN [dbo].[GP_Designations] des ON head.[DesignationID] = des.[DesignationID]
    LEFT JOIN (
        SELECT [DepartmentID], COUNT(1) AS [ActiveEmployeeCount]
        FROM [dbo].[GP_Employees]
        WHERE [IsActive] = 1
        GROUP BY [DepartmentID]
    ) empCount ON dh.[DepartmentID] = empCount.[DepartmentID]
    LEFT JOIN (
        SELECT [ParentDepartmentID], COUNT(1) AS [ChildDepartmentCount]
        FROM [dbo].[GP_Departments]
        WHERE (@IncludeInactive = 1 OR [IsActive] = 1)
        GROUP BY [ParentDepartmentID]
    ) childCount ON dh.[DepartmentID] = childCount.[ParentDepartmentID]
    ORDER BY dh.[SortPath] ASC;

    DROP TABLE #DeptHierarchy;
END;
GO
PRINT 'Created stored procedure: [dbo].[GetDepartmentHierarchy]';
GO

-- ============================================================================
-- 2. [dbo].[GetEmployeeReportingHierarchy]
-- Returns employee reporting chain with path cycle detection, rank order,
-- department metadata, direct report counts, and integrity warnings.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeReportingHierarchy]
    @RootEmployeeID     INT             = NULL,
    @DepartmentID       INT             = NULL,
    @SearchText         NVARCHAR(100)   = NULL,
    @IncludeInactive    BIT             = 0,
    @MaximumDepth       INT             = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @MaximumDepth IS NULL OR @MaximumDepth < 1 SET @MaximumDepth = 50;

    CREATE TABLE #EmpHierarchy (
        [EmployeeID]                    INT NOT NULL,
        [EmployeeNumber]                NVARCHAR(50) NOT NULL,
        [DisplayName]                   NVARCHAR(300) NOT NULL,
        [FirstName]                     NVARCHAR(150) NOT NULL,
        [LastName]                      NVARCHAR(150) NULL,
        [Email]                         NVARCHAR(256) NULL,
        [DepartmentID]                  INT NULL,
        [DesignationID]                 INT NULL,
        [JobLevelID]                    INT NULL,
        [ReportingManagerEmployeeID]    INT NULL,
        [HierarchyDepth]                INT NOT NULL,
        [SortPath]                      VARCHAR(800) NOT NULL,
        [VisitedPath]                   VARCHAR(MAX) NOT NULL,
        [IsActive]                      BIT NOT NULL,
        [EmploymentStatus]              NVARCHAR(50) NOT NULL,
        [CycleDetected]                 BIT NOT NULL,
        [IntegrityWarning]              NVARCHAR(500) NULL
    );

    -- Anchor + Recursive CTE
    ;WITH EmpCTE AS (
        -- Anchor: Root employees (no manager, self-manager, or orphaned manager)
        SELECT
            e.[EmployeeID],
            e.[EmployeeNumber],
            ISNULL(e.[DisplayName], LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))) AS [DisplayName],
            e.[FirstName],
            e.[LastName],
            e.[Email],
            e.[DepartmentID],
            e.[DesignationID],
            e.[JobLevelID],
            e.[ManagerEmployeeID] AS [ReportingManagerEmployeeID],
            1 AS [HierarchyDepth],
            CAST(RIGHT('0000000000' + CAST(e.[EmployeeID] AS VARCHAR(10)), 10) AS VARCHAR(800)) AS [SortPath],
            CAST('/' + CAST(e.[EmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [VisitedPath],
            e.[IsActive],
            e.[EmploymentStatus],
            CASE
                WHEN e.[ManagerEmployeeID] = e.[EmployeeID] THEN CAST(1 AS BIT)
                ELSE CAST(0 AS BIT)
            END AS [CycleDetected],
            CASE
                WHEN e.[ManagerEmployeeID] = e.[EmployeeID] 
                     THEN CAST('Self-reporting employee detected.' AS NVARCHAR(500))
                WHEN e.[ManagerEmployeeID] IS NOT NULL AND e.[ManagerEmployeeID] > 0
                     AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] m WHERE m.[EmployeeID] = e.[ManagerEmployeeID])
                     THEN CAST('Referenced reporting manager does not exist.' AS NVARCHAR(500))
                ELSE NULL
            END AS [IntegrityWarning]
        FROM [dbo].[GP_Employees] e
        WHERE (@IncludeInactive = 1 OR e.[IsActive] = 1)
          AND (
            (@RootEmployeeID IS NOT NULL AND e.[EmployeeID] = @RootEmployeeID)
            OR
            (@RootEmployeeID IS NULL AND (
                e.[ManagerEmployeeID] IS NULL
                OR e.[ManagerEmployeeID] = 0
                OR e.[ManagerEmployeeID] = e.[EmployeeID]
                OR NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] m WHERE m.[EmployeeID] = e.[ManagerEmployeeID])
            ))
          )
          AND (@DepartmentID IS NULL OR e.[DepartmentID] = @DepartmentID)

        UNION ALL

        -- Recursive member: subordinates
        SELECT
            sub.[EmployeeID],
            sub.[EmployeeNumber],
            ISNULL(sub.[DisplayName], LTRIM(RTRIM(CONCAT(sub.[FirstName], ' ', ISNULL(sub.[LastName], ''))))) AS [DisplayName],
            sub.[FirstName],
            sub.[LastName],
            sub.[Email],
            sub.[DepartmentID],
            sub.[DesignationID],
            sub.[JobLevelID],
            sub.[ManagerEmployeeID] AS [ReportingManagerEmployeeID],
            mgr.[HierarchyDepth] + 1 AS [HierarchyDepth],
            CAST(mgr.[SortPath] + '/' + RIGHT('0000000000' + CAST(sub.[EmployeeID] AS VARCHAR(10)), 10) AS VARCHAR(800)) AS [SortPath],
            CAST(mgr.[VisitedPath] + CAST(sub.[EmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [VisitedPath],
            sub.[IsActive],
            sub.[EmploymentStatus],
            CASE
                WHEN CHARINDEX('/' + CAST(sub.[EmployeeID] AS VARCHAR(10)) + '/', mgr.[VisitedPath]) > 0 THEN CAST(1 AS BIT)
                ELSE CAST(0 AS BIT)
            END AS [CycleDetected],
            CASE
                WHEN CHARINDEX('/' + CAST(sub.[EmployeeID] AS VARCHAR(10)) + '/', mgr.[VisitedPath]) > 0 
                     THEN CAST('Circular reporting relationship detected.' AS NVARCHAR(500))
                WHEN mgr.[HierarchyDepth] + 1 >= @MaximumDepth 
                     THEN CAST('Maximum reporting hierarchy depth limit reached.' AS NVARCHAR(500))
                ELSE NULL
            END AS [IntegrityWarning]
        FROM [dbo].[GP_Employees] sub
        INNER JOIN EmpCTE mgr ON sub.[ManagerEmployeeID] = mgr.[EmployeeID]
        WHERE (@IncludeInactive = 1 OR sub.[IsActive] = 1)
          AND mgr.[HierarchyDepth] < @MaximumDepth
          AND mgr.[CycleDetected] = 0
    )
    INSERT INTO #EmpHierarchy
    SELECT
        [EmployeeID], [EmployeeNumber], [DisplayName], [FirstName], [LastName], [Email],
        [DepartmentID], [DesignationID], [JobLevelID], [ReportingManagerEmployeeID],
        [HierarchyDepth], [SortPath], [VisitedPath], [IsActive], [EmploymentStatus],
        [CycleDetected], [IntegrityWarning]
    FROM EmpCTE;

    -- Capture unvisited employees trapped in circular loops without an anchor
    IF @RootEmployeeID IS NULL AND @DepartmentID IS NULL
    BEGIN
        INSERT INTO #EmpHierarchy (
            [EmployeeID], [EmployeeNumber], [DisplayName], [FirstName], [LastName], [Email],
            [DepartmentID], [DesignationID], [JobLevelID], [ReportingManagerEmployeeID],
            [HierarchyDepth], [SortPath], [VisitedPath], [IsActive], [EmploymentStatus],
            [CycleDetected], [IntegrityWarning]
        )
        SELECT
            e.[EmployeeID], e.[EmployeeNumber],
            ISNULL(e.[DisplayName], LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))),
            e.[FirstName], e.[LastName], e.[Email],
            e.[DepartmentID], e.[DesignationID], e.[JobLevelID],
            e.[ManagerEmployeeID], 1,
            CAST('9999999999/' + RIGHT('0000000000' + CAST(e.[EmployeeID] AS VARCHAR(10)), 10) AS VARCHAR(800)),
            CAST('/' + CAST(e.[EmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
            e.[IsActive], e.[EmploymentStatus],
            CAST(1 AS BIT),
            CAST('Circular reporting relationship detected (disconnected cycle).' AS NVARCHAR(500))
        FROM [dbo].[GP_Employees] e
        WHERE (@IncludeInactive = 1 OR e.[IsActive] = 1)
          AND e.[EmployeeID] NOT IN (SELECT [EmployeeID] FROM #EmpHierarchy);
    END

    -- Final projection joining department, designation, job level, manager details, and direct counts
    SELECT
        eh.[EmployeeID],
        eh.[EmployeeNumber],
        eh.[DisplayName],
        eh.[FirstName],
        eh.[LastName],
        eh.[Email],
        eh.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        eh.[DesignationID],
        des.[DesignationCode],
        des.[DesignationName] AS [DesignationTitle],
        COALESCE(jl.[JobLevelID], des.[JobLevelID], eh.[JobLevelID]) AS [JobLevelID],
        jl.[JobLevelCode],
        jl.[JobLevelName],
        jl.[RankOrder],
        eh.[ReportingManagerEmployeeID],
        mgrEmp.[EmployeeNumber] AS [ReportingManagerEmployeeNumber],
        mgrEmp.[DisplayName]    AS [ReportingManagerName],
        eh.[HierarchyDepth],
        eh.[SortPath],
        ISNULL(subCount.[DirectReportCount], 0) AS [DirectReportCount],
        eh.[IsActive],
        eh.[EmploymentStatus],
        CASE
            WHEN eh.[IntegrityWarning] IS NOT NULL THEN eh.[IntegrityWarning]
            WHEN eh.[ReportingManagerEmployeeID] IS NOT NULL AND mgrEmp.[IsActive] = 0 
                 THEN CAST('Reporting manager is inactive.' AS NVARCHAR(500))
            WHEN mgrJl.[RankOrder] IS NOT NULL AND jl.[RankOrder] IS NOT NULL AND mgrJl.[RankOrder] > jl.[RankOrder]
                 THEN CAST('Rank warning: Reporting manager has a lower organizational rank.' AS NVARCHAR(500))
            ELSE NULL
        END AS [IntegrityWarning],
        eh.[CycleDetected]
    FROM #EmpHierarchy eh
    LEFT JOIN [dbo].[GP_Departments] dept ON eh.[DepartmentID] = dept.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON eh.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(eh.[JobLevelID], des.[JobLevelID])
    LEFT JOIN [dbo].[GP_Employees] mgrEmp ON eh.[ReportingManagerEmployeeID] = mgrEmp.[EmployeeID]
    LEFT JOIN [dbo].[GP_Designations] mgrDes ON mgrEmp.[DesignationID] = mgrDes.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] mgrJl ON mgrJl.[JobLevelID] = COALESCE(mgrEmp.[JobLevelID], mgrDes.[JobLevelID])
    LEFT JOIN (
        SELECT [ManagerEmployeeID], COUNT(1) AS [DirectReportCount]
        FROM [dbo].[GP_Employees]
        WHERE (@IncludeInactive = 1 OR [IsActive] = 1)
        GROUP BY [ManagerEmployeeID]
    ) subCount ON eh.[EmployeeID] = subCount.[ManagerEmployeeID]
    WHERE (
        @SearchText IS NULL OR @SearchText = ''
        OR eh.[EmployeeNumber] LIKE '%' + @SearchText + '%'
        OR eh.[DisplayName]    LIKE '%' + @SearchText + '%'
        OR eh.[Email]          LIKE '%' + @SearchText + '%'
        OR dept.[DepartmentName] LIKE '%' + @SearchText + '%'
        OR des.[DesignationName] LIKE '%' + @SearchText + '%'
    )
    ORDER BY eh.[SortPath] ASC;

    DROP TABLE #EmpHierarchy;
END;
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeReportingHierarchy]';
GO

-- ============================================================================
-- 3. [dbo].[GetHierarchyNodeDetails]
-- Returns comprehensive multi-result set details for an Employee or Department node.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetHierarchyNodeDetails]
    @NodeType   NVARCHAR(20),   -- 'EMPLOYEE' or 'DEPARTMENT'
    @NodeID     INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @NodeType = 'EMPLOYEE'
    BEGIN
        -- Result Set 1: Employee Primary Details
        SELECT
            e.[EmployeeID],
            e.[EmployeeNumber],
            ISNULL(e.[DisplayName], LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))) AS [DisplayName],
            e.[FirstName],
            e.[LastName],
            e.[Email],
            e.[ContactNumber],
            e.[HireDate],
            e.[EmploymentType],
            e.[EmploymentStatus],
            e.[IsActive],
            e.[DepartmentID],
            d.[DepartmentCode],
            d.[DepartmentName],
            d.[DepartmentHeadID],
            head.[DisplayName] AS [DepartmentHeadName],
            e.[DesignationID],
            des.[DesignationCode],
            des.[DesignationName] AS [DesignationTitle],
            COALESCE(jl.[JobLevelID], des.[JobLevelID], e.[JobLevelID]) AS [JobLevelID],
            jl.[JobLevelCode],
            jl.[JobLevelName],
            jl.[RankOrder],
            e.[ManagerEmployeeID] AS [ReportingManagerEmployeeID],
            mgr.[EmployeeNumber]  AS [ReportingManagerEmployeeNumber],
            mgr.[DisplayName]     AS [ReportingManagerName],
            mgrDes.[DesignationName] AS [ReportingManagerDesignation],
            (SELECT COUNT(1) FROM [dbo].[GP_Employees] sub WHERE sub.[ManagerEmployeeID] = e.[EmployeeID] AND sub.[IsActive] = 1) AS [ActiveDirectReportsCount],
            (SELECT COUNT(1) FROM [dbo].[GP_Employees] sub WHERE sub.[ManagerEmployeeID] = e.[EmployeeID]) AS [TotalDirectReportsCount]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
        LEFT JOIN [dbo].[GP_Employees] head ON d.[DepartmentHeadID] = head.[EmployeeID]
        LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
        LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(e.[JobLevelID], des.[JobLevelID])
        LEFT JOIN [dbo].[GP_Employees] mgr ON e.[ManagerEmployeeID] = mgr.[EmployeeID]
        LEFT JOIN [dbo].[GP_Designations] mgrDes ON mgr.[DesignationID] = mgrDes.[DesignationID]
        WHERE e.[EmployeeID] = @NodeID;

        -- Result Set 2: Upward Manager Chain
        EXEC [dbo].[GetManagerChain] @EmployeeID = @NodeID, @MaximumDepth = 50;

        -- Result Set 3: Direct Reports
        EXEC [dbo].[GetEmployeeDirectReports] @ManagerEmployeeID = @NodeID, @IncludeInactive = 1;

        -- Result Set 4: Node Specific Warnings
        SELECT
            'EMPLOYEE' AS [EntityType],
            e.[EmployeeID] AS [EntityID],
            CASE
                WHEN e.[ManagerEmployeeID] IS NULL 
                     THEN 'Top executive / Organization root (no manager assigned).'
                WHEN e.[ManagerEmployeeID] = e.[EmployeeID]
                     THEN 'Self-referential reporting relationship.'
                WHEN mgr.[IsActive] = 0
                     THEN 'Assigned reporting manager is inactive.'
                WHEN mgrJl.[RankOrder] IS NOT NULL AND jl.[RankOrder] IS NOT NULL AND mgrJl.[RankOrder] > jl.[RankOrder]
                     THEN 'Reporting manager holds a lower rank in the job level hierarchy.'
                ELSE NULL
            END AS [IntegrityWarning]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Employees] mgr ON e.[ManagerEmployeeID] = mgr.[EmployeeID]
        LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
        LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(e.[JobLevelID], des.[JobLevelID])
        LEFT JOIN [dbo].[GP_Designations] mgrDes ON mgr.[DesignationID] = mgrDes.[DesignationID]
        LEFT JOIN [dbo].[GP_JobLevels] mgrJl ON mgrJl.[JobLevelID] = COALESCE(mgr.[JobLevelID], mgrDes.[JobLevelID])
        WHERE e.[EmployeeID] = @NodeID
          AND (
            e.[ManagerEmployeeID] IS NULL
            OR e.[ManagerEmployeeID] = e.[EmployeeID]
            OR mgr.[IsActive] = 0
            OR (mgrJl.[RankOrder] IS NOT NULL AND jl.[RankOrder] IS NOT NULL AND mgrJl.[RankOrder] > jl.[RankOrder])
          );
    END
    ELSE IF @NodeType = 'DEPARTMENT'
    BEGIN
        -- Result Set 1: Department Primary Details
        SELECT
            d.[DepartmentID],
            d.[DepartmentCode],
            d.[DepartmentName],
            d.[Description],
            d.[ParentDepartmentID],
            parent.[DepartmentCode] AS [ParentDepartmentCode],
            parent.[DepartmentName] AS [ParentDepartmentName],
            d.[DepartmentHeadID],
            head.[EmployeeNumber]   AS [DepartmentHeadEmployeeNumber],
            head.[DisplayName]      AS [DepartmentHeadName],
            headDes.[DesignationName] AS [DepartmentHeadDesignation],
            head.[IsActive]         AS [DepartmentHeadIsActive],
            d.[IsActive],
            (SELECT COUNT(1) FROM [dbo].[GP_Employees] e WHERE e.[DepartmentID] = d.[DepartmentID] AND e.[IsActive] = 1) AS [ActiveEmployeeCount],
            (SELECT COUNT(1) FROM [dbo].[GP_Employees] e WHERE e.[DepartmentID] = d.[DepartmentID]) AS [TotalEmployeeCount],
            (SELECT COUNT(1) FROM [dbo].[GP_Departments] child WHERE child.[ParentDepartmentID] = d.[DepartmentID] AND child.[IsActive] = 1) AS [ActiveChildDepartmentsCount]
        FROM [dbo].[GP_Departments] d
        LEFT JOIN [dbo].[GP_Departments] parent ON d.[ParentDepartmentID] = parent.[DepartmentID]
        LEFT JOIN [dbo].[GP_Employees] head ON d.[DepartmentHeadID] = head.[EmployeeID]
        LEFT JOIN [dbo].[GP_Designations] headDes ON head.[DesignationID] = headDes.[DesignationID]
        WHERE d.[DepartmentID] = @NodeID;

        -- Result Set 2: Upward Department Chain
        ;WITH UpwardDept AS (
            SELECT
                p.[DepartmentID], p.[DepartmentCode], p.[DepartmentName], p.[ParentDepartmentID],
                1 AS [StepNumber],
                CAST('/' + CAST(@NodeID AS VARCHAR(10)) + '/' + CAST(p.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
                CAST(0 AS BIT) AS [CycleDetected]
            FROM [dbo].[GP_Departments] currentDept
            INNER JOIN [dbo].[GP_Departments] p ON currentDept.[ParentDepartmentID] = p.[DepartmentID]
            WHERE currentDept.[DepartmentID] = @NodeID

            UNION ALL

            SELECT
                p.[DepartmentID], p.[DepartmentCode], p.[DepartmentName], p.[ParentDepartmentID],
                ud.[StepNumber] + 1,
                CAST(ud.[Path] + CAST(p.[DepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
                CAST(CASE WHEN CHARINDEX('/' + CAST(p.[DepartmentID] AS VARCHAR(10)) + '/', ud.[Path]) > 0 THEN 1 ELSE 0 END AS BIT)
            FROM [dbo].[GP_Departments] p
            INNER JOIN UpwardDept ud ON ud.[ParentDepartmentID] = p.[DepartmentID]
            WHERE ud.[StepNumber] < 50 AND ud.[CycleDetected] = 0
        )
        SELECT
            ud.[StepNumber],
            ud.[DepartmentID],
            ud.[DepartmentCode],
            ud.[DepartmentName],
            ud.[ParentDepartmentID],
            ud.[CycleDetected]
        FROM UpwardDept ud
        ORDER BY ud.[StepNumber] ASC;

        -- Result Set 3: Immediate Child Departments
        SELECT
            child.[DepartmentID],
            child.[DepartmentCode],
            child.[DepartmentName],
            child.[IsActive],
            child.[DepartmentHeadID],
            head.[DisplayName] AS [DepartmentHeadName],
            (SELECT COUNT(1) FROM [dbo].[GP_Employees] e WHERE e.[DepartmentID] = child.[DepartmentID] AND e.[IsActive] = 1) AS [ActiveEmployeeCount]
        FROM [dbo].[GP_Departments] child
        LEFT JOIN [dbo].[GP_Employees] head ON child.[DepartmentHeadID] = head.[EmployeeID]
        WHERE child.[ParentDepartmentID] = @NodeID
        ORDER BY child.[DepartmentName] ASC;

        -- Result Set 4: Active Department Members
        SELECT TOP 200
            e.[EmployeeID],
            e.[EmployeeNumber],
            e.[DisplayName],
            des.[DesignationName],
            jl.[JobLevelName],
            jl.[RankOrder],
            e.[ManagerEmployeeID],
            mgr.[DisplayName] AS [ManagerName],
            e.[IsActive]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
        LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(e.[JobLevelID], des.[JobLevelID])
        LEFT JOIN [dbo].[GP_Employees] mgr ON e.[ManagerEmployeeID] = mgr.[EmployeeID]
        WHERE e.[DepartmentID] = @NodeID
        ORDER BY jl.[RankOrder] ASC, e.[DisplayName] ASC;

        -- Result Set 5: Department Warnings
        SELECT
            'DEPARTMENT' AS [EntityType],
            d.[DepartmentID] AS [EntityID],
            CASE
                WHEN d.[DepartmentHeadID] IS NULL 
                     THEN 'Department has no appointed Department Head.'
                WHEN head.[IsActive] = 0 
                     THEN 'Appointed Department Head is inactive.'
                WHEN head.[DepartmentID] <> d.[DepartmentID]
                     THEN 'Department Head belongs to a different department (' + ISNULL(headDept.[DepartmentName], 'None') + ').'
                WHEN d.[ParentDepartmentID] = d.[DepartmentID]
                     THEN 'Self-parenting department reference.'
                WHEN (SELECT COUNT(1) FROM [dbo].[GP_Employees] e WHERE e.[DepartmentID] = d.[DepartmentID] AND e.[IsActive] = 1) = 0
                     THEN 'Department has zero active assigned employees.'
                ELSE NULL
            END AS [IntegrityWarning]
        FROM [dbo].[GP_Departments] d
        LEFT JOIN [dbo].[GP_Employees] head ON d.[DepartmentHeadID] = head.[EmployeeID]
        LEFT JOIN [dbo].[GP_Departments] headDept ON head.[DepartmentID] = headDept.[DepartmentID]
        WHERE d.[DepartmentID] = @NodeID
          AND (
            d.[DepartmentHeadID] IS NULL
            OR head.[IsActive] = 0
            OR head.[DepartmentID] <> d.[DepartmentID]
            OR d.[ParentDepartmentID] = d.[DepartmentID]
            OR (SELECT COUNT(1) FROM [dbo].[GP_Employees] e WHERE e.[DepartmentID] = d.[DepartmentID] AND e.[IsActive] = 1) = 0
          );
    END
END;
GO
PRINT 'Created stored procedure: [dbo].[GetHierarchyNodeDetails]';
GO

-- ============================================================================
-- 4. [dbo].[GetHierarchyIntegrityIssues]
-- Returns full diagnostic list of hierarchy issues, severity, and remediation URLs.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetHierarchyIntegrityIssues]
    @DepartmentID   INT             = NULL,
    @Severity       NVARCHAR(20)    = NULL
AS
BEGIN
    SET NOCOUNT ON;

    CREATE TABLE #Issues (
        [EntityType]            NVARCHAR(20) NOT NULL,
        [EntityID]              INT NOT NULL,
        [EntityCode]            NVARCHAR(50) NOT NULL,
        [EntityName]            NVARCHAR(300) NOT NULL,
        [IssueType]             NVARCHAR(50) NOT NULL,
        [Severity]              NVARCHAR(20) NOT NULL,
        [Explanation]           NVARCHAR(500) NOT NULL,
        [SuggestedCorrection]   NVARCHAR(500) NOT NULL,
        [NavigationURL]         NVARCHAR(100) NOT NULL
    );

    -- 1. Self-reporting employee
    INSERT INTO #Issues
    SELECT
        'EMPLOYEE', e.[EmployeeID], e.[EmployeeNumber], e.[DisplayName],
        'SELF_REPORTING_EMPLOYEE', 'ERROR',
        N'Employee is configured as their own direct reporting manager.',
        N'Reassign the reporting manager to a valid supervisor or set to NULL for top executive.',
        N'/main/hr/employees'
    FROM [dbo].[GP_Employees] e
    WHERE e.[ManagerEmployeeID] = e.[EmployeeID];

    -- 2. Inactive reporting manager on active employee
    INSERT INTO #Issues
    SELECT
        'EMPLOYEE', e.[EmployeeID], e.[EmployeeNumber], e.[DisplayName],
        'INACTIVE_REPORTING_MANAGER', 'ERROR',
        N'Employee reports to an inactive supervisor (' + ISNULL(mgr.[DisplayName], 'ID ' + CAST(e.[ManagerEmployeeID] AS NVARCHAR(10))) + ').',
        N'Update reporting manager to an active employee.',
        N'/main/hr/employees'
    FROM [dbo].[GP_Employees] e
    INNER JOIN [dbo].[GP_Employees] mgr ON e.[ManagerEmployeeID] = mgr.[EmployeeID]
    WHERE e.[IsActive] = 1 AND mgr.[IsActive] = 0;

    -- 3. Circular employee reporting relationship
    ;WITH EmpCycleCTE AS (
        SELECT
            e.[EmployeeID], e.[ManagerEmployeeID], 1 AS [Depth],
            CAST('/' + CAST(e.[EmployeeID] AS VARCHAR(10)) + '/' + CAST(e.[ManagerEmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
            CAST(0 AS BIT) AS [CycleDetected]
        FROM [dbo].[GP_Employees] e
        WHERE e.[ManagerEmployeeID] IS NOT NULL AND e.[ManagerEmployeeID] <> e.[EmployeeID]

        UNION ALL

        SELECT
            sub.[EmployeeID], sub.[ManagerEmployeeID], c.[Depth] + 1,
            CAST(c.[Path] + CAST(sub.[ManagerEmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
            CAST(CASE WHEN CHARINDEX('/' + CAST(sub.[ManagerEmployeeID] AS VARCHAR(10)) + '/', c.[Path]) > 0 THEN 1 ELSE 0 END AS BIT)
        FROM [dbo].[GP_Employees] sub
        INNER JOIN EmpCycleCTE c ON sub.[EmployeeID] = c.[ManagerEmployeeID]
        WHERE c.[Depth] < 50 AND c.[CycleDetected] = 0 AND sub.[ManagerEmployeeID] IS NOT NULL
    )
    INSERT INTO #Issues
    SELECT DISTINCT
        'EMPLOYEE', e.[EmployeeID], e.[EmployeeNumber], e.[DisplayName],
        'EMPLOYEE_REPORTING_CYCLE', 'ERROR',
        N'Employee is part of a circular reporting relationship loop.',
        N'Break the reporting cycle by reassigning the manager to an independent supervisor.',
        N'/main/hr/employees'
    FROM [dbo].[GP_Employees] e
    WHERE e.[EmployeeID] IN (SELECT [EmployeeID] FROM EmpCycleCTE WHERE [CycleDetected] = 1);

    -- 4. Self-parenting department
    INSERT INTO #Issues
    SELECT
        'DEPARTMENT', d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName],
        'DEPARTMENT_SELF_PARENT', 'ERROR',
        N'Department references itself as its parent department.',
        N'Clear the parent department or assign to a parent organizational unit.',
        N'/main/hr/departments'
    FROM [dbo].[GP_Departments] d
    WHERE d.[ParentDepartmentID] = d.[DepartmentID];

    -- 5. Orphaned parent department
    INSERT INTO #Issues
    SELECT
        'DEPARTMENT', d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName],
        'ORPHANED_PARENT_DEPARTMENT', 'ERROR',
        N'Department references a parent department ID (' + CAST(d.[ParentDepartmentID] AS NVARCHAR(10)) + ') that does not exist in the database.',
        N'Update the department to point to an existing parent or set parent to NULL.',
        N'/main/hr/departments'
    FROM [dbo].[GP_Departments] d
    WHERE d.[ParentDepartmentID] IS NOT NULL AND d.[ParentDepartmentID] > 0
      AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_Departments] p WHERE p.[DepartmentID] = d.[ParentDepartmentID]);

    -- 6. Circular department parent relationship
    ;WITH DeptCycleCTE AS (
        SELECT
            d.[DepartmentID], d.[ParentDepartmentID], 1 AS [Depth],
            CAST('/' + CAST(d.[DepartmentID] AS VARCHAR(10)) + '/' + CAST(d.[ParentDepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
            CAST(0 AS BIT) AS [CycleDetected]
        FROM [dbo].[GP_Departments] d
        WHERE d.[ParentDepartmentID] IS NOT NULL AND d.[ParentDepartmentID] <> d.[DepartmentID]

        UNION ALL

        SELECT
            child.[DepartmentID], child.[ParentDepartmentID], c.[Depth] + 1,
            CAST(c.[Path] + CAST(child.[ParentDepartmentID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)),
            CAST(CASE WHEN CHARINDEX('/' + CAST(child.[ParentDepartmentID] AS VARCHAR(10)) + '/', c.[Path]) > 0 THEN 1 ELSE 0 END AS BIT)
        FROM [dbo].[GP_Departments] child
        INNER JOIN DeptCycleCTE c ON child.[DepartmentID] = c.[ParentDepartmentID]
        WHERE c.[Depth] < 50 AND c.[CycleDetected] = 0 AND child.[ParentDepartmentID] IS NOT NULL
    )
    INSERT INTO #Issues
    SELECT DISTINCT
        'DEPARTMENT', d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName],
        'DEPARTMENT_PARENT_CYCLE', 'ERROR',
        N'Department is part of a circular parent-child loop.',
        N'Break the cycle by unlinking the parent department or pointing to a higher root department.',
        N'/main/hr/departments'
    FROM [dbo].[GP_Departments] d
    WHERE d.[DepartmentID] IN (SELECT [DepartmentID] FROM DeptCycleCTE WHERE [CycleDetected] = 1);

    -- 7. Inactive department head
    INSERT INTO #Issues
    SELECT
        'DEPARTMENT', d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName],
        'INACTIVE_DEPARTMENT_HEAD', 'ERROR',
        N'Department head (' + ISNULL(h.[DisplayName], 'ID ' + CAST(d.[DepartmentHeadID] AS NVARCHAR(10))) + ') is inactive.',
        N'Appoint an active employee as department head.',
        N'/main/hr/departments'
    FROM [dbo].[GP_Departments] d
    INNER JOIN [dbo].[GP_Employees] h ON d.[DepartmentHeadID] = h.[EmployeeID]
    WHERE d.[IsActive] = 1 AND h.[IsActive] = 0;

    -- 8. Missing department head on active department
    INSERT INTO #Issues
    SELECT
        'DEPARTMENT', d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName],
        'MISSING_DEPARTMENT_HEAD', 'WARNING',
        N'Department has no appointed Department Head.',
        N'Assign an active member of the department as department head.',
        N'/main/hr/departments'
    FROM [dbo].[GP_Departments] d
    WHERE d.[IsActive] = 1 AND d.[DepartmentHeadID] IS NULL;

    -- 9. Department head membership conflict (head belongs to another department)
    INSERT INTO #Issues
    SELECT
        'DEPARTMENT', d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName],
        'DEPARTMENT_HEAD_MEMBERSHIP_CONFLICT', 'WARNING',
        N'Department head (' + h.[DisplayName] + ') belongs to ' + ISNULL(headDept.[DepartmentName], 'another department') + '.',
        N'Reassign the employee to this department or appoint an existing department member.',
        N'/main/hr/departments'
    FROM [dbo].[GP_Departments] d
    INNER JOIN [dbo].[GP_Employees] h ON d.[DepartmentHeadID] = h.[EmployeeID]
    LEFT JOIN [dbo].[GP_Departments] headDept ON h.[DepartmentID] = headDept.[DepartmentID]
    WHERE d.[IsActive] = 1 AND h.[DepartmentID] <> d.[DepartmentID];

    -- 10. Missing designation on active employee
    INSERT INTO #Issues
    SELECT
        'EMPLOYEE', e.[EmployeeID], e.[EmployeeNumber], e.[DisplayName],
        'MISSING_DESIGNATION', 'WARNING',
        N'Active employee has no job designation assigned.',
        N'Assign a valid active designation to this employee.',
        N'/main/hr/employees'
    FROM [dbo].[GP_Employees] e
    WHERE e.[IsActive] = 1 AND (e.[DesignationID] IS NULL OR e.[DesignationID] <= 0);

    -- 11. Missing reporting manager on active non-root employee
    INSERT INTO #Issues
    SELECT
        'EMPLOYEE', e.[EmployeeID], e.[EmployeeNumber], e.[DisplayName],
        'MISSING_REPORTING_MANAGER', 'WARNING',
        N'Active employee has no reporting manager assigned.',
        N'Assign a supervisor for approval routing and workflow escalation.',
        N'/main/hr/employees'
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(e.[JobLevelID], des.[JobLevelID])
    WHERE e.[IsActive] = 1 AND e.[ManagerEmployeeID] IS NULL
      -- Exclude top executive rank if known
      AND NOT (jl.[RankOrder] = 1);

    -- 12. Job level rank conflict (manager has lower seniority rank than employee)
    INSERT INTO #Issues
    SELECT
        'EMPLOYEE', e.[EmployeeID], e.[EmployeeNumber], e.[DisplayName],
        'JOB_LEVEL_RANK_CONFLICT', 'WARNING',
        N'Employee reports to ' + mgr.[DisplayName] + ' who holds a lower organizational rank (' + mgrJl.[JobLevelName] + ' vs ' + empJl.[JobLevelName] + ').',
        N'Verify reporting lines or update job level assignments.',
        N'/main/hr/employees'
    FROM [dbo].[GP_Employees] e
    INNER JOIN [dbo].[GP_Employees] mgr ON e.[ManagerEmployeeID] = mgr.[EmployeeID]
    LEFT JOIN [dbo].[GP_Designations] empDes ON e.[DesignationID] = empDes.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] empJl ON empJl.[JobLevelID] = COALESCE(e.[JobLevelID], empDes.[JobLevelID])
    LEFT JOIN [dbo].[GP_Designations] mgrDes ON mgr.[DesignationID] = mgrDes.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] mgrJl ON mgrJl.[JobLevelID] = COALESCE(mgr.[JobLevelID], mgrDes.[JobLevelID])
    WHERE e.[IsActive] = 1 AND mgr.[IsActive] = 1
      AND empJl.[RankOrder] IS NOT NULL AND mgrJl.[RankOrder] IS NOT NULL
      AND mgrJl.[RankOrder] > empJl.[RankOrder];

    -- 13. Vacant active department
    INSERT INTO #Issues
    SELECT
        'DEPARTMENT', d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName],
        'VACANT_DEPARTMENT', 'INFO',
        N'Department is active but has zero active assigned employees.',
        N'Assign employees to this department or deactivate if decommissioned.',
        N'/main/hr/departments'
    FROM [dbo].[GP_Departments] d
    WHERE d.[IsActive] = 1
      AND NOT EXISTS (SELECT 1 FROM [dbo].[GP_Employees] e WHERE e.[DepartmentID] = d.[DepartmentID] AND e.[IsActive] = 1);

    -- Final Result Projection with optional department and severity filtering
    SELECT
        ROW_NUMBER() OVER (ORDER BY 
            CASE i.[Severity] WHEN 'ERROR' THEN 1 WHEN 'WARNING' THEN 2 ELSE 3 END,
            i.[EntityType], i.[EntityName]
        ) AS [IssueID],
        i.[EntityType],
        i.[EntityID],
        i.[EntityCode],
        i.[EntityName],
        i.[IssueType],
        i.[Severity],
        i.[Explanation],
        i.[SuggestedCorrection],
        i.[NavigationURL]
    FROM #Issues i
    WHERE (@Severity IS NULL OR @Severity = '' OR i.[Severity] = @Severity)
      AND (
        @DepartmentID IS NULL
        OR (i.[EntityType] = 'DEPARTMENT' AND i.[EntityID] = @DepartmentID)
        OR (i.[EntityType] = 'EMPLOYEE' AND i.[EntityID] IN (SELECT [EmployeeID] FROM [dbo].[GP_Employees] WHERE [DepartmentID] = @DepartmentID))
      )
    ORDER BY [IssueID] ASC;

    DROP TABLE #Issues;
END;
GO
PRINT 'Created stored procedure: [dbo].[GetHierarchyIntegrityIssues]';
GO

-- ============================================================================
-- 5. [dbo].[GetManagerChain]
-- Returns the sequential upward reporting line from direct supervisor up to root.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetManagerChain]
    @EmployeeID     INT,
    @MaximumDepth   INT = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @MaximumDepth IS NULL OR @MaximumDepth < 1 SET @MaximumDepth = 50;

    ;WITH ManagerChainCTE AS (
        -- Step 1: Direct reporting manager
        SELECT
            mgr.[EmployeeID] AS [ManagerEmployeeID],
            mgr.[EmployeeNumber] AS [ManagerEmployeeNumber],
            mgr.[DisplayName] AS [ManagerName],
            mgr.[DepartmentID],
            mgr.[DesignationID],
            mgr.[JobLevelID],
            mgr.[ManagerEmployeeID] AS [NextManagerID],
            mgr.[IsActive],
            mgr.[EmploymentStatus],
            1 AS [StepNumber],
            CAST('/' + CAST(@EmployeeID AS VARCHAR(10)) + '/' + CAST(mgr.[EmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
            CASE WHEN mgr.[EmployeeID] = @EmployeeID THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS [CycleDetected]
        FROM [dbo].[GP_Employees] currentEmp
        INNER JOIN [dbo].[GP_Employees] mgr ON currentEmp.[ManagerEmployeeID] = mgr.[EmployeeID]
        WHERE currentEmp.[EmployeeID] = @EmployeeID

        UNION ALL

        -- Next steps up the chain
        SELECT
            nextMgr.[EmployeeID] AS [ManagerEmployeeID],
            nextMgr.[EmployeeNumber] AS [ManagerEmployeeNumber],
            nextMgr.[DisplayName] AS [ManagerName],
            nextMgr.[DepartmentID],
            nextMgr.[DesignationID],
            nextMgr.[JobLevelID],
            nextMgr.[ManagerEmployeeID] AS [NextManagerID],
            nextMgr.[IsActive],
            nextMgr.[EmploymentStatus],
            mc.[StepNumber] + 1 AS [StepNumber],
            CAST(mc.[Path] + CAST(nextMgr.[EmployeeID] AS VARCHAR(10)) + '/' AS VARCHAR(MAX)) AS [Path],
            CASE WHEN CHARINDEX('/' + CAST(nextMgr.[EmployeeID] AS VARCHAR(10)) + '/', mc.[Path]) > 0 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS [CycleDetected]
        FROM [dbo].[GP_Employees] nextMgr
        INNER JOIN ManagerChainCTE mc ON mc.[NextManagerID] = nextMgr.[EmployeeID]
        WHERE mc.[StepNumber] < @MaximumDepth
          AND mc.[CycleDetected] = 0
    )
    SELECT
        mc.[StepNumber],
        mc.[ManagerEmployeeID],
        mc.[ManagerEmployeeNumber],
        mc.[ManagerName],
        d.[DepartmentCode],
        d.[DepartmentName],
        des.[DesignationName] AS [DesignationTitle],
        jl.[JobLevelCode],
        jl.[JobLevelName],
        jl.[RankOrder],
        mc.[IsActive],
        mc.[EmploymentStatus],
        mc.[CycleDetected]
    FROM ManagerChainCTE mc
    LEFT JOIN [dbo].[GP_Departments] d ON mc.[DepartmentID] = d.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON mc.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(mc.[JobLevelID], des.[JobLevelID])
    ORDER BY mc.[StepNumber] ASC;
END;
GO
PRINT 'Created stored procedure: [dbo].[GetManagerChain]';
GO

-- ============================================================================
-- 6. [dbo].[GetEmployeeDirectReports]
-- Returns immediate direct reports for a selected manager.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetEmployeeDirectReports]
    @ManagerEmployeeID  INT,
    @IncludeInactive    BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        e.[EmployeeID],
        e.[EmployeeNumber],
        ISNULL(e.[DisplayName], LTRIM(RTRIM(CONCAT(e.[FirstName], ' ', ISNULL(e.[LastName], ''))))) AS [DisplayName],
        e.[FirstName],
        e.[LastName],
        e.[Email],
        e.[HireDate],
        e.[DepartmentID],
        dept.[DepartmentCode],
        dept.[DepartmentName],
        e.[DesignationID],
        des.[DesignationName] AS [DesignationTitle],
        COALESCE(jl.[JobLevelID], des.[JobLevelID], e.[JobLevelID]) AS [JobLevelID],
        jl.[JobLevelCode],
        jl.[JobLevelName],
        jl.[RankOrder],
        ISNULL(subCount.[DirectReportCount], 0) AS [DirectReportCount],
        e.[IsActive],
        e.[EmploymentStatus]
    FROM [dbo].[GP_Employees] e
    LEFT JOIN [dbo].[GP_Departments] dept ON e.[DepartmentID] = dept.[DepartmentID]
    LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
    LEFT JOIN [dbo].[GP_JobLevels] jl ON jl.[JobLevelID] = COALESCE(e.[JobLevelID], des.[JobLevelID])
    LEFT JOIN (
        SELECT [ManagerEmployeeID], COUNT(1) AS [DirectReportCount]
        FROM [dbo].[GP_Employees]
        WHERE (@IncludeInactive = 1 OR [IsActive] = 1)
        GROUP BY [ManagerEmployeeID]
    ) subCount ON e.[EmployeeID] = subCount.[ManagerEmployeeID]
    WHERE e.[ManagerEmployeeID] = @ManagerEmployeeID
      AND (@IncludeInactive = 1 OR e.[IsActive] = 1)
    ORDER BY 
        ISNULL(jl.[RankOrder], 999) ASC,
        e.[DisplayName] ASC;
END;
GO
PRINT 'Created stored procedure: [dbo].[GetEmployeeDirectReports]';
GO
