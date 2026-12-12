using System;
using System.ComponentModel.DataAnnotations;

namespace backend.Model;

// Carries payroll period save request data between application layers.
public class PayrollPeriodSaveRequest
{
    [Required]
    [RegularExpression("^[IUi]$", ErrorMessage = "Action must be 'I' (Insert) or 'U' (Update).")]
    public string Action { get; set; } = "I";

    public int? PayrollPeriodID { get; set; }

    [Required]
    [StringLength(50, MinimumLength = 1)]
    public string PeriodCode { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string PeriodName { get; set; } = string.Empty;

    [Required]
    [Range(2000, 2100)]
    public int PayrollYear { get; set; }

    [Required]
    [Range(1, 12)]
    public int PayrollMonth { get; set; }

    [Required]
    public string StartDate { get; set; } = string.Empty;

    [Required]
    public string EndDate { get; set; } = string.Empty;

    public string? PaymentDate { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }

    public bool? IsActive { get; set; } = true;
}

// Carries payroll period status change request data between application layers.
public class PayrollPeriodStatusChangeRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    [Required]
    public string NewStatus { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Notes { get; set; }
}

// Carries payroll period active toggle request data between application layers.
public class PayrollPeriodActiveToggleRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodID { get; set; }

    [Required]
    public bool IsActive { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }
}

// Carries payroll period list filter request data between application layers.
public class PayrollPeriodListFilterRequest
{
    public string? SearchText { get; set; }
    public int? PayrollYear { get; set; }
    public int? PayrollMonth { get; set; }
    public string? StatusFilter { get; set; }
    public string? ActiveFilter { get; set; }
}
