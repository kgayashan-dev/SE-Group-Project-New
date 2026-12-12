using System;
using System.Collections.Generic;

namespace backend.Model;

/// <summary>
/// DTO representing a department in the hierarchical tree structure.
/// Corresponds to dbo.GetDepartmentHierarchy.
/// </summary>
public class DepartmentHierarchyNodeDTO
{
    public int DepartmentID { get; set; }
    public string DepartmentCode { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? ParentDepartmentID { get; set; }
    public string? ParentDepartmentName { get; set; }
    public int HierarchyLevel { get; set; }
    public string SortPath { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int? DepartmentHeadID { get; set; }
    public string? DepartmentHeadEmployeeNumber { get; set; }
    public string? DepartmentHeadName { get; set; }
    public string? DepartmentHeadDesignation { get; set; }
    public bool? DepartmentHeadIsActive { get; set; }
    public int ActiveEmployeeCount { get; set; }
    public int ChildDepartmentCount { get; set; }
    public string? IntegrityWarning { get; set; }
    public bool CycleDetected { get; set; }
}

/// <summary>
/// DTO representing an employee in the reporting hierarchy tree.
/// Corresponds to dbo.GetEmployeeReportingHierarchy.
/// </summary>
public class EmployeeHierarchyNodeDTO
{
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public int? DesignationID { get; set; }
    public string? DesignationCode { get; set; }
    public string? DesignationTitle { get; set; }
    public int? JobLevelID { get; set; }
    public string? JobLevelCode { get; set; }
    public string? JobLevelName { get; set; }
    public int? RankOrder { get; set; }
    public int? ReportingManagerEmployeeID { get; set; }
    public string? ReportingManagerEmployeeNumber { get; set; }
    public string? ReportingManagerName { get; set; }
    public int HierarchyDepth { get; set; }
    public string SortPath { get; set; } = string.Empty;
    public int DirectReportCount { get; set; }
    public bool IsActive { get; set; }
    public string? EmploymentStatus { get; set; }
    public string? IntegrityWarning { get; set; }
    public bool CycleDetected { get; set; }
}

/// <summary>
/// DTO representing an item in the upward reporting manager chain.
/// Corresponds to dbo.GetManagerChain.
/// </summary>
public class ManagerChainItemDTO
{
    public int StepNumber { get; set; }
    public int ManagerEmployeeID { get; set; }
    public string ManagerEmployeeNumber { get; set; } = string.Empty;
    public string ManagerName { get; set; } = string.Empty;
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public string? DesignationTitle { get; set; }
    public string? JobLevelCode { get; set; }
    public string? JobLevelName { get; set; }
    public int? RankOrder { get; set; }
    public bool IsActive { get; set; }
    public string? EmploymentStatus { get; set; }
    public bool CycleDetected { get; set; }
}

/// <summary>
/// DTO representing a direct subordinate report.
/// Corresponds to dbo.GetEmployeeDirectReports.
/// </summary>
public class DirectReportDTO
{
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public DateTime? HireDate { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public int? DesignationID { get; set; }
    public string? DesignationTitle { get; set; }
    public int? JobLevelID { get; set; }
    public string? JobLevelCode { get; set; }
    public string? JobLevelName { get; set; }
    public int? RankOrder { get; set; }
    public int DirectReportCount { get; set; }
    public bool IsActive { get; set; }
    public string? EmploymentStatus { get; set; }
}

/// <summary>
/// DTO representing an organizational integrity issue or relationship anomaly.
/// Corresponds to dbo.GetHierarchyIntegrityIssues.
/// </summary>
public class HierarchyIntegrityIssueDTO
{
    public int IssueID { get; set; }
    public string EntityType { get; set; } = string.Empty; // 'EMPLOYEE' or 'DEPARTMENT'
    public int EntityID { get; set; }
    public string? EntityCode { get; set; }
    public string? EntityName { get; set; }
    public string IssueType { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty; // 'ERROR', 'WARNING', 'INFO'
    public string Explanation { get; set; } = string.Empty;
    public string SuggestedCorrection { get; set; } = string.Empty;
    public string NavigationURL { get; set; } = string.Empty;
}

/// <summary>
/// Comprehensive node details for an employee in the hierarchy drawer/panel.
/// </summary>
public class EmployeeHierarchyDetailsDTO
{
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public string? ContactNumber { get; set; }
    public DateTime? HireDate { get; set; }
    public string? EmploymentType { get; set; }
    public string? EmploymentStatus { get; set; }
    public bool IsActive { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public int? DepartmentHeadID { get; set; }
    public string? DepartmentHeadName { get; set; }
    public int? DesignationID { get; set; }
    public string? DesignationCode { get; set; }
    public string? DesignationTitle { get; set; }
    public int? JobLevelID { get; set; }
    public string? JobLevelCode { get; set; }
    public string? JobLevelName { get; set; }
    public int? RankOrder { get; set; }
    public int? ReportingManagerEmployeeID { get; set; }
    public string? ReportingManagerEmployeeNumber { get; set; }
    public string? ReportingManagerName { get; set; }
    public string? ReportingManagerDesignation { get; set; }
    public int ActiveDirectReportsCount { get; set; }
    public int TotalDirectReportsCount { get; set; }

    public List<ManagerChainItemDTO> ManagerChain { get; set; } = new();
    public List<DirectReportDTO> DirectReports { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

/// <summary>
/// Upward department breadcrumb step in the department hierarchy.
/// </summary>
public class UpwardDepartmentStepDTO
{
    public int StepNumber { get; set; }
    public int DepartmentID { get; set; }
    public string DepartmentCode { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public int? ParentDepartmentID { get; set; }
    public bool CycleDetected { get; set; }
}

/// <summary>
/// Immediate child department node in the department hierarchy details.
/// </summary>
public class ChildDepartmentNodeDTO
{
    public int DepartmentID { get; set; }
    public string DepartmentCode { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int? DepartmentHeadID { get; set; }
    public string? DepartmentHeadName { get; set; }
    public int ActiveEmployeeCount { get; set; }
}

/// <summary>
/// Member employee of a department.
/// </summary>
public class DepartmentMemberDTO
{
    public int EmployeeID { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? DesignationName { get; set; }
    public string? JobLevelName { get; set; }
    public int? RankOrder { get; set; }
    public int? ManagerEmployeeID { get; set; }
    public string? ManagerName { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>
/// Comprehensive node details for a department in the hierarchy drawer/panel.
/// </summary>
public class DepartmentHierarchyDetailsDTO
{
    public int DepartmentID { get; set; }
    public string DepartmentCode { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? ParentDepartmentID { get; set; }
    public string? ParentDepartmentCode { get; set; }
    public string? ParentDepartmentName { get; set; }
    public int? DepartmentHeadID { get; set; }
    public string? DepartmentHeadEmployeeNumber { get; set; }
    public string? DepartmentHeadName { get; set; }
    public string? DepartmentHeadDesignation { get; set; }
    public bool? DepartmentHeadIsActive { get; set; }
    public bool IsActive { get; set; }
    public int ActiveEmployeeCount { get; set; }
    public int TotalEmployeeCount { get; set; }
    public int ActiveChildDepartmentsCount { get; set; }

    public List<UpwardDepartmentStepDTO> ParentChain { get; set; } = new();
    public List<ChildDepartmentNodeDTO> ChildDepartments { get; set; } = new();
    public List<DepartmentMemberDTO> Members { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}
