namespace backend.Reports.Models;

// Defines the payroll register report behavior and data used by this feature.
public class PayrollRegisterReportModel
{
    public PayrollRegisterMetadata Metadata { get; set; } = new();
    public List<PayrollRegisterRow> Rows { get; set; } = new();
}

// Defines the payroll register metadata behavior and data used by this feature.
public class PayrollRegisterMetadata
{
    public int PayrollPeriodId { get; set; }
    public string PeriodCode { get; set; } = string.Empty;
    public string PeriodName { get; set; } = string.Empty;
    public int PayrollYear { get; set; }
    public int PayrollMonth { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime? PaymentDate { get; set; }
    public string PeriodStatus { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string CompanyAddress { get; set; } = string.Empty;
    public int TotalRecordCount { get; set; }
    public decimal TotalBasicSalary { get; set; }
    public decimal TotalAllowances { get; set; }
    public decimal TotalGrossSalary { get; set; }
    public decimal TotalEmployeeContributions { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal TotalNetSalary { get; set; }
    public decimal TotalEmployerContributions { get; set; }
    public decimal TotalEmployerPayrollCost { get; set; }
    public DateTime GeneratedDate { get; set; } = DateTime.Now;
    public string GeneratedBy { get; set; } = "System";
}

// Defines the payroll register row behavior and data used by this feature.
public class PayrollRegisterRow
{
    public long PayrollRecordId { get; set; }
    public int PayrollPeriodId { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? NIC { get; set; }
    public string DepartmentName { get; set; } = "Unassigned";
    public string DesignationName { get; set; } = "Staff";
    public string? BankName { get; set; }
    public string? BankAccountNumber { get; set; }
    public string? BankBranch { get; set; }
    public decimal ScheduledWorkingDays { get; set; }
    public decimal WorkedDays { get; set; }
    public decimal PaidLeaveDays { get; set; }
    public decimal UnpaidLeaveDays { get; set; }
    public decimal AbsentDays { get; set; }
    public int OvertimeMinutes { get; set; }
    public decimal OvertimeAmount { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal AllowanceTotal { get; set; }
    public decimal GrossSalary { get; set; }
    public decimal EmployeeContributionTotal { get; set; }
    public decimal DeductionTotal { get; set; }
    public decimal NetSalary { get; set; }
    public decimal EmployerContributionTotal { get; set; }
    public decimal EmployerPayrollCost { get; set; }
    public string PayslipNumber { get; set; } = string.Empty;
    public bool IsFinalized { get; set; }
    public DateTime? FinalizedDate { get; set; }
    public string? FinalizedBy { get; set; }
}
