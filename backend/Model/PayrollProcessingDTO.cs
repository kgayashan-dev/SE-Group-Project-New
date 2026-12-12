using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace backend.Model;

// Carries validate employee payroll request data between application layers.
public class ValidateEmployeePayrollRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid EmployeeID is required.")]
    public int EmployeeID { get; set; }
}

// Carries process employee payroll request data between application layers.
public class ProcessEmployeePayrollRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid EmployeeID is required.")]
    public int EmployeeID { get; set; }

    [Range(0, 31, ErrorMessage = "ScheduledWorkingDaysOverride must be between 0 and 31.")]
    public decimal? ScheduledWorkingDaysOverride { get; set; }
}

// Carries process payroll batch request data between application layers.
public class ProcessPayrollBatchRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    public string? EmployeeIDs { get; set; }

    public List<int>? EmployeeIdList { get; set; }

    public int? DepartmentID { get; set; }

    public bool ProcessReadyOnly { get; set; } = false;
}

// Carries payroll preview request data between application layers.
public class PayrollPreviewRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    public int? DepartmentID { get; set; }

    public string? SearchTerm { get; set; }

    public string? ReadinessStatus { get; set; } = "ALL";

    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = 10;
}

// Defines the payroll preview kpis behavior and data used by this feature.
public class PayrollPreviewKPIs
{
    public int TotalEligibleEmployees { get; set; }
    public int ReadyCount { get; set; }
    public int BlockedCount { get; set; }
    public decimal TotalEstimatedGross { get; set; }
    public decimal TotalEstimatedDeductions { get; set; }
    public decimal TotalEstimatedNet { get; set; }
    public decimal TotalEstimatedEmployerCost { get; set; }
    public int TotalEstimatedOvertimeMinutes { get; set; }
    public decimal TotalEstimatedOvertimeAmount { get; set; }
    public decimal TotalEstimatedUnpaidLeaveDeduction { get; set; }
}

// Defines the payroll preview employee item behavior and data used by this feature.
public class PayrollPreviewEmployeeItem
{
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? DepartmentName { get; set; }
    public string? DesignationName { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal ScheduledWorkingDays { get; set; }
    public decimal WorkedDays { get; set; }
    public int OvertimeMinutes { get; set; }
    public decimal EstimatedOvertimeAmount { get; set; }
    public decimal EstimatedGrossSalary { get; set; }
    public decimal EstimatedDeductions { get; set; }
    public decimal EstimatedNetSalary { get; set; }
    public decimal EstimatedEmployerCost { get; set; }
    public decimal EstimatedUnpaidLeaveDeduction { get; set; }
    public string ReadinessStatus { get; set; } = "READY";
    public string? BlockingReason { get; set; }
}

// Carries payroll preview response data between application layers.
public class PayrollPreviewResponse
{
    public int PayrollPeriodID { get; set; }
    public string PeriodCode { get; set; } = string.Empty;
    public string PeriodName { get; set; } = string.Empty;
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    [JsonPropertyName("kpis")]
    public PayrollPreviewKPIs KPIs { get; set; } = new();
    public int TotalCount { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public List<PayrollPreviewEmployeeItem> Employees { get; set; } = new();
}

// Carries recalculate payroll record request data between application layers.
public class RecalculatePayrollRecordRequest
{
    public long? PayrollRecordID { get; set; }

    public int? PayrollPeriodID { get; set; }

    public int? EmployeeID { get; set; }

    [Range(0, 31, ErrorMessage = "ScheduledWorkingDaysOverride must be between 0 and 31.")]
    public decimal? ScheduledWorkingDaysOverride { get; set; }
}

// Carries finalize payroll record request data between application layers.
public class FinalizePayrollRecordRequest
{
    public long? PayrollRecordID { get; set; }

    public int? PayrollPeriodID { get; set; }

    public int? EmployeeID { get; set; }
}

// Carries finalize payroll period request data between application layers.
public class FinalizePayrollPeriodRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }
}

// Carries payroll processing filter request data between application layers.
public class PayrollProcessingFilterRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    public int? DepartmentID { get; set; }

    public string? Status { get; set; } = "ALL";

    public string? ValidationFilter { get; set; } = "ALL";

    public string? SearchTerm { get; set; }

    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = 50;
}
