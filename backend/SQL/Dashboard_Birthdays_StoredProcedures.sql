-- ============================================================================
-- File        : backend/SQL/Dashboard_Birthdays_StoredProcedures.sql
-- Purpose     : Privacy-safe upcoming employee birthdays stored procedure
--               handling year-end (Dec -> Jan) rollover and Feb 29 leap years.
-- ============================================================================
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[GetUpcomingEmployeeBirthdays]
(
    @LoginID   NVARCHAR(100) = NULL,
    @DaysAhead INT           = 30
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @DaysAhead IS NULL OR @DaysAhead < 0
        SET @DaysAhead = 30;
    IF @DaysAhead > 365
        SET @DaysAhead = 365;

    DECLARE @Today DATE = CAST(GETDATE() AS DATE);
    DECLARE @ThisYear INT = YEAR(@Today);

    ;WITH BirthdayCandidates AS (
        SELECT
            e.[EmployeeNumber],
            COALESCE(
                NULLIF(LTRIM(RTRIM(e.[DisplayName])), N''),
                NULLIF(LTRIM(RTRIM(CONCAT(ISNULL(e.[FirstName], N''), N' ', ISNULL(e.[LastName], N'')))), N''),
                e.[EmployeeNumber],
                N'Employee'
            ) AS [DisplayName],
            d.[DepartmentName],
            des.[DesignationName],
            YEAR(e.[DateOfBirth]) AS [BirthYear],
            MONTH(e.[DateOfBirth]) AS [BirthdayMonth],
            DAY(e.[DateOfBirth])   AS [BirthdayDay],
            CASE
                WHEN DATEADD(YEAR, @ThisYear - YEAR(e.[DateOfBirth]), e.[DateOfBirth]) < @Today
                    THEN DATEADD(YEAR, (@ThisYear - YEAR(e.[DateOfBirth])) + 1, e.[DateOfBirth])
                ELSE DATEADD(YEAR, @ThisYear - YEAR(e.[DateOfBirth]), e.[DateOfBirth])
            END AS [NextBirthdayDate],
            CASE
                WHEN @LoginID IS NOT NULL AND e.[LoginID] = @LoginID THEN CAST(1 AS BIT)
                ELSE CAST(0 AS BIT)
            END AS [IsCurrentUser]
        FROM [dbo].[GP_Employees] e
        LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
        LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
        WHERE e.[IsActive] = 1
          AND e.[DateOfBirth] IS NOT NULL
          AND e.[DateOfBirth] <= @Today
          AND (e.[TerminationDate] IS NULL OR e.[TerminationDate] >= @Today)
    )
    SELECT
        [EmployeeNumber],
        [DisplayName],
        [DepartmentName],
        [DesignationName],
        [BirthdayMonth],
        [BirthdayDay],
        YEAR([NextBirthdayDate]) - [BirthYear] AS [TurningAge],
        CONVERT(VARCHAR(10), [NextBirthdayDate], 120) AS [NextBirthdayDate],
        DATEDIFF(DAY, @Today, [NextBirthdayDate])     AS [DaysUntilBirthday],
        CASE
            WHEN DATEDIFF(DAY, @Today, [NextBirthdayDate]) = 0 THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS [IsToday],
        [IsCurrentUser]
    FROM BirthdayCandidates
    WHERE DATEDIFF(DAY, @Today, [NextBirthdayDate]) BETWEEN 0 AND @DaysAhead
    ORDER BY
        DATEDIFF(DAY, @Today, [NextBirthdayDate]) ASC,
        [DisplayName] ASC;
END
GO
