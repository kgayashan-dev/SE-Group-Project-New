using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace backend.Model;

// Carries payroll settings save request data between application layers.
public class PayrollSettingsSaveRequest
{
    [Required]
    public string Action { get; set; } = string.Empty; // 'I' or 'U'

    public int? SettingID { get; set; }

    [Required]
    [StringLength(50, MinimumLength = 2)]
    public string SettingCode { get; set; } = string.Empty;

    [Required]
    [StringLength(150, MinimumLength = 2)]
    public string SettingName { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [Range(0.01, 24.00, ErrorMessage = "StandardDailyHours must be between 0.01 and 24.00.")]
    public decimal StandardDailyHours { get; set; } = 8.00m;

    [Range(0.01, 10.00, ErrorMessage = "OvertimeMultiplier must be between 0.01 and 10.00.")]
    public decimal? OvertimeMultiplier { get; set; }

    [Required]
    public string OvertimeCalculationPolicy { get; set; } = "NONE"; // 'BASIC_HOURLY', 'GROSS_HOURLY', 'NONE'

    [Required]
    public string UnpaidLeaveCalculationPolicy { get; set; } = "NONE"; // 'BASIC_SCHEDULED_DAYS', 'BASIC_CALENDAR_DAYS', 'NONE'

    [Required]
    public string MissingAttendancePolicy { get; set; } = "BLOCK"; // 'BLOCK', 'WARN_FULL_ATTENDANCE', 'DEDUCT_AS_ABSENT'

    public bool RequireApprovedAttendance { get; set; } = true;

    public bool RequireApprovedOvertime { get; set; } = true;

    public int? OvertimeSalaryComponentID { get; set; }

    public int? UnpaidLeaveSalaryComponentID { get; set; }

    public string? EffectiveFrom { get; set; }

    public string? EffectiveTo { get; set; }

    // Extended Enterprise Hardening & Policy Parameters
    public int OvertimeMinimumMinutes { get; set; } = 0;

    public string OvertimeRoundingMethod { get; set; } = "NONE";

    public int OvertimeRoundingIntervalMinutes { get; set; } = 1;

    public int OvertimeDailyThresholdMinutes { get; set; } = 0;

    public int OvertimeWeeklyThresholdMinutes { get; set; } = 0;

    public bool ExcludeBreakMinutesFromOvertime { get; set; } = false;

    public decimal HolidayOvertimeMultiplier { get; set; } = 2.00m;

    public decimal RestDayOvertimeMultiplier { get; set; } = 1.50m;

    public int CurrencyRoundingScale { get; set; } = 2;

    public string CurrencyRoundingMethod { get; set; } = "AWAY_FROM_ZERO";

    // Sri Lankan EPF / ETF Configuration
    public bool EnableEpfEtf { get; set; } = true;

    [Range(0.00, 100.00, ErrorMessage = "EmployeeEpfRate must be between 0 and 100.")]
    public decimal EmployeeEpfRate { get; set; } = 8.00m;

    [Range(0.00, 100.00, ErrorMessage = "EmployerEpfRate must be between 0 and 100.")]
    public decimal EmployerEpfRate { get; set; } = 12.00m;

    [Range(0.00, 100.00, ErrorMessage = "EmployerEtfRate must be between 0 and 100.")]
    public decimal EmployerEtfRate { get; set; } = 3.00m;

    public int? EmployeeEpfComponentID { get; set; }

    public int? EmployerEpfComponentID { get; set; }

    public int? EmployerEtfComponentID { get; set; }
}

// Defines the payroll settings list item behavior and data used by this feature.
public class PayrollSettingsListItem
{
    public int SettingID { get; set; }
    public string SettingCode { get; set; } = string.Empty;
    public string SettingName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal StandardDailyHours { get; set; }
    public decimal? OvertimeMultiplier { get; set; }
    public string OvertimeCalculationPolicy { get; set; } = string.Empty;
    public string UnpaidLeaveCalculationPolicy { get; set; } = string.Empty;
    public string MissingAttendancePolicy { get; set; } = string.Empty;
    public bool RequireApprovedAttendance { get; set; }
    public bool RequireApprovedOvertime { get; set; }
    public int? OvertimeSalaryComponentID { get; set; }
    public string? OvertimeComponentCode { get; set; }
    public string? OvertimeComponentName { get; set; }
    public int? UnpaidLeaveSalaryComponentID { get; set; }
    public string? UnpaidLeaveComponentCode { get; set; }
    public string? UnpaidLeaveComponentName { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
    public int OvertimeMinimumMinutes { get; set; }
    public string OvertimeRoundingMethod { get; set; } = "NONE";
    public int OvertimeRoundingIntervalMinutes { get; set; } = 1;
    public int OvertimeDailyThresholdMinutes { get; set; }
    public int OvertimeWeeklyThresholdMinutes { get; set; }
    public bool ExcludeBreakMinutesFromOvertime { get; set; }
    public decimal HolidayOvertimeMultiplier { get; set; } = 2.00m;
    public decimal RestDayOvertimeMultiplier { get; set; } = 1.50m;
    public int CurrencyRoundingScale { get; set; } = 2;
    public string CurrencyRoundingMethod { get; set; } = "AWAY_FROM_ZERO";
    public bool EnableEpfEtf { get; set; } = true;
    public decimal EmployeeEpfRate { get; set; } = 8.00m;
    public decimal EmployerEpfRate { get; set; } = 12.00m;
    public decimal EmployerEtfRate { get; set; } = 3.00m;
    public int? EmployeeEpfComponentID { get; set; }
    public string? EmployeeEpfComponentCode { get; set; }
    public string? EmployeeEpfComponentName { get; set; }
    public int? EmployerEpfComponentID { get; set; }
    public string? EmployerEpfComponentCode { get; set; }
    public string? EmployerEpfComponentName { get; set; }
    public int? EmployerEtfComponentID { get; set; }
    public string? EmployerEtfComponentCode { get; set; }
    public string? EmployerEtfComponentName { get; set; }
    public bool IsActive { get; set; }
    public string? CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsConfiguredAndReady { get; set; }
}

// Carries payroll settings list response data between application layers.
public class PayrollSettingsListResponse
{
    public int TotalCount { get; set; }
    public List<PayrollSettingsListItem> Records { get; set; } = new();
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
}

// Carries payroll settings status request data between application layers.
public class PayrollSettingsStatusRequest
{
    [Required]
    public int SettingID { get; set; }

    [Required]
    public bool IsActive { get; set; }

    public bool AllowDeactivationWithoutReplacement { get; set; } = false;
}

// Defines the payroll settings validation item behavior and data used by this feature.
public class PayrollSettingsValidationItem
{
    public string Severity { get; set; } = "ERROR"; // 'ERROR' | 'WARNING'
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? FieldName { get; set; }
}

// Carries payroll settings readiness response data between application layers.
public class PayrollSettingsReadinessResponse
{
    public bool IsReady { get; set; }
    public int ActiveSettingsCount { get; set; }
    public int? SettingID { get; set; }
    public string? SettingCode { get; set; }
    public string? SettingName { get; set; }
    public decimal? StandardDailyHours { get; set; }
    public string? EffectiveFrom { get; set; }
    public string? EffectiveTo { get; set; }
    public string? EffectivePeriod { get; set; }
    public List<PayrollSettingsValidationItem> Errors { get; set; } = new();
    public List<PayrollSettingsValidationItem> Warnings { get; set; } = new();
}

// Defines the payroll salary component lookup item behavior and data used by this feature.
public class PayrollSalaryComponentLookupItem
{
    public int SalaryComponentID { get; set; }
    public string ComponentCode { get; set; } = string.Empty;
    public string ComponentName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public string CalculationType { get; set; } = string.Empty;
    public decimal DefaultAmount { get; set; }
    public decimal DefaultPercentage { get; set; }
    public bool IsActive { get; set; }
}
