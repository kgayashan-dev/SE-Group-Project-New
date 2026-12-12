using System;

namespace backend.Model;

// Carries salary component data between application layers.
public class SalaryComponentDTO
{
    public int SalaryComponentID { get; set; }
    public string ComponentCode { get; set; } = string.Empty;
    public string ComponentName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public string CalculationType { get; set; } = string.Empty;
    public decimal DefaultAmount { get; set; }
    public decimal DefaultPercentage { get; set; }
    public string PercentageBase { get; set; } = "NONE";
    public bool IsTaxable { get; set; }
    public bool IsPensionable { get; set; }
    public bool IsEpfEligible { get; set; }
    public bool IsEtfEligible { get; set; }
    public bool IsRecurring { get; set; }
    public bool AffectsGrossSalary { get; set; }
    public bool AffectsNetSalary { get; set; }
    public int CalculationOrder { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public bool IsActive { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
    public int ActiveAssignmentCount { get; set; }
}

// Carries salary component save request data between application layers.
public class SalaryComponentSaveRequest
{
    public int? SalaryComponentID { get; set; }
    public string Action { get; set; } = "I"; // "I" or "U"
    public string ComponentCode { get; set; } = string.Empty;
    public string ComponentName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = "EARNING";
    public string CalculationType { get; set; } = "FIXED";
    public decimal DefaultAmount { get; set; }
    public decimal DefaultPercentage { get; set; }
    public string PercentageBase { get; set; } = "NONE";
    public bool IsTaxable { get; set; }
    public bool IsPensionable { get; set; }
    public bool IsEpfEligible { get; set; }
    public bool IsEtfEligible { get; set; }
    public bool IsRecurring { get; set; } = true;
    public bool AffectsGrossSalary { get; set; } = true;
    public bool AffectsNetSalary { get; set; } = true;
    public int CalculationOrder { get; set; } = 1;
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Description { get; set; }
}

// Carries salary component active toggle request data between application layers.
public class SalaryComponentActiveToggleRequest
{
    public int SalaryComponentID { get; set; }
    public bool IsActive { get; set; }
    public string? Remarks { get; set; }
}

// Carries salary component list filter request data between application layers.
public class SalaryComponentListFilterRequest
{
    public string? SearchText { get; set; }
    public string? ComponentType { get; set; }
    public string? CalculationType { get; set; }
    public string? IsActive { get; set; } = "ALL";
    public bool IncludeExpired { get; set; } = true;
}

// Carries active salary component lookup data between application layers.
public class ActiveSalaryComponentLookupDTO
{
    public int SalaryComponentID { get; set; }
    public string ComponentCode { get; set; } = string.Empty;
    public string ComponentName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public string CalculationType { get; set; } = string.Empty;
    public decimal DefaultAmount { get; set; }
    public decimal DefaultPercentage { get; set; }
    public string PercentageBase { get; set; } = "NONE";
    public bool IsTaxable { get; set; }
    public bool IsPensionable { get; set; }
    public bool IsEpfEligible { get; set; }
    public bool IsEtfEligible { get; set; }
    public bool IsRecurring { get; set; }
    public bool AffectsGrossSalary { get; set; }
    public bool AffectsNetSalary { get; set; }
    public int CalculationOrder { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
}
