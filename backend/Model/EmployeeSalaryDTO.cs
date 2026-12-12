using System;
using System.Collections.Generic;

namespace backend.Model;

// Carries employee salary revision header data between application layers.
public class EmployeeSalaryRevisionHeaderDTO
{
    public long SalaryHistoryID { get; set; }
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? DepartmentName { get; set; }
    public string? DesignationName { get; set; }
    public decimal BasicSalary { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public string PayFrequency { get; set; } = "MONTHLY";
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public string? RevisionReason { get; set; }
    public string? Remarks { get; set; }
    public bool IsCurrent { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime? ApprovedDate { get; set; }
    public string? ApprovedBy { get; set; }
    public bool IsLockedByFinalizedPayroll { get; set; }
    public int ActiveComponentCount { get; set; }
}

// Carries employee salary component assignment data between application layers.
public class EmployeeSalaryComponentAssignmentDTO
{
    public long EmployeeSalaryComponentID { get; set; }
    public long SalaryHistoryID { get; set; }
    public int SalaryComponentID { get; set; }
    public string ComponentCode { get; set; } = string.Empty;
    public string ComponentName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public string DefaultCalculationType { get; set; } = string.Empty;
    public string EffectiveCalculationType { get; set; } = string.Empty;
    public string DefaultPercentageBase { get; set; } = "NONE";
    public string EffectivePercentageBase { get; set; } = "NONE";
    public decimal DefaultAmount { get; set; }
    public decimal DefaultPercentage { get; set; }
    public decimal? OverrideAmount { get; set; }
    public decimal? OverridePercentage { get; set; }
    public string? OverrideCalculationType { get; set; }
    public string? OverridePercentageBase { get; set; }
    public decimal EffectiveAmount { get; set; }
    public decimal EffectivePercentage { get; set; }
    public bool IsTaxable { get; set; }
    public bool IsPensionable { get; set; }
    public bool IsRecurring { get; set; }
    public bool AffectsGrossSalary { get; set; }
    public bool AffectsNetSalary { get; set; }
    public int CalculationOrder { get; set; }
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}

// Defines the initial component assignment item behavior and data used by this feature.
public class InitialComponentAssignmentItem
{
    public int SalaryComponentID { get; set; }
    public string? OverrideCalculationType { get; set; }
    public decimal? OverrideAmount { get; set; }
    public decimal? OverridePercentage { get; set; }
    public string? OverridePercentageBase { get; set; }
}

// Carries create salary revision request data between application layers.
public class CreateSalaryRevisionRequest
{
    public int EmployeeID { get; set; }
    public decimal BasicSalary { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public string PayFrequency { get; set; } = "MONTHLY";
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public string? RevisionReason { get; set; }
    public List<InitialComponentAssignmentItem>? InitialComponents { get; set; }
}

// Carries save salary component assignment request data between application layers.
public class SaveSalaryComponentAssignmentRequest
{
    public long? EmployeeSalaryComponentID { get; set; }
    public long SalaryHistoryID { get; set; }
    public int SalaryComponentID { get; set; }
    public string? OverrideCalculationType { get; set; }
    public decimal? OverrideAmount { get; set; }
    public decimal? OverridePercentage { get; set; }
    public string? OverridePercentageBase { get; set; }
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
}

// Carries salary revision active toggle request data between application layers.
public class SalaryRevisionActiveToggleRequest
{
    public long SalaryHistoryID { get; set; }
    public bool IsActive { get; set; }
    public string? Remarks { get; set; }
}

// Carries employee salary preview summary data between application layers.
public class EmployeeSalaryPreviewSummaryDTO
{
    public long SalaryHistoryID { get; set; }
    public int EmployeeID { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public string PayFrequency { get; set; } = "MONTHLY";
    public decimal BasicSalary { get; set; }
    public decimal TotalEarnings { get; set; }
    public decimal TotalGrossEarnings { get; set; }
    public decimal PensionableEarnings { get; set; }
    public decimal TaxableEarnings { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal EstimatedNetSalary { get; set; }
    public decimal TotalEmployerContributions { get; set; }
}

// Carries employee salary preview item data between application layers.
public class EmployeeSalaryPreviewItemDTO
{
    public int SalaryComponentID { get; set; }
    public string ComponentCode { get; set; } = string.Empty;
    public string ComponentName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public string CalculationType { get; set; } = string.Empty;
    public string PercentageBase { get; set; } = "NONE";
    public int CalculationOrder { get; set; }
    public decimal ConfiguredValue { get; set; }
    public decimal CalculatedAmount { get; set; }
    public bool AffectsGrossSalary { get; set; }
    public bool AffectsNetSalary { get; set; }
    public bool IsTaxable { get; set; }
    public bool IsPensionable { get; set; }
    public bool RequiresManualEntry { get; set; }
}

// Carries employee salary preview response data between application layers.
public class EmployeeSalaryPreviewResponseDTO
{
    public EmployeeSalaryPreviewSummaryDTO Summary { get; set; } = new();
    public List<EmployeeSalaryPreviewItemDTO> Items { get; set; } = new();
}
