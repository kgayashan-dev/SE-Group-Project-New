using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace backend.Model;

// ============================================================================
// Enterprise Reporting Core DTOs
// ============================================================================

public class ReportDefinitionDTO
{
    public int ReportID { get; set; }
    public string ReportCode { get; set; } = string.Empty;
    public string ReportName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ReportCategory { get; set; } = string.Empty;
    public int RequiredAccessID { get; set; }
    public string DefaultScope { get; set; } = "SELF";
    public string AllowedScopes { get; set; } = "SELF";
    public bool ContainsPersonalData { get; set; }
    public bool ContainsSalaryData { get; set; }
    public bool ContainsBankData { get; set; }
    public bool ContainsAuditData { get; set; }
    public bool SupportsScreen { get; set; } = true;
    public bool SupportsPDF { get; set; } = true;
    public bool SupportsExcel { get; set; } = true;
    public bool SupportsCSV { get; set; } = true;
    public int MaximumScreenRows { get; set; } = 500;
    public int MaximumExportRows { get; set; } = 50000;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
    public List<ReportFilterDefinitionDTO> SupportedFilters { get; set; } = new();
}

// Carries report filter definition data between application layers.
public class ReportFilterDefinitionDTO
{
    public string FilterKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string DataType { get; set; } = "text"; // date, select, number, text, employee, department
    public bool IsRequired { get; set; }
    public string? DefaultValue { get; set; }
    public List<ReportFilterOptionDTO> Options { get; set; } = new();
}

// Carries report filter option data between application layers.
public class ReportFilterOptionDTO
{
    public string Value { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

// Carries report scope data between application layers.
public class ReportScopeDTO
{
    public bool IsAuthorized { get; set; }
    public int? ResolvedEmployeeID { get; set; }
    public string ResolvedScope { get; set; } = "NONE";
    public bool CanViewPersonalData { get; set; }
    public bool CanViewSalaryData { get; set; }
    public bool CanViewBankData { get; set; }
    public bool CanViewAuditData { get; set; }
    public string ScopeReason { get; set; } = string.Empty;
}

// Carries report column data between application layers.
public class ReportColumnDTO
{
    public string Key { get; set; } = string.Empty;
    public string Header { get; set; } = string.Empty;
    public string DataType { get; set; } = "string"; // string, number, currency, date, datetime, badge
    public string Alignment { get; set; } = "left"; // left, center, right
    public bool IsSensitive { get; set; }
}

// Carries report metadata data between application layers.
public class ReportMetadataDTO
{
    public string ReportCode { get; set; } = string.Empty;
    public string ReportName { get; set; } = string.Empty;
    public string ReportCategory { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    public string RequestedBy { get; set; } = string.Empty;
    public string ResolvedScope { get; set; } = string.Empty;
    public string ScopeReason { get; set; } = string.Empty;
    public int TotalRecords { get; set; }
    public Dictionary<string, string> AppliedFilters { get; set; } = new();
}

// Carries report request data between application layers.
public class ReportRequestDTO
{
    [Required]
    public string ReportCode { get; set; } = string.Empty;
    public string? RequestedScope { get; set; }
    public Dictionary<string, string?> Filters { get; set; } = new();
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

// Carries report result data between application layers.
public class ReportResultDTO
{
    public ReportMetadataDTO Metadata { get; set; } = new();
    public List<ReportColumnDTO> Columns { get; set; } = new();
    public List<Dictionary<string, object?>> Rows { get; set; } = new();
    public Dictionary<string, decimal> SummaryTotals { get; set; } = new();
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 50;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
}

// Carries report export request data between application layers.
public class ReportExportRequestDTO
{
    [Required]
    public string ReportCode { get; set; } = string.Empty;
    public string? RequestedScope { get; set; }
    public Dictionary<string, string?> Filters { get; set; } = new();
    [Required]
    public string ExportFormat { get; set; } = "PDF"; // PDF, EXCEL, CSV
}

// Carries report export result data between application layers.
public class ReportExportResultDTO
{
    public long ExportHistoryId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] FileBytes { get; set; } = Array.Empty<byte>();
    public int RecordCount { get; set; }
}

// Carries report export history item data between application layers.
public class ReportExportHistoryItemDTO
{
    public long ExportHistoryID { get; set; }
    public string ReportCode { get; set; } = string.Empty;
    public string ReportName { get; set; } = string.Empty;
    public string ReportCategory { get; set; } = string.Empty;
    public string ResolvedScope { get; set; } = string.Empty;
    public string ExportFormat { get; set; } = string.Empty;
    public int RecordCount { get; set; }
    public string? FileName { get; set; }
    public DateTime RequestDate { get; set; }
    public string ExportStatus { get; set; } = "COMPLETED";
    public string? FailureReason { get; set; }
}

// ============================================================================
// Existing Payslip & Payroll Register DTOs (Preserved for compatibility)
// ============================================================================

public class PayslipEmployeeListItemDTO
{
    public long PayrollRecordId { get; set; }
    public int PayrollPeriodId { get; set; }
    public string PeriodCode { get; set; } = string.Empty;
    public string PeriodName { get; set; } = string.Empty;
    public int PayrollYear { get; set; }
    public int PayrollMonth { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime? PaymentDate { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public int? DepartmentId { get; set; }
    public string DepartmentName { get; set; } = "Unassigned";
    public int? DesignationId { get; set; }
    public string DesignationName { get; set; } = "Staff";
    public decimal BasicSalary { get; set; }
    public decimal TotalEarnings { get; set; }
    public decimal AllowanceTotal { get; set; }
    public decimal DeductionTotal { get; set; }
    public decimal GrossSalary { get; set; }
    public decimal NetSalary { get; set; }
    public decimal EmployerPayrollCost { get; set; }
    public decimal ScheduledWorkingDays { get; set; }
    public decimal WorkedDays { get; set; }
    public int OvertimeMinutes { get; set; }
    public decimal OvertimeAmount { get; set; }
    public string PayrollStatus { get; set; } = string.Empty;
    public string ValidationStatus { get; set; } = string.Empty;
    public bool IsFinalized { get; set; }
    public DateTime? FinalizedDate { get; set; }
    public string? FinalizedBy { get; set; }
    public string PayslipNumber { get; set; } = string.Empty;
}

// Carries payslip history item data between application layers.
public class PayslipHistoryItemDTO
{
    public long PayrollRecordId { get; set; }
    public int PayrollPeriodId { get; set; }
    public string PeriodCode { get; set; } = string.Empty;
    public string PeriodName { get; set; } = string.Empty;
    public int PayrollYear { get; set; }
    public int PayrollMonth { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime? PaymentDate { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = "Unassigned";
    public string DesignationName { get; set; } = "Staff";
    public decimal BasicSalary { get; set; }
    public decimal TotalEarnings { get; set; }
    public decimal AllowanceTotal { get; set; }
    public decimal DeductionTotal { get; set; }
    public decimal GrossSalary { get; set; }
    public decimal NetSalary { get; set; }
    public decimal ScheduledWorkingDays { get; set; }
    public decimal WorkedDays { get; set; }
    public decimal PaidLeaveDays { get; set; }
    public decimal UnpaidLeaveDays { get; set; }
    public int OvertimeMinutes { get; set; }
    public decimal OvertimeAmount { get; set; }
    public string PayrollStatus { get; set; } = string.Empty;
    public bool IsFinalized { get; set; }
    public DateTime? FinalizedDate { get; set; }
    public string PayslipNumber { get; set; } = string.Empty;
}

// Defines the paged payslip result behavior and data used by this feature.
public class PagedPayslipResult<T>
{
    public List<T> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
}

// Defines the payroll register export query behavior and data used by this feature.
public class PayrollRegisterExportQuery
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid PayrollPeriodID is required.")]
    public int PayrollPeriodId { get; set; }

    public int? DepartmentId { get; set; }

    public int? EmployeeId { get; set; }
}
