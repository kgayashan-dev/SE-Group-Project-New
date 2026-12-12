-- ============================================================================
-- File: backend/SQL/PayrollSettings_StoredProcedures.sql
-- Description: Canonical Stored Procedures for Payroll Settings Management
-- Architecture: Secure, Database-Driven, Transactional, Audited, Idempotent
-- AccessID: 7006 (Payroll Settings Management)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. PROCEDURE: dbo.GetPayrollSettingsById
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollSettingsById]
    @SettingID INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        s.[SettingID],
        s.[SettingCode],
        s.[SettingName],
        s.[Description],
        s.[StandardDailyHours],
        s.[OvertimeMultiplier],
        s.[OvertimeCalculationPolicy],
        s.[UnpaidLeaveCalculationPolicy],
        s.[MissingAttendancePolicy],
        s.[RequireApprovedAttendance],
        s.[RequireApprovedOvertime],
        s.[OvertimeSalaryComponentID],
        ot.[ComponentCode] AS [OvertimeComponentCode],
        ot.[ComponentName] AS [OvertimeComponentName],
        s.[UnpaidLeaveSalaryComponentID],
        ul.[ComponentCode] AS [UnpaidLeaveComponentCode],
        ul.[ComponentName] AS [UnpaidLeaveComponentName],
        s.[OvertimeMinimumMinutes],
        s.[OvertimeRoundingMethod],
        s.[OvertimeRoundingIntervalMinutes],
        s.[OvertimeDailyThresholdMinutes],
        s.[OvertimeWeeklyThresholdMinutes],
        s.[ExcludeBreakMinutesFromOvertime],
        s.[HolidayOvertimeMultiplier],
        s.[RestDayOvertimeMultiplier],
        s.[CurrencyRoundingScale],
        s.[CurrencyRoundingMethod],
        ISNULL(s.[EnableEpfEtf], 1) AS [EnableEpfEtf],
        ISNULL(s.[EmployeeEpfRate], 8.00) AS [EmployeeEpfRate],
        ISNULL(s.[EmployerEpfRate], 12.00) AS [EmployerEpfRate],
        ISNULL(s.[EmployerEtfRate], 3.00) AS [EmployerEtfRate],
        s.[EmployeeEpfComponentID],
        epfEmp.[ComponentCode] AS [EmployeeEpfComponentCode],
        epfEmp.[ComponentName] AS [EmployeeEpfComponentName],
        s.[EmployerEpfComponentID],
        epfEmpr.[ComponentCode] AS [EmployerEpfComponentCode],
        epfEmpr.[ComponentName] AS [EmployerEpfComponentName],
        s.[EmployerEtfComponentID],
        etfEmpr.[ComponentCode] AS [EmployerEtfComponentCode],
        etfEmpr.[ComponentName] AS [EmployerEtfComponentName],
        s.[EffectiveFrom],
        s.[EffectiveTo],
        s.[IsActive],
        s.[CreatedDate],
        s.[CreatedBy],
        s.[UpdatedDate],
        s.[UpdatedBy],
        CASE 
            WHEN s.[StandardDailyHours] IS NOT NULL AND s.[StandardDailyHours] > 0
             AND s.[MissingAttendancePolicy] IN ('BLOCK_EMPLOYEE', 'BLOCK_BATCH', 'MARK_ABSENT', 'IGNORE_WITH_WARNING', 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT')
             AND s.[OvertimeCalculationPolicy] IN ('BASIC_HOURLY', 'GROSS_HOURLY', 'NONE')
             AND (s.[OvertimeCalculationPolicy] = 'NONE' OR (s.[OvertimeMultiplier] > 0 AND ot.[SalaryComponentID] IS NOT NULL AND ot.[IsActive] = 1))
             AND s.[UnpaidLeaveCalculationPolicy] IN ('BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE')
             AND (s.[UnpaidLeaveCalculationPolicy] = 'NONE' OR (ul.[SalaryComponentID] IS NOT NULL AND ul.[IsActive] = 1))
             AND (s.[EffectiveTo] IS NULL OR s.[EffectiveTo] >= CAST(GETDATE() AS DATE))
            THEN 1 ELSE 0 
        END AS [IsConfiguredAndReady]
    FROM [dbo].[GP_PayrollSettings] s
    LEFT JOIN [dbo].[GP_SalaryComponents] ot ON s.[OvertimeSalaryComponentID] = ot.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] ul ON s.[UnpaidLeaveSalaryComponentID] = ul.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] epfEmp ON s.[EmployeeEpfComponentID] = epfEmp.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] epfEmpr ON s.[EmployerEpfComponentID] = epfEmpr.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] etfEmpr ON s.[EmployerEtfComponentID] = etfEmpr.[SalaryComponentID]
    WHERE s.[SettingID] = @SettingID;
END
GO

-- ============================================================================
-- 2. PROCEDURE: dbo.InsertOrUpdatePayrollSettings
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[InsertOrUpdatePayrollSettings]
    @Action                           CHAR(1),          -- 'I' = Insert, 'U' = Update
    @SettingID                        INT            = NULL,
    @SettingCode                      NVARCHAR(50),
    @SettingName                      NVARCHAR(150),
    @Description                      NVARCHAR(500)  = NULL,
    @StandardDailyHours               DECIMAL(5,2),
    @OvertimeMultiplier               DECIMAL(5,2)   = NULL,
    @OvertimeCalculationPolicy        NVARCHAR(50),     -- 'BASIC_HOURLY', 'GROSS_HOURLY', 'NONE'
    @UnpaidLeaveCalculationPolicy     NVARCHAR(50),     -- 'BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE'
    @MissingAttendancePolicy          NVARCHAR(50),     -- 'BLOCK_EMPLOYEE', 'BLOCK_BATCH', 'MARK_ABSENT', 'IGNORE_WITH_WARNING'
    @RequireApprovedAttendance        BIT,
    @RequireApprovedOvertime          BIT,
    @OvertimeSalaryComponentID        INT            = NULL,
    @UnpaidLeaveSalaryComponentID     INT            = NULL,
    @EffectiveFrom                    DATE           = NULL,
    @EffectiveTo                      DATE           = NULL,
    @BSPUserID                        NVARCHAR(100),
    -- Extended Enterprise Hardening Parameters (with backward-compatible defaults)
    @OvertimeMinimumMinutes           INT            = 0,
    @OvertimeRoundingMethod           NVARCHAR(50)   = 'NONE',
    @OvertimeRoundingIntervalMinutes  INT            = 1,
    @OvertimeDailyThresholdMinutes    INT            = 0,
    @OvertimeWeeklyThresholdMinutes   INT            = 0,
    @ExcludeBreakMinutesFromOvertime  BIT            = 0,
    @HolidayOvertimeMultiplier        DECIMAL(5,2)   = 2.00,
    @RestDayOvertimeMultiplier        DECIMAL(5,2)   = 1.50,
    @CurrencyRoundingScale            INT            = 2,
    @CurrencyRoundingMethod           NVARCHAR(50)   = 'AWAY_FROM_ZERO',
    -- Sri Lankan EPF / ETF Configuration Parameters
    @EnableEpfEtf                     BIT            = 1,
    @EmployeeEpfRate                  DECIMAL(5,2)   = 8.00,
    @EmployerEpfRate                  DECIMAL(5,2)   = 12.00,
    @EmployerEtfRate                  DECIMAL(5,2)   = 3.00,
    @EmployeeEpfComponentID           INT            = NULL,
    @EmployerEpfComponentID           INT            = NULL,
    @EmployerEtfComponentID           INT            = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- 1. Parameter Normalization
    SET @Action                      = UPPER(LTRIM(RTRIM(ISNULL(@Action, ''))));
    SET @SettingCode                = UPPER(LTRIM(RTRIM(ISNULL(@SettingCode, ''))));
    SET @SettingName                = LTRIM(RTRIM(ISNULL(@SettingName, '')));
    SET @Description                = LTRIM(RTRIM(@Description));
    SET @OvertimeCalculationPolicy   = UPPER(LTRIM(RTRIM(ISNULL(@OvertimeCalculationPolicy, 'NONE'))));
    SET @UnpaidLeaveCalculationPolicy= UPPER(LTRIM(RTRIM(ISNULL(@UnpaidLeaveCalculationPolicy, 'NONE'))));
    SET @MissingAttendancePolicy     = UPPER(LTRIM(RTRIM(ISNULL(@MissingAttendancePolicy, 'BLOCK_EMPLOYEE'))));
    SET @BSPUserID                  = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));

    -- Extended parameters normalization
    SET @OvertimeMinimumMinutes          = ISNULL(@OvertimeMinimumMinutes, 0);
    SET @OvertimeRoundingMethod          = UPPER(LTRIM(RTRIM(ISNULL(@OvertimeRoundingMethod, 'NONE'))));
    SET @OvertimeRoundingIntervalMinutes = CASE WHEN ISNULL(@OvertimeRoundingIntervalMinutes, 1) <= 0 THEN 1 ELSE @OvertimeRoundingIntervalMinutes END;
    SET @OvertimeDailyThresholdMinutes   = ISNULL(@OvertimeDailyThresholdMinutes, 0);
    SET @OvertimeWeeklyThresholdMinutes  = ISNULL(@OvertimeWeeklyThresholdMinutes, 0);
    SET @ExcludeBreakMinutesFromOvertime = ISNULL(@ExcludeBreakMinutesFromOvertime, 0);
    SET @HolidayOvertimeMultiplier       = ISNULL(@HolidayOvertimeMultiplier, 2.00);
    SET @RestDayOvertimeMultiplier       = ISNULL(@RestDayOvertimeMultiplier, 1.50);
    SET @CurrencyRoundingScale           = ISNULL(@CurrencyRoundingScale, 2);
    SET @CurrencyRoundingMethod          = UPPER(LTRIM(RTRIM(ISNULL(@CurrencyRoundingMethod, 'AWAY_FROM_ZERO'))));

    -- 2. Validate Action
    IF @Action NOT IN ('I', 'U')
        THROW 59314, 'Action must be ''I'' (Insert) or ''U'' (Update).', 1;

    -- 3. Validate User Context
    IF LEN(@BSPUserID) = 0
        THROW 59330, 'User context (BSPUserID) is required.', 1;

    -- 4. Validate SettingID for Update
    IF @Action = 'U'
    BEGIN
        IF @SettingID IS NULL OR @SettingID <= 0
            THROW 59301, 'Valid positive SettingID is required for update.', 1;

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_PayrollSettings] WHERE [SettingID] = @SettingID)
            THROW 59302, 'Payroll setting record not found.', 1;
    END

    -- 5. Validate SettingCode & SettingName
    IF LEN(@SettingCode) < 2
        THROW 59303, 'SettingCode is required and must be at least 2 characters.', 1;

    IF LEN(@SettingName) < 2
        THROW 59313, 'SettingName is required and must be at least 2 characters.', 1;

    -- Prevent Duplicate Code
    IF EXISTS (
        SELECT 1 FROM [dbo].[GP_PayrollSettings]
        WHERE [SettingCode] = @SettingCode
          AND (@Action = 'I' OR [SettingID] <> @SettingID)
    )
        THROW 59304, 'A payroll configuration with this SettingCode already exists.', 1;

    -- 6. Validate StandardDailyHours
    IF @StandardDailyHours IS NULL OR @StandardDailyHours <= 0.00 OR @StandardDailyHours > 24.00
        THROW 59305, 'StandardDailyHours must be greater than 0 and no more than 24 hours.', 1;

    -- 7. Validate Overtime Policy & Related Fields
    IF @OvertimeCalculationPolicy NOT IN ('BASIC_HOURLY', 'GROSS_HOURLY', 'NONE')
        THROW 59306, 'Invalid OvertimeCalculationPolicy. Permitted values: BASIC_HOURLY, GROSS_HOURLY, NONE.', 1;

    IF @OvertimeCalculationPolicy <> 'NONE'
    BEGIN
        IF @OvertimeMultiplier IS NULL OR @OvertimeMultiplier <= 0.00 OR @OvertimeMultiplier > 10.00
            THROW 59307, 'OvertimeMultiplier must be greater than 0.00 and no more than 10.00 when overtime calculation is enabled.', 1;

        IF @OvertimeSalaryComponentID IS NULL OR @OvertimeSalaryComponentID <= 0
            THROW 59308, 'OvertimeSalaryComponentID is required when overtime calculation is enabled.', 1;

        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_SalaryComponents]
            WHERE [SalaryComponentID] = @OvertimeSalaryComponentID
              AND [ComponentType] = 'EARNING'
              AND [IsActive] = 1
        )
            THROW 59308, 'OvertimeSalaryComponentID must reference an active EARNING salary component.', 1;
    END
    ELSE
    BEGIN
        -- If policy is NONE, clear multiplier and component
        SET @OvertimeMultiplier = NULL;
        SET @OvertimeSalaryComponentID = NULL;
    END

    -- 8. Validate Unpaid Leave Policy & Related Fields
    IF @UnpaidLeaveCalculationPolicy NOT IN ('BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE')
        THROW 59309, 'Invalid UnpaidLeaveCalculationPolicy. Permitted values: BASIC_FIXED_30_DAYS, BASIC_SCHEDULED_DAYS, BASIC_CALENDAR_DAYS, NONE.', 1;

    IF @UnpaidLeaveCalculationPolicy <> 'NONE'
    BEGIN
        IF @UnpaidLeaveSalaryComponentID IS NULL OR @UnpaidLeaveSalaryComponentID <= 0
            THROW 59310, 'UnpaidLeaveSalaryComponentID is required when unpaid leave calculation is enabled.', 1;

        IF NOT EXISTS (
            SELECT 1 FROM [dbo].[GP_SalaryComponents]
            WHERE [SalaryComponentID] = @UnpaidLeaveSalaryComponentID
              AND [ComponentType] = 'DEDUCTION'
              AND [IsActive] = 1
        )
            THROW 59310, 'UnpaidLeaveSalaryComponentID must reference an active DEDUCTION salary component.', 1;
    END
    ELSE
    BEGIN
        -- If policy is NONE, clear component
        SET @UnpaidLeaveSalaryComponentID = NULL;
    END

    -- 9. Validate Missing Attendance Policy
    IF @MissingAttendancePolicy NOT IN ('BLOCK_EMPLOYEE', 'BLOCK_BATCH', 'MARK_ABSENT', 'IGNORE_WITH_WARNING', 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT')
        THROW 59311, 'Invalid MissingAttendancePolicy. Permitted values: BLOCK_EMPLOYEE, BLOCK_BATCH, MARK_ABSENT, IGNORE_WITH_WARNING, BLOCK, WARN_FULL_ATTENDANCE, DEDUCT_AS_ABSENT.', 1;

    -- 10. Validate Effective Dates & EPF/ETF Rates
    IF @EffectiveFrom IS NOT NULL AND @EffectiveTo IS NOT NULL AND @EffectiveTo < @EffectiveFrom
        THROW 59312, 'EffectiveTo cannot be earlier than EffectiveFrom.', 1;

    SET @EnableEpfEtf = ISNULL(@EnableEpfEtf, 1);
    SET @EmployeeEpfRate = ISNULL(@EmployeeEpfRate, 8.00);
    SET @EmployerEpfRate = ISNULL(@EmployerEpfRate, 12.00);
    SET @EmployerEtfRate = ISNULL(@EmployerEtfRate, 3.00);

    IF @EmployeeEpfRate < 0 OR @EmployeeEpfRate > 100 OR @EmployerEpfRate < 0 OR @EmployerEpfRate > 100 OR @EmployerEtfRate < 0 OR @EmployerEtfRate > 100
        THROW 59313, 'EPF and ETF contribution rates must be between 0 and 100 percent.', 1;

    IF @EnableEpfEtf = 1
    BEGIN
        IF @EmployeeEpfComponentID IS NULL
            SET @EmployeeEpfComponentID = (SELECT TOP 1 [SalaryComponentID] FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'DED-EPF8' AND [IsActive] = 1);
        IF @EmployerEpfComponentID IS NULL
            SET @EmployerEpfComponentID = (SELECT TOP 1 [SalaryComponentID] FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'CONT-EPF12' AND [IsActive] = 1);
        IF @EmployerEtfComponentID IS NULL
            SET @EmployerEtfComponentID = (SELECT TOP 1 [SalaryComponentID] FROM [dbo].[GP_SalaryComponents] WHERE [ComponentCode] = N'CONT-ETF3' AND [IsActive] = 1);
    END

    -- 11. Transactional Execution & Audit Logging
    DECLARE @LocalTran BIT = 0;
    IF @@TRANCOUNT = 0
    BEGIN
        BEGIN TRANSACTION;
        SET @LocalTran = 1;
    END

    BEGIN TRY
        DECLARE @SavedSettingID INT;
        DECLARE @AuditOldValues NVARCHAR(MAX) = NULL;
        DECLARE @AuditNewValues NVARCHAR(MAX) = NULL;

        IF @Action = 'I'
        BEGIN
            INSERT INTO [dbo].[GP_PayrollSettings] (
                [SettingCode],
                [SettingName],
                [Description],
                [StandardDailyHours],
                [OvertimeMultiplier],
                [OvertimeCalculationPolicy],
                [UnpaidLeaveCalculationPolicy],
                [MissingAttendancePolicy],
                [RequireApprovedAttendance],
                [RequireApprovedOvertime],
                [OvertimeSalaryComponentID],
                [UnpaidLeaveSalaryComponentID],
                [OvertimeMinimumMinutes],
                [OvertimeRoundingMethod],
                [OvertimeRoundingIntervalMinutes],
                [OvertimeDailyThresholdMinutes],
                [OvertimeWeeklyThresholdMinutes],
                [ExcludeBreakMinutesFromOvertime],
                [HolidayOvertimeMultiplier],
                [RestDayOvertimeMultiplier],
                [CurrencyRoundingScale],
                [CurrencyRoundingMethod],
                [EnableEpfEtf],
                [EmployeeEpfRate],
                [EmployerEpfRate],
                [EmployerEtfRate],
                [EmployeeEpfComponentID],
                [EmployerEpfComponentID],
                [EmployerEtfComponentID],
                [EffectiveFrom],
                [EffectiveTo],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            )
            VALUES (
                @SettingCode,
                @SettingName,
                @Description,
                @StandardDailyHours,
                @OvertimeMultiplier,
                @OvertimeCalculationPolicy,
                @UnpaidLeaveCalculationPolicy,
                @MissingAttendancePolicy,
                ISNULL(@RequireApprovedAttendance, 1),
                ISNULL(@RequireApprovedOvertime, 1),
                @OvertimeSalaryComponentID,
                @UnpaidLeaveSalaryComponentID,
                @OvertimeMinimumMinutes,
                @OvertimeRoundingMethod,
                @OvertimeRoundingIntervalMinutes,
                @OvertimeDailyThresholdMinutes,
                @OvertimeWeeklyThresholdMinutes,
                @ExcludeBreakMinutesFromOvertime,
                @HolidayOvertimeMultiplier,
                @RestDayOvertimeMultiplier,
                @CurrencyRoundingScale,
                @CurrencyRoundingMethod,
                @EnableEpfEtf,
                @EmployeeEpfRate,
                @EmployerEpfRate,
                @EmployerEtfRate,
                @EmployeeEpfComponentID,
                @EmployerEpfComponentID,
                @EmployerEtfComponentID,
                @EffectiveFrom,
                @EffectiveTo,
                0, -- New records are inactive by default; explicit activation required
                GETDATE(),
                @BSPUserID
            );

            SET @SavedSettingID = SCOPE_IDENTITY();

            SET @AuditNewValues = (
                SELECT
                    @SavedSettingID AS [SettingID],
                    @SettingCode AS [SettingCode],
                    @SettingName AS [SettingName],
                    @StandardDailyHours AS [StandardDailyHours],
                    @OvertimeCalculationPolicy AS [OvertimeCalculationPolicy],
                    @UnpaidLeaveCalculationPolicy AS [UnpaidLeaveCalculationPolicy],
                    @MissingAttendancePolicy AS [MissingAttendancePolicy]
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            );

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName   = 'GP_PayrollSettings',
                @RecordId    = @SavedSettingID,
                @ActionType  = 'INSERT',
                @OldValues   = NULL,
                @NewValues   = @AuditNewValues,
                @Module      = 'Payroll',
                @Narration   = 'Created new payroll settings configuration',
                @UserId      = @BSPUserID;
        END
        ELSE IF @Action = 'U'
        BEGIN
            SET @SavedSettingID = @SettingID;

            SET @AuditOldValues = (
                SELECT
                    s.[SettingID],
                    s.[SettingCode],
                    s.[SettingName],
                    s.[StandardDailyHours],
                    s.[OvertimeCalculationPolicy],
                    s.[UnpaidLeaveCalculationPolicy],
                    s.[MissingAttendancePolicy],
                    s.[IsActive]
                FROM [dbo].[GP_PayrollSettings] s
                WHERE s.[SettingID] = @SavedSettingID
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            );

            UPDATE [dbo].[GP_PayrollSettings]
            SET [SettingCode]                   = @SettingCode,
                [SettingName]                   = @SettingName,
                [Description]                   = @Description,
                [StandardDailyHours]            = @StandardDailyHours,
                [OvertimeMultiplier]            = @OvertimeMultiplier,
                [OvertimeCalculationPolicy]     = @OvertimeCalculationPolicy,
                [UnpaidLeaveCalculationPolicy]  = @UnpaidLeaveCalculationPolicy,
                [MissingAttendancePolicy]       = @MissingAttendancePolicy,
                [RequireApprovedAttendance]     = ISNULL(@RequireApprovedAttendance, 1),
                [RequireApprovedOvertime]       = ISNULL(@RequireApprovedOvertime, 1),
                [OvertimeSalaryComponentID]     = @OvertimeSalaryComponentID,
                [UnpaidLeaveSalaryComponentID]  = @UnpaidLeaveSalaryComponentID,
                [OvertimeMinimumMinutes]        = @OvertimeMinimumMinutes,
                [OvertimeRoundingMethod]        = @OvertimeRoundingMethod,
                [OvertimeRoundingIntervalMinutes] = @OvertimeRoundingIntervalMinutes,
                [OvertimeDailyThresholdMinutes] = @OvertimeDailyThresholdMinutes,
                [OvertimeWeeklyThresholdMinutes]= @OvertimeWeeklyThresholdMinutes,
                [ExcludeBreakMinutesFromOvertime]= @ExcludeBreakMinutesFromOvertime,
                [HolidayOvertimeMultiplier]     = @HolidayOvertimeMultiplier,
                [RestDayOvertimeMultiplier]     = @RestDayOvertimeMultiplier,
                [CurrencyRoundingScale]         = @CurrencyRoundingScale,
                [CurrencyRoundingMethod]        = @CurrencyRoundingMethod,
                [EnableEpfEtf]                  = @EnableEpfEtf,
                [EmployeeEpfRate]               = @EmployeeEpfRate,
                [EmployerEpfRate]               = @EmployerEpfRate,
                [EmployerEtfRate]               = @EmployerEtfRate,
                [EmployeeEpfComponentID]        = @EmployeeEpfComponentID,
                [EmployerEpfComponentID]        = @EmployerEpfComponentID,
                [EmployerEtfComponentID]        = @EmployerEtfComponentID,
                [EffectiveFrom]                 = @EffectiveFrom,
                [EffectiveTo]                   = @EffectiveTo,
                [UpdatedDate]                   = GETDATE(),
                [UpdatedBy]                     = @BSPUserID
            WHERE [SettingID] = @SavedSettingID;

            SET @AuditNewValues = (
                SELECT
                    @SavedSettingID AS [SettingID],
                    @SettingCode AS [SettingCode],
                    @SettingName AS [SettingName],
                    @StandardDailyHours AS [StandardDailyHours],
                    @OvertimeCalculationPolicy AS [OvertimeCalculationPolicy],
                    @UnpaidLeaveCalculationPolicy AS [UnpaidLeaveCalculationPolicy],
                    @MissingAttendancePolicy AS [MissingAttendancePolicy]
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            );

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName   = 'GP_PayrollSettings',
                @RecordId    = @SavedSettingID,
                @ActionType  = 'UPDATE',
                @OldValues   = @AuditOldValues,
                @NewValues   = @AuditNewValues,
                @Module      = 'Payroll',
                @Narration   = 'Updated payroll settings configuration',
                @UserId      = @BSPUserID;
        END

        IF @LocalTran = 1
            COMMIT TRANSACTION;

        -- Return the saved record with joined components
        EXEC [dbo].[GetPayrollSettingsById] @SettingID = @SavedSettingID;
    END TRY
    BEGIN CATCH
        IF @LocalTran = 1 AND @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============================================================================
-- 3. PROCEDURE: dbo.GetPayrollSettingsList
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollSettingsList]
    @SearchText     NVARCHAR(100) = NULL,
    @IsActive       BIT           = NULL,
    @EffectiveDate  DATE          = NULL,
    @PageNumber     INT           = 1,
    @PageSize       INT           = 50
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = LTRIM(RTRIM(@SearchText));
    IF @SearchText = '' SET @SearchText = NULL;

    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize   = CASE WHEN @PageSize < 1 THEN 50 WHEN @PageSize > 500 THEN 500 ELSE @PageSize END;

    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    ;WITH FilteredSettings AS (
        SELECT
            s.[SettingID],
            s.[SettingCode],
            s.[SettingName],
            s.[Description],
            s.[StandardDailyHours],
            s.[OvertimeMultiplier],
            s.[OvertimeCalculationPolicy],
            s.[UnpaidLeaveCalculationPolicy],
            s.[MissingAttendancePolicy],
            s.[RequireApprovedAttendance],
            s.[RequireApprovedOvertime],
            s.[OvertimeSalaryComponentID],
            ot.[ComponentCode] AS [OvertimeComponentCode],
            ot.[ComponentName] AS [OvertimeComponentName],
            s.[UnpaidLeaveSalaryComponentID],
            ul.[ComponentCode] AS [UnpaidLeaveComponentCode],
            ul.[ComponentName] AS [UnpaidLeaveComponentName],
            ISNULL(s.[EnableEpfEtf], 1) AS [EnableEpfEtf],
            ISNULL(s.[EmployeeEpfRate], 8.00) AS [EmployeeEpfRate],
            ISNULL(s.[EmployerEpfRate], 12.00) AS [EmployerEpfRate],
            ISNULL(s.[EmployerEtfRate], 3.00) AS [EmployerEtfRate],
            s.[EmployeeEpfComponentID],
            s.[EmployerEpfComponentID],
            s.[EmployerEtfComponentID],
            s.[EffectiveFrom],
            s.[EffectiveTo],
            s.[IsActive],
            s.[CreatedDate],
            s.[CreatedBy],
            s.[UpdatedDate],
            s.[UpdatedBy],
            CASE 
                WHEN s.[StandardDailyHours] IS NOT NULL AND s.[StandardDailyHours] > 0
                 AND s.[MissingAttendancePolicy] IN ('BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT')
                 AND s.[OvertimeCalculationPolicy] IN ('BASIC_HOURLY', 'GROSS_HOURLY', 'NONE')
                 AND (s.[OvertimeCalculationPolicy] = 'NONE' OR (s.[OvertimeMultiplier] > 0 AND ot.[SalaryComponentID] IS NOT NULL AND ot.[IsActive] = 1))
                 AND s.[UnpaidLeaveCalculationPolicy] IN ('BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE')
                 AND (s.[UnpaidLeaveCalculationPolicy] = 'NONE' OR (ul.[SalaryComponentID] IS NOT NULL AND ul.[IsActive] = 1))
                 AND (s.[EffectiveTo] IS NULL OR s.[EffectiveTo] >= CAST(GETDATE() AS DATE))
                THEN 1 ELSE 0 
            END AS [IsConfiguredAndReady]
        FROM [dbo].[GP_PayrollSettings] s
        LEFT JOIN [dbo].[GP_SalaryComponents] ot ON s.[OvertimeSalaryComponentID] = ot.[SalaryComponentID]
        LEFT JOIN [dbo].[GP_SalaryComponents] ul ON s.[UnpaidLeaveSalaryComponentID] = ul.[SalaryComponentID]
        WHERE (@IsActive IS NULL OR s.[IsActive] = @IsActive)
          AND (@EffectiveDate IS NULL OR (
                (s.[EffectiveFrom] IS NULL OR s.[EffectiveFrom] <= @EffectiveDate)
            AND (s.[EffectiveTo] IS NULL OR s.[EffectiveTo] >= @EffectiveDate)
          ))
          AND (@SearchText IS NULL OR (
                s.[SettingCode] LIKE '%' + @SearchText + '%'
             OR s.[SettingName] LIKE '%' + @SearchText + '%'
             OR s.[Description] LIKE '%' + @SearchText + '%'
             OR s.[OvertimeCalculationPolicy] LIKE '%' + @SearchText + '%'
             OR s.[MissingAttendancePolicy] LIKE '%' + @SearchText + '%'
          ))
    )
    SELECT
        COUNT(1) OVER() AS [TotalCount],
        f.*
    FROM FilteredSettings f
    ORDER BY f.[IsActive] DESC, f.[CreatedDate] DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

-- ============================================================================
-- 4. PROCEDURE: dbo.GetActivePayrollSettings
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetActivePayrollSettings]
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ActiveCount INT = 0;
    SELECT @ActiveCount = COUNT(*) FROM [dbo].[GP_PayrollSettings] WHERE [IsActive] = 1;

    IF @ActiveCount > 1
        THROW 59325, 'Multiple active organizational payroll settings found. Ambiguous configuration state.', 1;

    SELECT TOP 1
        s.[SettingID],
        s.[SettingCode],
        s.[SettingName],
        s.[Description],
        s.[StandardDailyHours],
        s.[OvertimeMultiplier],
        s.[OvertimeCalculationPolicy],
        s.[UnpaidLeaveCalculationPolicy],
        s.[MissingAttendancePolicy],
        s.[RequireApprovedAttendance],
        s.[RequireApprovedOvertime],
        s.[OvertimeSalaryComponentID],
        ot.[ComponentCode] AS [OvertimeComponentCode],
        ot.[ComponentName] AS [OvertimeComponentName],
        s.[UnpaidLeaveSalaryComponentID],
        ul.[ComponentCode] AS [UnpaidLeaveComponentCode],
        ul.[ComponentName] AS [UnpaidLeaveComponentName],
        s.[OvertimeMinimumMinutes],
        s.[OvertimeRoundingMethod],
        s.[OvertimeRoundingIntervalMinutes],
        s.[OvertimeDailyThresholdMinutes],
        s.[OvertimeWeeklyThresholdMinutes],
        s.[ExcludeBreakMinutesFromOvertime],
        s.[HolidayOvertimeMultiplier],
        s.[RestDayOvertimeMultiplier],
        s.[CurrencyRoundingScale],
        s.[CurrencyRoundingMethod],
        ISNULL(s.[EnableEpfEtf], 1) AS [EnableEpfEtf],
        ISNULL(s.[EmployeeEpfRate], 8.00) AS [EmployeeEpfRate],
        ISNULL(s.[EmployerEpfRate], 12.00) AS [EmployerEpfRate],
        ISNULL(s.[EmployerEtfRate], 3.00) AS [EmployerEtfRate],
        s.[EmployeeEpfComponentID],
        epfEmp.[ComponentCode] AS [EmployeeEpfComponentCode],
        epfEmp.[ComponentName] AS [EmployeeEpfComponentName],
        s.[EmployerEpfComponentID],
        epfEmpr.[ComponentCode] AS [EmployerEpfComponentCode],
        epfEmpr.[ComponentName] AS [EmployerEpfComponentName],
        s.[EmployerEtfComponentID],
        etfEmpr.[ComponentCode] AS [EmployerEtfComponentCode],
        etfEmpr.[ComponentName] AS [EmployerEtfComponentName],
        s.[EffectiveFrom],
        s.[EffectiveTo],
        s.[IsActive],
        s.[CreatedDate],
        s.[CreatedBy],
        s.[UpdatedDate],
        s.[UpdatedBy],
        CASE 
            WHEN s.[StandardDailyHours] IS NOT NULL AND s.[StandardDailyHours] > 0
             AND s.[MissingAttendancePolicy] IN ('BLOCK_EMPLOYEE', 'BLOCK_BATCH', 'MARK_ABSENT', 'IGNORE_WITH_WARNING', 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT')
             AND s.[OvertimeCalculationPolicy] IN ('BASIC_HOURLY', 'GROSS_HOURLY', 'NONE')
             AND (s.[OvertimeCalculationPolicy] = 'NONE' OR (s.[OvertimeMultiplier] > 0 AND ot.[SalaryComponentID] IS NOT NULL AND ot.[IsActive] = 1))
             AND s.[UnpaidLeaveCalculationPolicy] IN ('BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE')
             AND (s.[UnpaidLeaveCalculationPolicy] = 'NONE' OR (ul.[SalaryComponentID] IS NOT NULL AND ul.[IsActive] = 1))
             AND (s.[EffectiveTo] IS NULL OR s.[EffectiveTo] >= CAST(GETDATE() AS DATE))
            THEN 1 ELSE 0 
        END AS [IsConfiguredAndReady]
    FROM [dbo].[GP_PayrollSettings] s
    LEFT JOIN [dbo].[GP_SalaryComponents] ot ON s.[OvertimeSalaryComponentID] = ot.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] ul ON s.[UnpaidLeaveSalaryComponentID] = ul.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] epfEmp ON s.[EmployeeEpfComponentID] = epfEmp.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] epfEmpr ON s.[EmployerEpfComponentID] = epfEmpr.[SalaryComponentID]
    LEFT JOIN [dbo].[GP_SalaryComponents] etfEmpr ON s.[EmployerEtfComponentID] = etfEmpr.[SalaryComponentID]
    WHERE s.[IsActive] = 1;
END
GO

-- ============================================================================
-- 5. PROCEDURE: dbo.SetPayrollSettingsActiveStatus
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[SetPayrollSettingsActiveStatus]
    @SettingID                             INT,
    @IsActive                              BIT,
    @AllowDeactivationWithoutReplacement  BIT = 0,
    @BSPUserID                             NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @BSPUserID = LTRIM(RTRIM(ISNULL(@BSPUserID, '')));
    IF LEN(@BSPUserID) = 0
        THROW 59330, 'User context (BSPUserID) is required.', 1;

    IF @SettingID IS NULL OR @SettingID <= 0
        THROW 59301, 'Valid positive SettingID is required.', 1;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_PayrollSettings] WHERE [SettingID] = @SettingID)
        THROW 59302, 'Payroll setting record not found.', 1;

    DECLARE @CurrentActiveState BIT;
    SELECT @CurrentActiveState = [IsActive] FROM [dbo].[GP_PayrollSettings] WHERE [SettingID] = @SettingID;

    -- If already in requested state, return immediately
    IF @CurrentActiveState = @IsActive
    BEGIN
        EXEC [dbo].[GetPayrollSettingsById] @SettingID = @SettingID;
        RETURN;
    END

    -- Handle Activation
    IF @IsActive = 1
    BEGIN
        -- Complete validation before activation
        DECLARE @StdHours DECIMAL(5,2);
        DECLARE @OtPolicy NVARCHAR(50);
        DECLARE @OtMult DECIMAL(5,2);
        DECLARE @OtCompID INT;
        DECLARE @UnpaidPolicy NVARCHAR(50);
        DECLARE @UnpaidCompID INT;
        DECLARE @MissingPolicy NVARCHAR(50);
        DECLARE @EffTo DATE;

        SELECT
            @StdHours     = s.[StandardDailyHours],
            @OtPolicy     = UPPER(LTRIM(RTRIM(s.[OvertimeCalculationPolicy]))),
            @OtMult       = s.[OvertimeMultiplier],
            @OtCompID     = s.[OvertimeSalaryComponentID],
            @UnpaidPolicy = UPPER(LTRIM(RTRIM(s.[UnpaidLeaveCalculationPolicy]))),
            @UnpaidCompID = s.[UnpaidLeaveSalaryComponentID],
            @MissingPolicy= UPPER(LTRIM(RTRIM(s.[MissingAttendancePolicy]))),
            @EffTo        = s.[EffectiveTo]
        FROM [dbo].[GP_PayrollSettings] s
        WHERE s.[SettingID] = @SettingID;

        IF @StdHours IS NULL OR @StdHours <= 0.00 OR @StdHours > 24.00
            THROW 59321, 'Cannot activate settings: StandardDailyHours is unconfigured or invalid (must be between 0.01 and 24.00).', 1;

        IF @MissingPolicy IS NULL OR @MissingPolicy NOT IN ('BLOCK_EMPLOYEE', 'BLOCK_BATCH', 'MARK_ABSENT', 'IGNORE_WITH_WARNING', 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT')
            THROW 59321, 'Cannot activate settings: MissingAttendancePolicy is unconfigured or invalid.', 1;

        IF @OtPolicy IS NULL OR @OtPolicy NOT IN ('BASIC_HOURLY', 'GROSS_HOURLY', 'NONE')
            THROW 59321, 'Cannot activate settings: OvertimeCalculationPolicy is invalid.', 1;

        IF @OtPolicy <> 'NONE'
        BEGIN
            IF @OtMult IS NULL OR @OtMult <= 0.00
                THROW 59321, 'Cannot activate settings: OvertimeMultiplier must be positive when overtime is enabled.', 1;

            IF @OtCompID IS NULL OR NOT EXISTS (
                SELECT 1 FROM [dbo].[GP_SalaryComponents]
                WHERE [SalaryComponentID] = @OtCompID AND [ComponentType] = 'EARNING' AND [IsActive] = 1
            )
                THROW 59321, 'Cannot activate settings: Overtime salary component is missing, inactive, or not an EARNING component.', 1;
        END

        IF @UnpaidPolicy IS NULL OR @UnpaidPolicy NOT IN ('BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE')
            THROW 59321, 'Cannot activate settings: UnpaidLeaveCalculationPolicy is invalid.', 1;

        IF @UnpaidPolicy <> 'NONE'
        BEGIN
            IF @UnpaidCompID IS NULL OR NOT EXISTS (
                SELECT 1 FROM [dbo].[GP_SalaryComponents]
                WHERE [SalaryComponentID] = @UnpaidCompID AND [ComponentType] = 'DEDUCTION' AND [IsActive] = 1
            )
                THROW 59321, 'Cannot activate settings: Unpaid leave salary component is missing, inactive, or not a DEDUCTION component.', 1;
        END

        IF @EffTo IS NOT NULL AND @EffTo < CAST(GETDATE() AS DATE)
            THROW 59321, 'Cannot activate settings: Configuration has expired (EffectiveTo is in the past).', 1;
    END
    ELSE
    BEGIN
        -- Handle Deactivation
        IF @CurrentActiveState = 1 AND ISNULL(@AllowDeactivationWithoutReplacement, 0) = 0
            THROW 59320, 'Deactivating this configuration will leave the payroll engine without an active policy. Pass AllowDeactivationWithoutReplacement = 1 to confirm deactivation.', 1;
    END

    -- Execute Atomic Activation / Deactivation with Table Lock
    DECLARE @LocalTran BIT = 0;
    IF @@TRANCOUNT = 0
    BEGIN
        BEGIN TRANSACTION;
        SET @LocalTran = 1;
    END

    BEGIN TRY
        -- Hold lock to prevent concurrent activations
        DECLARE @PrevActiveID INT = NULL;
        SELECT @PrevActiveID = [SettingID]
        FROM [dbo].[GP_PayrollSettings] WITH (TABLOCKX)
        WHERE [IsActive] = 1 AND [SettingID] <> @SettingID;

        IF @IsActive = 1
        BEGIN
            -- Deactivate previous active configuration(s)
            IF @PrevActiveID IS NOT NULL
            BEGIN
                UPDATE [dbo].[GP_PayrollSettings]
                SET [IsActive]    = 0,
                    [UpdatedDate] = GETDATE(),
                    [UpdatedBy]   = @BSPUserID
                WHERE [IsActive] = 1 AND [SettingID] <> @SettingID;

                EXEC [dbo].[usp_InsertAuditTrail]
                    @TableName   = 'GP_PayrollSettings',
                    @RecordId    = @PrevActiveID,
                    @ActionType  = 'DEACTIVATE',
                    @OldValues   = '{"IsActive": 1}',
                    @NewValues   = '{"IsActive": 0}',
                    @Module      = 'Payroll',
                    @Narration   = 'Superseded by newly activated payroll configuration',
                    @UserId      = @BSPUserID;
            END

            -- Activate selected configuration
            UPDATE [dbo].[GP_PayrollSettings]
            SET [IsActive]    = 1,
                [UpdatedDate] = GETDATE(),
                [UpdatedBy]   = @BSPUserID
            WHERE [SettingID] = @SettingID;

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName   = 'GP_PayrollSettings',
                @RecordId    = @SettingID,
                @ActionType  = 'ACTIVATE',
                @OldValues   = '{"IsActive": 0}',
                @NewValues   = '{"IsActive": 1}',
                @Module      = 'Payroll',
                @Narration   = 'Activated payroll settings configuration as active organizational policy',
                @UserId      = @BSPUserID;
        END
        ELSE
        BEGIN
            -- Deactivate selected configuration
            UPDATE [dbo].[GP_PayrollSettings]
            SET [IsActive]    = 0,
                [UpdatedDate] = GETDATE(),
                [UpdatedBy]   = @BSPUserID
            WHERE [SettingID] = @SettingID;

            EXEC [dbo].[usp_InsertAuditTrail]
                @TableName   = 'GP_PayrollSettings',
                @RecordId    = @SettingID,
                @ActionType  = 'DEACTIVATE',
                @OldValues   = '{"IsActive": 1}',
                @NewValues   = '{"IsActive": 0}',
                @Module      = 'Payroll',
                @Narration   = 'Deactivated payroll settings configuration',
                @UserId      = @BSPUserID;
        END

        IF @LocalTran = 1
            COMMIT TRANSACTION;

        EXEC [dbo].[GetPayrollSettingsById] @SettingID = @SettingID;
    END TRY
    BEGIN CATCH
        IF @LocalTran = 1 AND @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============================================================================
-- 6. PROCEDURE: dbo.ValidatePayrollSettingsReadiness
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[ValidatePayrollSettingsReadiness]
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ActiveCount INT = 0;
    SELECT @ActiveCount = COUNT(*) FROM [dbo].[GP_PayrollSettings] WHERE [IsActive] = 1;

    DECLARE @SettingID INT = NULL;
    DECLARE @SettingCode NVARCHAR(50) = NULL;
    DECLARE @SettingName NVARCHAR(150) = NULL;
    DECLARE @StdHours DECIMAL(5,2) = NULL;
    DECLARE @OtPolicy NVARCHAR(50) = NULL;
    DECLARE @OtMult DECIMAL(5,2) = NULL;
    DECLARE @OtCompID INT = NULL;
    DECLARE @OtCompCode NVARCHAR(50) = NULL;
    DECLARE @OtCompActive BIT = 0;
    DECLARE @OtCompType NVARCHAR(50) = NULL;
    DECLARE @UnpaidPolicy NVARCHAR(50) = NULL;
    DECLARE @UnpaidCompID INT = NULL;
    DECLARE @UnpaidCompCode NVARCHAR(50) = NULL;
    DECLARE @UnpaidCompActive BIT = 0;
    DECLARE @UnpaidCompType NVARCHAR(50) = NULL;
    DECLARE @MissingPolicy NVARCHAR(50) = NULL;
    DECLARE @EffFrom DATE = NULL;
    DECLARE @EffTo DATE = NULL;

    DECLARE @Issues TABLE (
        [Severity]   VARCHAR(10)   NOT NULL,
        [Code]       VARCHAR(50)   NOT NULL,
        [Message]    NVARCHAR(500) NOT NULL,
        [FieldName]  VARCHAR(50)   NULL
    );

    IF @ActiveCount = 0
    BEGIN
        INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
        VALUES ('ERROR', 'MISSING_PAYROLL_SETTINGS', 'No active organizational payroll settings or policy configured.', 'IsActive');
    END
    ELSE IF @ActiveCount > 1
    BEGIN
        INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
        VALUES ('ERROR', 'AMBIGUOUS_PAYROLL_SETTINGS', 'Multiple active organizational payroll settings found. Exactly one active policy is required.', 'IsActive');
    END
    ELSE
    BEGIN
        SELECT TOP 1
            @SettingID     = s.[SettingID],
            @SettingCode   = s.[SettingCode],
            @SettingName   = s.[SettingName],
            @StdHours      = s.[StandardDailyHours],
            @OtPolicy      = UPPER(LTRIM(RTRIM(s.[OvertimeCalculationPolicy]))),
            @OtMult        = s.[OvertimeMultiplier],
            @OtCompID      = s.[OvertimeSalaryComponentID],
            @OtCompCode    = ot.[ComponentCode],
            @OtCompActive  = ISNULL(ot.[IsActive], 0),
            @OtCompType    = ot.[ComponentType],
            @UnpaidPolicy  = UPPER(LTRIM(RTRIM(s.[UnpaidLeaveCalculationPolicy]))),
            @UnpaidCompID  = s.[UnpaidLeaveSalaryComponentID],
            @UnpaidCompCode= ul.[ComponentCode],
            @UnpaidCompActive = ISNULL(ul.[IsActive], 0),
            @UnpaidCompType = ul.[ComponentType],
            @MissingPolicy = UPPER(LTRIM(RTRIM(s.[MissingAttendancePolicy]))),
            @EffFrom       = s.[EffectiveFrom],
            @EffTo         = s.[EffectiveTo]
        FROM [dbo].[GP_PayrollSettings] s
        LEFT JOIN [dbo].[GP_SalaryComponents] ot ON s.[OvertimeSalaryComponentID] = ot.[SalaryComponentID]
        LEFT JOIN [dbo].[GP_SalaryComponents] ul ON s.[UnpaidLeaveSalaryComponentID] = ul.[SalaryComponentID]
        WHERE s.[IsActive] = 1;

        -- StandardDailyHours
        IF @StdHours IS NULL OR @StdHours <= 0.00
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('ERROR', 'MISSING_STANDARD_DAILY_HOURS', 'Standard daily working hours are not configured or are zero.', 'StandardDailyHours');
        ELSE IF @StdHours > 24.00
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('ERROR', 'INVALID_STANDARD_DAILY_HOURS', 'Standard daily working hours exceed 24 hours per day.', 'StandardDailyHours');

        -- MissingAttendancePolicy
        IF @MissingPolicy IS NULL OR @MissingPolicy NOT IN ('BLOCK_EMPLOYEE', 'BLOCK_BATCH', 'MARK_ABSENT', 'IGNORE_WITH_WARNING', 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT')
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('ERROR', 'INVALID_ATTENDANCE_POLICY', 'MissingAttendancePolicy in active settings is unconfigured or invalid.', 'MissingAttendancePolicy');
        ELSE IF @MissingPolicy IN ('WARN_FULL_ATTENDANCE', 'IGNORE_WITH_WARNING')
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('WARNING', 'ATTENDANCE_WARN_POLICY', 'Missing attendance policy is set to WARN/IGNORE: unrecorded days will be compensated as full attendance.', 'MissingAttendancePolicy');

        -- OvertimeCalculationPolicy
        IF @OtPolicy IS NULL OR @OtPolicy NOT IN ('BASIC_HOURLY', 'GROSS_HOURLY', 'NONE')
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('ERROR', 'INVALID_OVERTIME_POLICY', 'OvertimeCalculationPolicy in active settings is invalid.', 'OvertimeCalculationPolicy');
        ELSE IF @OtPolicy <> 'NONE'
        BEGIN
            IF @OtMult IS NULL OR @OtMult <= 0.00
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INVALID_OVERTIME_MULTIPLIER', 'Overtime multiplier is not configured or is zero while overtime policy is active.', 'OvertimeMultiplier');

            IF @OtCompID IS NULL
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'MISSING_OVERTIME_COMPONENT', 'Overtime salary component is required when overtime calculation policy is enabled.', 'OvertimeSalaryComponentID');
            ELSE IF @OtCompActive = 0
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INACTIVE_OVERTIME_COMPONENT', 'Configured overtime salary component (' + ISNULL(@OtCompCode, '') + ') is currently inactive.', 'OvertimeSalaryComponentID');
            ELSE IF @OtCompType <> 'EARNING'
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INVALID_OVERTIME_COMPONENT_TYPE', 'Configured overtime salary component (' + ISNULL(@OtCompCode, '') + ') is not an EARNING component.', 'OvertimeSalaryComponentID');
        END

        -- UnpaidLeaveCalculationPolicy
        IF @UnpaidPolicy IS NULL OR @UnpaidPolicy NOT IN ('BASIC_FIXED_30_DAYS', 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE')
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('ERROR', 'INVALID_UNPAID_LEAVE_POLICY', 'UnpaidLeaveCalculationPolicy in active settings is invalid.', 'UnpaidLeaveCalculationPolicy');
        ELSE IF @UnpaidPolicy <> 'NONE'
        BEGIN
            IF @UnpaidCompID IS NULL
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'MISSING_UNPAID_LEAVE_COMPONENT', 'Unpaid leave deduction component is required when unpaid leave policy is enabled.', 'UnpaidLeaveSalaryComponentID');
            ELSE IF @UnpaidCompActive = 0
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INACTIVE_UNPAID_LEAVE_COMPONENT', 'Configured unpaid leave deduction component (' + ISNULL(@UnpaidCompCode, '') + ') is currently inactive.', 'UnpaidLeaveSalaryComponentID');
            ELSE IF @UnpaidCompType <> 'DEDUCTION'
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INVALID_UNPAID_LEAVE_COMPONENT_TYPE', 'Configured unpaid leave salary component (' + ISNULL(@UnpaidCompCode, '') + ') is not a DEDUCTION component.', 'UnpaidLeaveSalaryComponentID');
        END

        -- Date checks
        DECLARE @Today DATE = CAST(GETDATE() AS DATE);
        IF @EffTo IS NOT NULL AND @EffTo < @Today
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('ERROR', 'EXPIRED_PAYROLL_SETTINGS', 'The active payroll configuration expired on ' + CONVERT(VARCHAR(10), @EffTo, 120) + '.', 'EffectiveTo');

        IF @EffFrom IS NOT NULL AND @EffFrom > @Today
            INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
            VALUES ('WARNING', 'FUTURE_EFFECTIVE_SETTINGS', 'The active payroll configuration becomes effective in the future on ' + CONVERT(VARCHAR(10), @EffFrom, 120) + '.', 'EffectiveFrom');

        -- EPF / ETF Configuration Readiness
        DECLARE @EnableEpfEtf BIT = 1, @EmpEpfRate DECIMAL(5,2) = 8.00, @EmprEpfRate DECIMAL(5,2) = 12.00, @EmprEtfRate DECIMAL(5,2) = 3.00;
        DECLARE @EmpEpfCompID INT = NULL, @EmprEpfCompID INT = NULL, @EmprEtfCompID INT = NULL;
        DECLARE @EmpEpfCompActive BIT = 0, @EmpEpfCompType NVARCHAR(50) = NULL;
        DECLARE @EmprEpfCompActive BIT = 0, @EmprEpfCompType NVARCHAR(50) = NULL;
        DECLARE @EmprEtfCompActive BIT = 0, @EmprEtfCompType NVARCHAR(50) = NULL;

        SELECT TOP 1
            @EnableEpfEtf      = ISNULL(s.[EnableEpfEtf], 1),
            @EmpEpfRate        = ISNULL(s.[EmployeeEpfRate], 8.00),
            @EmprEpfRate       = ISNULL(s.[EmployerEpfRate], 12.00),
            @EmprEtfRate       = ISNULL(s.[EmployerEtfRate], 3.00),
            @EmpEpfCompID      = s.[EmployeeEpfComponentID],
            @EmpEpfCompActive  = ISNULL(c1.[IsActive], 0),
            @EmpEpfCompType    = c1.[ComponentType],
            @EmprEpfCompID     = s.[EmployerEpfComponentID],
            @EmprEpfCompActive = ISNULL(c2.[IsActive], 0),
            @EmprEpfCompType   = c2.[ComponentType],
            @EmprEtfCompID     = s.[EmployerEtfComponentID],
            @EmprEtfCompActive = ISNULL(c3.[IsActive], 0),
            @EmprEtfCompType   = c3.[ComponentType]
        FROM [dbo].[GP_PayrollSettings] s
        LEFT JOIN [dbo].[GP_SalaryComponents] c1 ON s.[EmployeeEpfComponentID] = c1.[SalaryComponentID]
        LEFT JOIN [dbo].[GP_SalaryComponents] c2 ON s.[EmployerEpfComponentID] = c2.[SalaryComponentID]
        LEFT JOIN [dbo].[GP_SalaryComponents] c3 ON s.[EmployerEtfComponentID] = c3.[SalaryComponentID]
        WHERE s.[SettingID] = @SettingID;

        IF @EnableEpfEtf = 1
        BEGIN
            IF @EmpEpfRate < 0 OR @EmpEpfRate > 100 OR @EmprEpfRate < 0 OR @EmprEpfRate > 100 OR @EmprEtfRate < 0 OR @EmprEtfRate > 100
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INVALID_EPF_ETF_CONFIG', 'EPF/ETF contribution rates must be between 0% and 100%.', 'EmployeeEpfRate');

            IF @EmpEpfCompID IS NULL OR @EmpEpfCompActive = 0 OR @EmpEpfCompType <> 'DEDUCTION'
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INVALID_EPF_ETF_CONFIG', 'Active Employee EPF deduction component (DEDUCTION) is required when EPF/ETF is enabled.', 'EmployeeEpfComponentID');

            IF @EmprEpfCompID IS NULL OR @EmprEpfCompActive = 0 OR @EmprEpfCompType <> 'EMPLOYER_CONTRIBUTION'
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INVALID_EPF_ETF_CONFIG', 'Active Employer EPF contribution component (EMPLOYER_CONTRIBUTION) is required when EPF/ETF is enabled.', 'EmployerEpfComponentID');

            IF @EmprEtfCompID IS NULL OR @EmprEtfCompActive = 0 OR @EmprEtfCompType <> 'EMPLOYER_CONTRIBUTION'
                INSERT INTO @Issues ([Severity], [Code], [Message], [FieldName])
                VALUES ('ERROR', 'INVALID_EPF_ETF_CONFIG', 'Active Employer ETF contribution component (EMPLOYER_CONTRIBUTION) is required when EPF/ETF is enabled.', 'EmployerEtfComponentID');
        END
    END

    DECLARE @ErrorCount INT;
    SELECT @ErrorCount = COUNT(*) FROM @Issues WHERE [Severity] = 'ERROR';
    DECLARE @IsReady BIT = CASE WHEN @ErrorCount = 0 AND @ActiveCount = 1 THEN 1 ELSE 0 END;

    DECLARE @EffectivePeriod NVARCHAR(100) = NULL;
    IF @SettingID IS NOT NULL
    BEGIN
        SET @EffectivePeriod = 
            CASE 
                WHEN @EffFrom IS NOT NULL AND @EffTo IS NOT NULL 
                    THEN CONVERT(VARCHAR(10), @EffFrom, 120) + ' to ' + CONVERT(VARCHAR(10), @EffTo, 120)
                WHEN @EffFrom IS NOT NULL 
                    THEN 'From ' + CONVERT(VARCHAR(10), @EffFrom, 120)
                WHEN @EffTo IS NOT NULL 
                    THEN 'Until ' + CONVERT(VARCHAR(10), @EffTo, 120)
                ELSE 'Continuous (No date limits)'
            END;
    END

    -- Result set 1: Summary Header
    SELECT
        @IsReady AS [IsReady],
        @ActiveCount AS [ActiveSettingsCount],
        @SettingID AS [SettingID],
        @SettingCode AS [SettingCode],
        @SettingName AS [SettingName],
        @StdHours AS [StandardDailyHours],
        @EffFrom AS [EffectiveFrom],
        @EffTo AS [EffectiveTo],
        @EffectivePeriod AS [EffectivePeriod];

    -- Result set 2: Issues List
    SELECT
        [Severity],
        [Code],
        [Message],
        [FieldName]
    FROM @Issues
    ORDER BY CASE WHEN [Severity] = 'ERROR' THEN 1 ELSE 2 END, [Code];
END
GO

-- ============================================================================
-- 7. PROCEDURE: dbo.GetPayrollSalaryComponentLookup
-- ============================================================================
CREATE OR ALTER PROCEDURE [dbo].[GetPayrollSalaryComponentLookup]
    @ComponentType      VARCHAR(20) = NULL, -- 'EARNING', 'DEDUCTION', or NULL
    @IncludeInactiveID  INT         = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @ComponentType = UPPER(LTRIM(RTRIM(@ComponentType)));
    IF @ComponentType = '' SET @ComponentType = NULL;

    SELECT
        c.[SalaryComponentID],
        c.[ComponentCode],
        c.[ComponentName],
        c.[ComponentType],
        c.[CalculationType],
        c.[DefaultAmount],
        c.[DefaultPercentage],
        c.[IsActive]
    FROM [dbo].[GP_SalaryComponents] c
    WHERE (@ComponentType IS NULL OR c.[ComponentType] = @ComponentType)
      AND (c.[IsActive] = 1 OR c.[SalaryComponentID] = @IncludeInactiveID)
    ORDER BY c.[ComponentType], c.[ComponentCode];
END
GO

PRINT '==================================================================';
PRINT 'PayrollSettings_StoredProcedures.sql Deployed Successfully.';
PRINT '==================================================================';
GO
