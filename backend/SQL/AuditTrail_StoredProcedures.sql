-- ============================================================================
-- Script: backend/SQL/AuditTrail_StoredProcedures.sql
-- Module: Security & Business Audit Trail (FINNECT Central Enterprise Compliant)
-- Purpose: Harmonized stored procedures for inserting, querying, and exporting audit logs
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying Audit Trail Stored Procedures';
PRINT '==================================================================';
GO

-- [dbo].[usp_InsertAuditTrail] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[InsertToAuditTrail] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- [dbo].[Insert_ErrorLog] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

-- ============================================================================
-- 4. Procedure: [dbo].[usp_GetAuditTrailPaged]
-- Server-side pagination, searching, and multi-criteria filtering
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_GetAuditTrailPaged]
(
    @PageNumber     INT                 = 1,
    @PageSize       INT                 = 25,
    @EventCategory  NVARCHAR(50)        = NULL,
    @Module         NVARCHAR(100)       = NULL,
    @ActionType     VARCHAR(50)         = NULL,
    @Result         VARCHAR(20)         = NULL,
    @Severity       VARCHAR(20)         = NULL,
    @UserId         NVARCHAR(100)       = NULL,
    @SearchText     NVARCHAR(100)       = NULL,
    @StartDate      DATETIME2(7)        = NULL,
    @EndDate        DATETIME2(7)        = NULL,
    @CorrelationId  NVARCHAR(100)       = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber IS NULL OR @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize IS NULL OR @PageSize < 1 SET @PageSize = 25;
    IF @PageSize > 500 SET @PageSize = 500;

    SET @SearchText = LTRIM(RTRIM(@SearchText));
    IF @SearchText = '' SET @SearchText = NULL;

    SELECT
        a.[AuditId],
        CONVERT(VARCHAR(30), a.[EventDateTime], 127) AS [EventDateTime],
        a.[CorrelationID],
        a.[Module],
        a.[EventCategory],
        a.[ActionType],
        a.[TableName],
        a.[RecordId],
        ISNULL(a.[PerformedByLoginID], a.[UserId]) AS [PerformedByLoginID],
        COALESCE(actor.[UserName], CASE
            WHEN COALESCE(a.[PerformedByLoginID], a.[UserId]) IS NULL THEN N'System'
            WHEN COALESCE(a.[PerformedByLoginID], a.[UserId]) IN (N'System', N'Anonymous')
                THEN COALESCE(a.[PerformedByLoginID], a.[UserId])
            ELSE N'Unknown user'
        END) AS [ActorUserName],
        a.[PerformedByEmployeeID],
        a.[AffectedUserID],
        a.[UserId],
        a.[UserRole],
        a.[IPAddress],
        a.[UserAgent],
        a.[HttpMethod],
        a.[RequestPath],
        a.[Result],
        a.[FailureReason],
        a.[Narration],
        a.[Severity],
        a.[Source],
        CASE WHEN a.[OldValues] IS NOT NULL OR a.[NewValues] IS NOT NULL THEN 1 ELSE 0 END AS [HasValueDiff],
        COUNT(*) OVER() AS [TotalCount]
    FROM [dbo].[AuditTrail] a
    OUTER APPLY (
        SELECT TOP (1) u.[UserName]
        FROM [dbo].[GP_Users] u
        WHERE u.[LoginID] = COALESCE(a.[PerformedByLoginID], a.[UserId])
           OR u.[UserName] = COALESCE(a.[PerformedByLoginID], a.[UserId])
        ORDER BY CASE WHEN u.[LoginID] = a.[PerformedByLoginID] THEN 0 ELSE 1 END
    ) actor
    WHERE (@EventCategory IS NULL OR a.[EventCategory] = @EventCategory)
      AND (@Module IS NULL OR a.[Module] = @Module)
      AND (@ActionType IS NULL OR a.[ActionType] = @ActionType)
      AND (@Result IS NULL OR a.[Result] = @Result)
      AND (@Severity IS NULL OR a.[Severity] = @Severity)
      AND (@UserId IS NULL OR a.[PerformedByLoginID] = @UserId OR a.[UserId] = @UserId OR a.[AffectedUserID] = @UserId)
      AND (@CorrelationId IS NULL OR a.[CorrelationID] = @CorrelationId)
      AND (@StartDate IS NULL OR a.[EventDateTime] >= @StartDate)
      AND (@EndDate IS NULL OR a.[EventDateTime] <= @EndDate)
      AND (
          @SearchText IS NULL
          OR a.[Narration] LIKE '%' + @SearchText + '%'
          OR a.[RecordId] LIKE '%' + @SearchText + '%'
          OR a.[TableName] LIKE '%' + @SearchText + '%'
          OR a.[CorrelationID] LIKE '%' + @SearchText + '%'
          OR a.[PerformedByLoginID] LIKE '%' + @SearchText + '%'
          OR actor.[UserName] LIKE '%' + @SearchText + '%'
          OR a.[AffectedUserID] LIKE '%' + @SearchText + '%'
      )
    ORDER BY a.[EventDateTime] DESC, a.[AuditId] DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

-- ============================================================================
-- 5. Procedure: [dbo].[usp_GetAuditTrailById]
-- Returns full single audit event including old/new values
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_GetAuditTrailById]
(
    @AuditId BIGINT
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        a.[AuditId],
        CONVERT(VARCHAR(30), a.[EventDateTime], 127) AS [EventDateTime],
        a.[CorrelationID],
        a.[Module],
        a.[EventCategory],
        a.[ActionType],
        a.[TableName],
        a.[RecordId],
        ISNULL(a.[PerformedByLoginID], a.[UserId]) AS [PerformedByLoginID],
        COALESCE(actor.[UserName], CASE
            WHEN COALESCE(a.[PerformedByLoginID], a.[UserId]) IS NULL THEN N'System'
            WHEN COALESCE(a.[PerformedByLoginID], a.[UserId]) IN (N'System', N'Anonymous')
                THEN COALESCE(a.[PerformedByLoginID], a.[UserId])
            ELSE N'Unknown user'
        END) AS [ActorUserName],
        a.[PerformedByEmployeeID],
        a.[AffectedUserID],
        a.[UserId],
        a.[UserRole],
        a.[IPAddress],
        a.[UserAgent],
        a.[HttpMethod],
        a.[RequestPath],
        a.[OldValues],
        a.[NewValues],
        a.[AffectedColumns],
        a.[Result],
        a.[FailureReason],
        a.[Narration],
        a.[Severity],
        a.[Source]
    FROM [dbo].[AuditTrail] a
    OUTER APPLY (
        SELECT TOP (1) u.[UserName]
        FROM [dbo].[GP_Users] u
        WHERE u.[LoginID] = COALESCE(a.[PerformedByLoginID], a.[UserId])
           OR u.[UserName] = COALESCE(a.[PerformedByLoginID], a.[UserId])
        ORDER BY CASE WHEN u.[LoginID] = a.[PerformedByLoginID] THEN 0 ELSE 1 END
    ) actor
    WHERE a.[AuditId] = @AuditId;
END;
GO

-- ============================================================================
-- 6. Procedure: [dbo].[usp_GetAuditTrailLookups]
-- Distinct lookup values for frontend filter dropdowns
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_GetAuditTrailLookups]
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Modules
    SELECT DISTINCT [Module]
    FROM [dbo].[AuditTrail]
    WHERE [Module] IS NOT NULL AND [Module] <> ''
    ORDER BY [Module];

    -- 2. Categories
    SELECT DISTINCT [EventCategory]
    FROM [dbo].[AuditTrail]
    WHERE [EventCategory] IS NOT NULL AND [EventCategory] <> ''
    ORDER BY [EventCategory];

    -- 3. ActionTypes
    SELECT DISTINCT [ActionType]
    FROM [dbo].[AuditTrail]
    WHERE [ActionType] IS NOT NULL AND [ActionType] <> ''
    ORDER BY [ActionType];

    -- 4. Results
    SELECT DISTINCT [Result]
    FROM [dbo].[AuditTrail]
    WHERE [Result] IS NOT NULL AND [Result] <> ''
    ORDER BY [Result];

    -- 5. Severities
    SELECT DISTINCT [Severity]
    FROM [dbo].[AuditTrail]
    WHERE [Severity] IS NOT NULL AND [Severity] <> ''
    ORDER BY [Severity];
END;
GO

-- ============================================================================
-- 7. Procedure: [dbo].[usp_GetErrorLogPaged]
-- Server-side pagination and filtering for Technical Error Logs
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[usp_GetErrorLogPaged]
(
    @PageNumber     INT                 = 1,
    @PageSize       INT                 = 25,
    @Module         NVARCHAR(100)       = NULL,
    @SearchText     NVARCHAR(100)       = NULL,
    @StartDate      DATETIME2(7)        = NULL,
    @EndDate        DATETIME2(7)        = NULL,
    @CorrelationId  NVARCHAR(100)       = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber IS NULL OR @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize IS NULL OR @PageSize < 1 SET @PageSize = 25;
    IF @PageSize > 500 SET @PageSize = 500;

    SET @SearchText = LTRIM(RTRIM(@SearchText));
    IF @SearchText = '' SET @SearchText = NULL;

    SELECT
        ISNULL(e.[ErrorLogID], 0) AS [ErrorID],
        e.[CorrelationId],
        e.[Module],
        e.[ProcName],
        e.[ErrorNumber],
        e.[ErrorSeverity],
        e.[ErrorState],
        e.[ErrorProcedure],
        e.[ErrorLine],
        e.[ErrorMessage],
        e.[StackTrace],
        e.[RequestPath],
        e.[HttpMethod],
        CONVERT(VARCHAR(30), ISNULL(e.[ErrorDate], e.[CreatedDate]), 127) AS [ErrorDate],
        e.[UserID],
        e.[IPAddress],
        e.[UserAgent],
        COUNT(*) OVER() AS [TotalCount]
    FROM [dbo].[ErrorLog] e
    WHERE (@Module IS NULL OR e.[Module] = @Module)
      AND (@CorrelationId IS NULL OR e.[CorrelationId] = @CorrelationId)
      AND (@StartDate IS NULL OR ISNULL(e.[ErrorDate], e.[CreatedDate]) >= @StartDate)
      AND (@EndDate IS NULL OR ISNULL(e.[ErrorDate], e.[CreatedDate]) <= @EndDate)
      AND (
          @SearchText IS NULL
          OR e.[ErrorMessage] LIKE '%' + @SearchText + '%'
          OR e.[ProcName] LIKE '%' + @SearchText + '%'
          OR e.[CorrelationId] LIKE '%' + @SearchText + '%'
          OR e.[UserID] LIKE '%' + @SearchText + '%'
          OR e.[RequestPath] LIKE '%' + @SearchText + '%'
      )
    ORDER BY ISNULL(e.[ErrorDate], e.[CreatedDate]) DESC, e.[ErrorLogID] DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

-- [dbo].[usp_GetAuditTrail] is authoritatively maintained in Admin_Auth_Audit_StoredProcedures.sql.

PRINT '==================================================================';
PRINT 'Audit Trail Stored Procedures Deployed Successfully';
PRINT '==================================================================';
GO
