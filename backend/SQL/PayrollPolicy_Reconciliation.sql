-- ============================================================================
-- Script Name: PayrollPolicy_Reconciliation.sql
-- Description: Reconciles and normalizes payroll policies, seeds recommended
--              enterprise defaults (BLOCK_EMPLOYEE, BASIC_HOURLY 1.5x,
--              BASIC_FIXED_30_DAYS proration, approvals required), and ensures
--              backward compatibility with legacy policy values.
-- Target DB  : GroupProject (SQL Server)
-- Module     : Payroll Settings & Processing Hardening (AccessID: 7001 / 7006)
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Deploying PayrollPolicy_Reconciliation.sql...';
PRINT '==================================================================';
GO

-- 1. Normalize Legacy Enum Values in GP_PayrollSettings
IF OBJECT_ID(N'[dbo].[GP_PayrollSettings]', N'U') IS NOT NULL
BEGIN
    PRINT '  = Normalizing legacy enum values in dbo.GP_PayrollSettings...';

    UPDATE [dbo].[GP_PayrollSettings]
    SET [MissingAttendancePolicy] = 'BLOCK_EMPLOYEE'
    WHERE [MissingAttendancePolicy] = 'BLOCK';

    UPDATE [dbo].[GP_PayrollSettings]
    SET [MissingAttendancePolicy] = 'MARK_ABSENT'
    WHERE [MissingAttendancePolicy] = 'DEDUCT_AS_ABSENT';

    UPDATE [dbo].[GP_PayrollSettings]
    SET [MissingAttendancePolicy] = 'IGNORE_WITH_WARNING'
    WHERE [MissingAttendancePolicy] = 'WARN_FULL_ATTENDANCE';

    UPDATE [dbo].[GP_PayrollSettings]
    SET [UnpaidLeaveCalculationPolicy] = 'BASIC_FIXED_30_DAYS'
    WHERE [UnpaidLeaveCalculationPolicy] = 'BASIC_SCHEDULED_DAYS'
       OR [UnpaidLeaveCalculationPolicy] IS NULL;

    UPDATE [dbo].[GP_PayrollSettings]
    SET [OvertimeCalculationPolicy] = 'BASIC_HOURLY'
    WHERE [OvertimeCalculationPolicy] IS NULL;

    UPDATE [dbo].[GP_PayrollSettings]
    SET [OvertimeMultiplier] = 1.50
    WHERE [OvertimeMultiplier] IS NULL OR [OvertimeMultiplier] <= 0.00;

    PRINT '  + Normalized policy enums successfully.';
END
GO

-- 2. Seed Default Active Enterprise Policy If None Exists
IF OBJECT_ID(N'[dbo].[GP_PayrollSettings]', N'U') IS NOT NULL
BEGIN
    DECLARE @ActiveCount INT = 0;
    SELECT @ActiveCount = COUNT(*) FROM [dbo].[GP_PayrollSettings] WHERE [IsActive] = 1;

    IF @ActiveCount = 0
    BEGIN
        PRINT '  = No active payroll settings found. Resolving default salary components...';

        DECLARE @OtCompID INT = NULL;
        DECLARE @UnpaidCompID INT = NULL;

        SELECT TOP 1 @OtCompID = [SalaryComponentID]
        FROM [dbo].[GP_SalaryComponents]
        WHERE [ComponentType] = 'EARNING' AND [IsActive] = 1
        ORDER BY CASE WHEN [ComponentCode] IN ('OT', 'OVERTIME') THEN 0 ELSE 1 END, [SalaryComponentID];

        SELECT TOP 1 @UnpaidCompID = [SalaryComponentID]
        FROM [dbo].[GP_SalaryComponents]
        WHERE [ComponentType] = 'DEDUCTION' AND [IsActive] = 1
        ORDER BY CASE WHEN [ComponentCode] IN ('UNPAID', 'UNPAID_LEAVE', 'LOP', 'NO_PAY') THEN 0 ELSE 1 END, [SalaryComponentID];

        IF NOT EXISTS (SELECT 1 FROM [dbo].[GP_PayrollSettings] WHERE [SettingCode] = 'CORP_STD_POLICY')
        BEGIN
            INSERT INTO [dbo].[GP_PayrollSettings] (
                [SettingCode],
                [SettingName],
                [Description],
                [StandardDailyHours],
                [MissingAttendancePolicy],
                [OvertimeCalculationPolicy],
                [OvertimeMultiplier],
                [OvertimeSalaryComponentID],
                [UnpaidLeaveCalculationPolicy],
                [UnpaidLeaveSalaryComponentID],
                [RequireApprovedAttendance],
                [RequireApprovedOvertime],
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
                [EffectiveFrom],
                [EffectiveTo],
                [IsActive],
                [CreatedDate],
                [CreatedBy]
            ) VALUES (
                'CORP_STD_POLICY',
                'Corporate Standard Hardened Payroll Policy',
                'Hardened enterprise baseline: BLOCK_EMPLOYEE missing attendance, BASIC_HOURLY 1.5x OT, BASIC_FIXED_30_DAYS unpaid leave, approval required.',
                8.00,
                'BLOCK_EMPLOYEE',
                'BASIC_HOURLY',
                1.50,
                @OtCompID,
                'BASIC_FIXED_30_DAYS',
                @UnpaidCompID,
                1,
                1,
                0,
                'NONE',
                1,
                0,
                0,
                0,
                2.00,
                1.50,
                2,
                'AWAY_FROM_ZERO',
                '2026-01-01',
                NULL,
                1,
                GETDATE(),
                'SYSTEM_SEED'
            );
            PRINT '  + Seeded default active policy: CORP_STD_POLICY';
        END
        ELSE
        BEGIN
            UPDATE [dbo].[GP_PayrollSettings]
            SET [IsActive] = 1,
                [MissingAttendancePolicy] = 'BLOCK_EMPLOYEE',
                [OvertimeCalculationPolicy] = 'BASIC_HOURLY',
                [OvertimeMultiplier] = 1.50,
                [UnpaidLeaveCalculationPolicy] = 'BASIC_FIXED_30_DAYS',
                [RequireApprovedAttendance] = 1,
                [RequireApprovedOvertime] = 1,
                [OvertimeSalaryComponentID] = ISNULL([OvertimeSalaryComponentID], @OtCompID),
                [UnpaidLeaveSalaryComponentID] = ISNULL([UnpaidLeaveSalaryComponentID], @UnpaidCompID)
            WHERE [SettingCode] = 'CORP_STD_POLICY';
            PRINT '  + Activated existing CORP_STD_POLICY';
        END
    END
    ELSE
    BEGIN
        PRINT '  = Active payroll settings already exist (' + CAST(@ActiveCount AS VARCHAR(10)) + '). Preserving active setting.';
    END
END
GO

-- 3. Reconcile GP_PayrollRecords SettingID & ReadinessStatus
IF OBJECT_ID(N'[dbo].[GP_PayrollRecords]', N'U') IS NOT NULL
BEGIN
    DECLARE @ActiveSettingID INT = NULL;
    SELECT TOP 1 @ActiveSettingID = [SettingID] FROM [dbo].[GP_PayrollSettings] WHERE [IsActive] = 1;

    IF @ActiveSettingID IS NOT NULL
    BEGIN
        UPDATE [dbo].[GP_PayrollRecords]
        SET [SettingID] = @ActiveSettingID
        WHERE [SettingID] IS NULL;
    END

    UPDATE [dbo].[GP_PayrollRecords]
    SET [ReadinessStatus] = 'READY'
    WHERE [ReadinessStatus] IS NULL;
END
GO

PRINT '==================================================================';
PRINT 'PayrollPolicy_Reconciliation.sql Completed Successfully.';
PRINT '==================================================================';
GO
