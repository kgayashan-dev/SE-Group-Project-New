using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles hierarchy API requests, validation, and responses.
public class HierarchyController : ControllerBase
{
    public const int ACCESS_ID_HIERARCHY = 4004;
    public const int ACCESS_ID_DESIGNATIONS = 4003;

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<HierarchyController> _logger;

    public HierarchyController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<HierarchyController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    // Checks whether the access meets the required conditions.
    private IActionResult? ValidateAccess(out string userId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId))
        {
            return StatusCode(401, new { success = false, message = "Authentication required. Please log in." });
        }

        // Allow users with either Organization Hierarchy (4004) or Designations/HR access (4003)
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_HIERARCHY, ACCESS_ID_DESIGNATIONS }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to view the Organization Hierarchy." });
        }

        return null;
    }

    /// <summary>
    /// GET /api/Hierarchy/departments
    /// Returns the complete hierarchical structure of departments.
    /// </summary>
    [HttpGet("departments")]
    public IActionResult GetDepartmentHierarchy(
        [FromQuery] int? rootDepartmentId = null,
        [FromQuery] bool includeInactive = false,
        [FromQuery] int maximumDepth = 50)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        try
        {
            if (maximumDepth < 1) maximumDepth = 1;
            if (maximumDepth > 100) maximumDepth = 100;

            var parameters = new List<SqlParameter>
            {
                new("@RootDepartmentID", SqlDbType.Int)
                    { Value = rootDepartmentId.HasValue && rootDepartmentId.Value > 0 ? (object)rootDepartmentId.Value : DBNull.Value },
                new("@IncludeInactive", SqlDbType.Bit) { Value = includeInactive },
                new("@MaximumDepth", SqlDbType.Int) { Value = maximumDepth }
            };

            var dt = _dba.GetData("[dbo].[GetDepartmentHierarchy]", parameters.ToArray());
            var list = new List<DepartmentHierarchyNodeDTO>();

            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new DepartmentHierarchyNodeDTO
                    {
                        DepartmentID = GetInt32OrDefault(row, "DepartmentID"),
                        DepartmentCode = GetStringOrDefault(row, "DepartmentCode"),
                        DepartmentName = GetStringOrDefault(row, "DepartmentName"),
                        Description = GetStringOrNull(row, "Description"),
                        ParentDepartmentID = GetInt32OrNull(row, "ParentDepartmentID"),
                        ParentDepartmentName = GetStringOrNull(row, "ParentDepartmentName"),
                        HierarchyLevel = GetInt32OrDefault(row, "HierarchyLevel", 1),
                        SortPath = GetStringOrDefault(row, "SortPath"),
                        IsActive = GetBooleanOrDefault(row, "IsActive"),
                        DepartmentHeadID = GetInt32OrNull(row, "DepartmentHeadID"),
                        DepartmentHeadEmployeeNumber = GetStringOrNull(row, "DepartmentHeadEmployeeNumber"),
                        DepartmentHeadName = GetStringOrNull(row, "DepartmentHeadName"),
                        DepartmentHeadDesignation = GetStringOrNull(row, "DepartmentHeadDesignation"),
                        DepartmentHeadIsActive = HasValue(row, "DepartmentHeadIsActive") ? Convert.ToBoolean(row["DepartmentHeadIsActive"]) : null,
                        ActiveEmployeeCount = GetInt32OrDefault(row, "ActiveEmployeeCount"),
                        ChildDepartmentCount = GetInt32OrDefault(row, "ChildDepartmentCount"),
                        IntegrityWarning = GetStringOrNull(row, "IntegrityWarning"),
                        CycleDetected = GetBooleanOrDefault(row, "CycleDetected")
                    });
                }
            }

            return Ok(new { success = true, data = list, count = list.Count });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in HierarchyController.GetDepartmentHierarchy: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "Database error while fetching department hierarchy." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in HierarchyController.GetDepartmentHierarchy: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while fetching department hierarchy." });
        }
    }

    /// <summary>
    /// GET /api/Hierarchy/employees
    /// Returns the reporting hierarchy of employees.
    /// </summary>
    [HttpGet("employees")]
    public IActionResult GetEmployeeReportingHierarchy(
        [FromQuery] int? rootEmployeeId = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] string? searchText = null,
        [FromQuery] bool includeInactive = false,
        [FromQuery] int maximumDepth = 50)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        try
        {
            if (maximumDepth < 1) maximumDepth = 1;
            if (maximumDepth > 100) maximumDepth = 100;

            var parameters = new List<SqlParameter>
            {
                new("@RootEmployeeID", SqlDbType.Int)
                    { Value = rootEmployeeId.HasValue && rootEmployeeId.Value > 0 ? (object)rootEmployeeId.Value : DBNull.Value },
                new("@DepartmentID", SqlDbType.Int)
                    { Value = departmentId.HasValue && departmentId.Value > 0 ? (object)departmentId.Value : DBNull.Value },
                new("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : (object)searchText.Trim() },
                new("@IncludeInactive", SqlDbType.Bit) { Value = includeInactive },
                new("@MaximumDepth", SqlDbType.Int) { Value = maximumDepth }
            };

            var dt = _dba.GetData("[dbo].[GetEmployeeReportingHierarchy]", parameters.ToArray());
            var list = new List<EmployeeHierarchyNodeDTO>();

            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new EmployeeHierarchyNodeDTO
                    {
                        EmployeeID = GetInt32OrDefault(row, "EmployeeID"),
                        EmployeeNumber = GetStringOrDefault(row, "EmployeeNumber"),
                        DisplayName = GetStringOrDefault(row, "DisplayName"),
                        FirstName = GetStringOrNull(row, "FirstName"),
                        LastName = GetStringOrNull(row, "LastName"),
                        Email = GetStringOrNull(row, "Email"),
                        DepartmentID = GetInt32OrNull(row, "DepartmentID"),
                        DepartmentCode = GetStringOrNull(row, "DepartmentCode"),
                        DepartmentName = GetStringOrNull(row, "DepartmentName"),
                        DesignationID = GetInt32OrNull(row, "DesignationID"),
                        DesignationCode = GetStringOrNull(row, "DesignationCode"),
                        DesignationTitle = GetStringOrNull(row, "DesignationTitle"),
                        JobLevelID = GetInt32OrNull(row, "JobLevelID"),
                        JobLevelCode = GetStringOrNull(row, "JobLevelCode"),
                        JobLevelName = GetStringOrNull(row, "JobLevelName"),
                        RankOrder = GetInt32OrNull(row, "RankOrder"),
                        ReportingManagerEmployeeID = GetInt32OrNull(row, "ReportingManagerEmployeeID"),
                        ReportingManagerEmployeeNumber = GetStringOrNull(row, "ReportingManagerEmployeeNumber"),
                        ReportingManagerName = GetStringOrNull(row, "ReportingManagerName"),
                        HierarchyDepth = GetInt32OrDefault(row, "HierarchyDepth", 1),
                        SortPath = GetStringOrDefault(row, "SortPath"),
                        DirectReportCount = GetInt32OrDefault(row, "DirectReportCount"),
                        IsActive = GetBooleanOrDefault(row, "IsActive"),
                        EmploymentStatus = GetStringOrNull(row, "EmploymentStatus"),
                        IntegrityWarning = GetStringOrNull(row, "IntegrityWarning"),
                        CycleDetected = GetBooleanOrDefault(row, "CycleDetected")
                    });
                }
            }

            return Ok(new { success = true, data = list, count = list.Count });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in HierarchyController.GetEmployeeReportingHierarchy: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "Database error while fetching employee reporting hierarchy." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in HierarchyController.GetEmployeeReportingHierarchy: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while fetching employee reporting hierarchy." });
        }
    }

    /// <summary>
    /// GET /api/Hierarchy/employee/{employeeId}
    /// Returns comprehensive node details for an employee (manager chain, direct reports, warnings).
    /// </summary>
    [HttpGet("employee/{employeeId:int}")]
    public IActionResult GetEmployeeDetails(int employeeId)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (employeeId <= 0)
            return BadRequest(new { success = false, message = "Invalid EmployeeID provided." });

        try
        {
            var parameters = new[]
            {
                new SqlParameter("@NodeType", SqlDbType.NVarChar, 20) { Value = "EMPLOYEE" },
                new SqlParameter("@NodeID", SqlDbType.Int) { Value = employeeId }
            };

            var ds = _dba.GetDataSet("[dbo].[GetHierarchyNodeDetails]", parameters);
            if (ds == null || ds.Tables.Count == 0 || ds.Tables[0].Rows.Count == 0)
            {
                return NotFound(new { success = false, message = $"Employee with ID {employeeId} was not found." });
            }

            var primaryRow = ds.Tables[0].Rows[0];
            var details = new EmployeeHierarchyDetailsDTO
            {
                EmployeeID = GetInt32OrDefault(primaryRow, "EmployeeID"),
                EmployeeNumber = GetStringOrDefault(primaryRow, "EmployeeNumber"),
                DisplayName = GetStringOrDefault(primaryRow, "DisplayName"),
                FirstName = GetStringOrNull(primaryRow, "FirstName"),
                LastName = GetStringOrNull(primaryRow, "LastName"),
                Email = GetStringOrNull(primaryRow, "Email"),
                ContactNumber = GetStringOrNull(primaryRow, "ContactNumber"),
                HireDate = HasValue(primaryRow, "HireDate") ? Convert.ToDateTime(primaryRow["HireDate"]) : null,
                EmploymentType = GetStringOrNull(primaryRow, "EmploymentType"),
                EmploymentStatus = GetStringOrNull(primaryRow, "EmploymentStatus"),
                IsActive = GetBooleanOrDefault(primaryRow, "IsActive"),
                DepartmentID = GetInt32OrNull(primaryRow, "DepartmentID"),
                DepartmentCode = GetStringOrNull(primaryRow, "DepartmentCode"),
                DepartmentName = GetStringOrNull(primaryRow, "DepartmentName"),
                DepartmentHeadID = GetInt32OrNull(primaryRow, "DepartmentHeadID"),
                DepartmentHeadName = GetStringOrNull(primaryRow, "DepartmentHeadName"),
                DesignationID = GetInt32OrNull(primaryRow, "DesignationID"),
                DesignationCode = GetStringOrNull(primaryRow, "DesignationCode"),
                DesignationTitle = GetStringOrNull(primaryRow, "DesignationTitle"),
                JobLevelID = GetInt32OrNull(primaryRow, "JobLevelID"),
                JobLevelCode = GetStringOrNull(primaryRow, "JobLevelCode"),
                JobLevelName = GetStringOrNull(primaryRow, "JobLevelName"),
                RankOrder = GetInt32OrNull(primaryRow, "RankOrder"),
                ReportingManagerEmployeeID = GetInt32OrNull(primaryRow, "ReportingManagerEmployeeID"),
                ReportingManagerEmployeeNumber = GetStringOrNull(primaryRow, "ReportingManagerEmployeeNumber"),
                ReportingManagerName = GetStringOrNull(primaryRow, "ReportingManagerName"),
                ReportingManagerDesignation = GetStringOrNull(primaryRow, "ReportingManagerDesignation"),
                ActiveDirectReportsCount = GetInt32OrDefault(primaryRow, "ActiveDirectReportsCount"),
                TotalDirectReportsCount = GetInt32OrDefault(primaryRow, "TotalDirectReportsCount")
            };

            // Table 1: Manager Chain
            if (ds.Tables.Count > 1 && ds.Tables[1].Rows.Count > 0)
            {
                foreach (DataRow row in ds.Tables[1].Rows)
                {
                    details.ManagerChain.Add(new ManagerChainItemDTO
                    {
                        StepNumber = GetInt32OrDefault(row, "StepNumber"),
                        ManagerEmployeeID = GetInt32OrDefault(row, "ManagerEmployeeID"),
                        ManagerEmployeeNumber = GetStringOrDefault(row, "ManagerEmployeeNumber"),
                        ManagerName = GetStringOrDefault(row, "ManagerName"),
                        DepartmentCode = GetStringOrNull(row, "DepartmentCode"),
                        DepartmentName = GetStringOrNull(row, "DepartmentName"),
                        DesignationTitle = GetStringOrNull(row, "DesignationTitle"),
                        JobLevelCode = GetStringOrNull(row, "JobLevelCode"),
                        JobLevelName = GetStringOrNull(row, "JobLevelName"),
                        RankOrder = GetInt32OrNull(row, "RankOrder"),
                        IsActive = GetBooleanOrDefault(row, "IsActive"),
                        EmploymentStatus = GetStringOrNull(row, "EmploymentStatus"),
                        CycleDetected = GetBooleanOrDefault(row, "CycleDetected")
                    });
                }
            }

            // Table 2: Direct Reports
            if (ds.Tables.Count > 2 && ds.Tables[2].Rows.Count > 0)
            {
                foreach (DataRow row in ds.Tables[2].Rows)
                {
                    details.DirectReports.Add(new DirectReportDTO
                    {
                        EmployeeID = GetInt32OrDefault(row, "EmployeeID"),
                        EmployeeNumber = GetStringOrDefault(row, "EmployeeNumber"),
                        DisplayName = GetStringOrDefault(row, "DisplayName"),
                        FirstName = GetStringOrNull(row, "FirstName"),
                        LastName = GetStringOrNull(row, "LastName"),
                        Email = GetStringOrNull(row, "Email"),
                        HireDate = HasValue(row, "HireDate") ? Convert.ToDateTime(row["HireDate"]) : null,
                        DepartmentID = GetInt32OrNull(row, "DepartmentID"),
                        DepartmentCode = GetStringOrNull(row, "DepartmentCode"),
                        DepartmentName = GetStringOrNull(row, "DepartmentName"),
                        DesignationID = GetInt32OrNull(row, "DesignationID"),
                        DesignationTitle = GetStringOrNull(row, "DesignationTitle"),
                        JobLevelID = GetInt32OrNull(row, "JobLevelID"),
                        JobLevelCode = GetStringOrNull(row, "JobLevelCode"),
                        JobLevelName = GetStringOrNull(row, "JobLevelName"),
                        RankOrder = GetInt32OrNull(row, "RankOrder"),
                        DirectReportCount = GetInt32OrDefault(row, "DirectReportCount"),
                        IsActive = GetBooleanOrDefault(row, "IsActive"),
                        EmploymentStatus = GetStringOrNull(row, "EmploymentStatus")
                    });
                }
            }

            // Table 3: Warnings
            if (ds.Tables.Count > 3 && ds.Tables[3].Rows.Count > 0)
            {
                foreach (DataRow row in ds.Tables[3].Rows)
                {
                    var warning = GetStringOrNull(row, "IntegrityWarning");
                    if (!string.IsNullOrWhiteSpace(warning))
                        details.Warnings.Add(warning);
                }
            }

            return Ok(new { success = true, data = details });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in HierarchyController.GetEmployeeDetails({EmployeeID}): {Message}", employeeId, ex.Message);
            return StatusCode(500, new { success = false, message = "Database error while fetching employee details." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in HierarchyController.GetEmployeeDetails({EmployeeID}): {Message}", employeeId, ex.Message);
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while fetching employee details." });
        }
    }

    /// <summary>
    /// GET /api/Hierarchy/department/{departmentId}
    /// Returns comprehensive node details for a department (parent chain, children, members, warnings).
    /// </summary>
    [HttpGet("department/{departmentId:int}")]
    public IActionResult GetDepartmentDetails(int departmentId)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (departmentId <= 0)
            return BadRequest(new { success = false, message = "Invalid DepartmentID provided." });

        try
        {
            var parameters = new[]
            {
                new SqlParameter("@NodeType", SqlDbType.NVarChar, 20) { Value = "DEPARTMENT" },
                new SqlParameter("@NodeID", SqlDbType.Int) { Value = departmentId }
            };

            var ds = _dba.GetDataSet("[dbo].[GetHierarchyNodeDetails]", parameters);
            if (ds == null || ds.Tables.Count == 0 || ds.Tables[0].Rows.Count == 0)
            {
                return NotFound(new { success = false, message = $"Department with ID {departmentId} was not found." });
            }

            var primaryRow = ds.Tables[0].Rows[0];
            var details = new DepartmentHierarchyDetailsDTO
            {
                DepartmentID = GetInt32OrDefault(primaryRow, "DepartmentID"),
                DepartmentCode = GetStringOrDefault(primaryRow, "DepartmentCode"),
                DepartmentName = GetStringOrDefault(primaryRow, "DepartmentName"),
                Description = GetStringOrNull(primaryRow, "Description"),
                ParentDepartmentID = GetInt32OrNull(primaryRow, "ParentDepartmentID"),
                ParentDepartmentCode = GetStringOrNull(primaryRow, "ParentDepartmentCode"),
                ParentDepartmentName = GetStringOrNull(primaryRow, "ParentDepartmentName"),
                DepartmentHeadID = GetInt32OrNull(primaryRow, "DepartmentHeadID"),
                DepartmentHeadEmployeeNumber = GetStringOrNull(primaryRow, "DepartmentHeadEmployeeNumber"),
                DepartmentHeadName = GetStringOrNull(primaryRow, "DepartmentHeadName"),
                DepartmentHeadDesignation = GetStringOrNull(primaryRow, "DepartmentHeadDesignation"),
                DepartmentHeadIsActive = HasValue(primaryRow, "DepartmentHeadIsActive") ? Convert.ToBoolean(primaryRow["DepartmentHeadIsActive"]) : null,
                IsActive = GetBooleanOrDefault(primaryRow, "IsActive"),
                ActiveEmployeeCount = GetInt32OrDefault(primaryRow, "ActiveEmployeeCount"),
                TotalEmployeeCount = GetInt32OrDefault(primaryRow, "TotalEmployeeCount"),
                ActiveChildDepartmentsCount = GetInt32OrDefault(primaryRow, "ActiveChildDepartmentsCount")
            };

            // Table 1: Upward Parent Chain
            if (ds.Tables.Count > 1 && ds.Tables[1].Rows.Count > 0)
            {
                foreach (DataRow row in ds.Tables[1].Rows)
                {
                    details.ParentChain.Add(new UpwardDepartmentStepDTO
                    {
                        StepNumber = GetInt32OrDefault(row, "StepNumber"),
                        DepartmentID = GetInt32OrDefault(row, "DepartmentID"),
                        DepartmentCode = GetStringOrDefault(row, "DepartmentCode"),
                        DepartmentName = GetStringOrDefault(row, "DepartmentName"),
                        ParentDepartmentID = GetInt32OrNull(row, "ParentDepartmentID"),
                        CycleDetected = GetBooleanOrDefault(row, "CycleDetected")
                    });
                }
            }

            // Table 2: Child Departments
            if (ds.Tables.Count > 2 && ds.Tables[2].Rows.Count > 0)
            {
                foreach (DataRow row in ds.Tables[2].Rows)
                {
                    details.ChildDepartments.Add(new ChildDepartmentNodeDTO
                    {
                        DepartmentID = GetInt32OrDefault(row, "DepartmentID"),
                        DepartmentCode = GetStringOrDefault(row, "DepartmentCode"),
                        DepartmentName = GetStringOrDefault(row, "DepartmentName"),
                        IsActive = GetBooleanOrDefault(row, "IsActive"),
                        DepartmentHeadID = GetInt32OrNull(row, "DepartmentHeadID"),
                        DepartmentHeadName = GetStringOrNull(row, "DepartmentHeadName"),
                        ActiveEmployeeCount = GetInt32OrDefault(row, "ActiveEmployeeCount")
                    });
                }
            }

            // Table 3: Department Members
            if (ds.Tables.Count > 3 && ds.Tables[3].Rows.Count > 0)
            {
                foreach (DataRow row in ds.Tables[3].Rows)
                {
                    details.Members.Add(new DepartmentMemberDTO
                    {
                        EmployeeID = GetInt32OrDefault(row, "EmployeeID"),
                        EmployeeNumber = GetStringOrDefault(row, "EmployeeNumber"),
                        DisplayName = GetStringOrDefault(row, "DisplayName"),
                        DesignationName = GetStringOrNull(row, "DesignationName"),
                        JobLevelName = GetStringOrNull(row, "JobLevelName"),
                        RankOrder = GetInt32OrNull(row, "RankOrder"),
                        ManagerEmployeeID = GetInt32OrNull(row, "ManagerEmployeeID"),
                        ManagerName = GetStringOrNull(row, "ManagerName"),
                        IsActive = GetBooleanOrDefault(row, "IsActive")
                    });
                }
            }

            // Table 4: Warnings
            if (ds.Tables.Count > 4 && ds.Tables[4].Rows.Count > 0)
            {
                foreach (DataRow row in ds.Tables[4].Rows)
                {
                    var warning = GetStringOrNull(row, "IntegrityWarning");
                    if (!string.IsNullOrWhiteSpace(warning))
                        details.Warnings.Add(warning);
                }
            }

            return Ok(new { success = true, data = details });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in HierarchyController.GetDepartmentDetails({DepartmentID}): {Message}", departmentId, ex.Message);
            return StatusCode(500, new { success = false, message = "Database error while fetching department details." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in HierarchyController.GetDepartmentDetails({DepartmentID}): {Message}", departmentId, ex.Message);
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while fetching department details." });
        }
    }

    /// <summary>
    /// GET /api/Hierarchy/employee/{employeeId}/manager-chain
    /// Returns the sequential upward supervisor reporting chain.
    /// </summary>
    [HttpGet("employee/{employeeId:int}/manager-chain")]
    public IActionResult GetManagerChain(int employeeId, [FromQuery] int maximumDepth = 50)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (employeeId <= 0)
            return BadRequest(new { success = false, message = "Invalid EmployeeID provided." });

        try
        {
            if (maximumDepth < 1) maximumDepth = 1;
            if (maximumDepth > 100) maximumDepth = 100;

            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId },
                new SqlParameter("@MaximumDepth", SqlDbType.Int) { Value = maximumDepth }
            };

            var dt = _dba.GetData("[dbo].[GetManagerChain]", parameters);
            var list = new List<ManagerChainItemDTO>();

            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new ManagerChainItemDTO
                    {
                        StepNumber = GetInt32OrDefault(row, "StepNumber"),
                        ManagerEmployeeID = GetInt32OrDefault(row, "ManagerEmployeeID"),
                        ManagerEmployeeNumber = GetStringOrDefault(row, "ManagerEmployeeNumber"),
                        ManagerName = GetStringOrDefault(row, "ManagerName"),
                        DepartmentCode = GetStringOrNull(row, "DepartmentCode"),
                        DepartmentName = GetStringOrNull(row, "DepartmentName"),
                        DesignationTitle = GetStringOrNull(row, "DesignationTitle"),
                        JobLevelCode = GetStringOrNull(row, "JobLevelCode"),
                        JobLevelName = GetStringOrNull(row, "JobLevelName"),
                        RankOrder = GetInt32OrNull(row, "RankOrder"),
                        IsActive = GetBooleanOrDefault(row, "IsActive"),
                        EmploymentStatus = GetStringOrNull(row, "EmploymentStatus"),
                        CycleDetected = GetBooleanOrDefault(row, "CycleDetected")
                    });
                }
            }

            return Ok(new { success = true, data = list, count = list.Count });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in HierarchyController.GetManagerChain({EmployeeID}): {Message}", employeeId, ex.Message);
            return StatusCode(500, new { success = false, message = "Database error while fetching manager chain." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in HierarchyController.GetManagerChain({EmployeeID}): {Message}", employeeId, ex.Message);
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while fetching manager chain." });
        }
    }

    /// <summary>
    /// GET /api/Hierarchy/employee/{employeeId}/direct-reports
    /// Returns immediate subordinates reporting to the specified manager.
    /// </summary>
    [HttpGet("employee/{employeeId:int}/direct-reports")]
    public IActionResult GetDirectReports(int employeeId, [FromQuery] bool includeInactive = false)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (employeeId <= 0)
            return BadRequest(new { success = false, message = "Invalid EmployeeID provided." });

        try
        {
            var parameters = new[]
            {
                new SqlParameter("@ManagerEmployeeID", SqlDbType.Int) { Value = employeeId },
                new SqlParameter("@IncludeInactive", SqlDbType.Bit) { Value = includeInactive }
            };

            var dt = _dba.GetData("[dbo].[GetEmployeeDirectReports]", parameters);
            var list = new List<DirectReportDTO>();

            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new DirectReportDTO
                    {
                        EmployeeID = GetInt32OrDefault(row, "EmployeeID"),
                        EmployeeNumber = GetStringOrDefault(row, "EmployeeNumber"),
                        DisplayName = GetStringOrDefault(row, "DisplayName"),
                        FirstName = GetStringOrNull(row, "FirstName"),
                        LastName = GetStringOrNull(row, "LastName"),
                        Email = GetStringOrNull(row, "Email"),
                        HireDate = HasValue(row, "HireDate") ? Convert.ToDateTime(row["HireDate"]) : null,
                        DepartmentID = GetInt32OrNull(row, "DepartmentID"),
                        DepartmentCode = GetStringOrNull(row, "DepartmentCode"),
                        DepartmentName = GetStringOrNull(row, "DepartmentName"),
                        DesignationID = GetInt32OrNull(row, "DesignationID"),
                        DesignationTitle = GetStringOrNull(row, "DesignationTitle"),
                        JobLevelID = GetInt32OrNull(row, "JobLevelID"),
                        JobLevelCode = GetStringOrNull(row, "JobLevelCode"),
                        JobLevelName = GetStringOrNull(row, "JobLevelName"),
                        RankOrder = GetInt32OrNull(row, "RankOrder"),
                        DirectReportCount = GetInt32OrDefault(row, "DirectReportCount"),
                        IsActive = GetBooleanOrDefault(row, "IsActive"),
                        EmploymentStatus = GetStringOrNull(row, "EmploymentStatus")
                    });
                }
            }

            return Ok(new { success = true, data = list, count = list.Count });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in HierarchyController.GetDirectReports({EmployeeID}): {Message}", employeeId, ex.Message);
            return StatusCode(500, new { success = false, message = "Database error while fetching direct reports." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in HierarchyController.GetDirectReports({EmployeeID}): {Message}", employeeId, ex.Message);
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while fetching direct reports." });
        }
    }

    /// <summary>
    /// GET /api/Hierarchy/integrity
    /// Returns detected hierarchy integrity anomalies, circular references, and warnings.
    /// </summary>
    [HttpGet("integrity")]
    public IActionResult GetIntegrityIssues(
        [FromQuery] int? departmentId = null,
        [FromQuery] string? severity = null)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        try
        {
            var parameters = new List<SqlParameter>
            {
                new("@DepartmentID", SqlDbType.Int)
                    { Value = departmentId.HasValue && departmentId.Value > 0 ? (object)departmentId.Value : DBNull.Value },
                new("@Severity", SqlDbType.NVarChar, 20)
                    { Value = string.IsNullOrWhiteSpace(severity) ? DBNull.Value : (object)severity.Trim().ToUpperInvariant() }
            };

            var dt = _dba.GetData("[dbo].[GetHierarchyIntegrityIssues]", parameters.ToArray());
            var list = new List<HierarchyIntegrityIssueDTO>();

            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new HierarchyIntegrityIssueDTO
                    {
                        IssueID = GetInt32OrDefault(row, "IssueID"),
                        EntityType = GetStringOrDefault(row, "EntityType"),
                        EntityID = GetInt32OrDefault(row, "EntityID"),
                        EntityCode = GetStringOrNull(row, "EntityCode"),
                        EntityName = GetStringOrNull(row, "EntityName"),
                        IssueType = GetStringOrDefault(row, "IssueType"),
                        Severity = GetStringOrDefault(row, "Severity", "WARNING"),
                        Explanation = GetStringOrDefault(row, "Explanation"),
                        SuggestedCorrection = GetStringOrDefault(row, "SuggestedCorrection"),
                        NavigationURL = GetStringOrDefault(row, "NavigationURL")
                    });
                }
            }

            return Ok(new { success = true, data = list, count = list.Count });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in HierarchyController.GetIntegrityIssues: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "Database error while fetching hierarchy integrity issues." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in HierarchyController.GetIntegrityIssues: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while fetching hierarchy integrity issues." });
        }
    }

    #region DataRow Safe Extractors
    // Checks whether the value meets the required conditions.
    private static bool HasValue(DataRow row, string col) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value;

    // Returns the result produced by get int32 or default.
    private static int GetInt32OrDefault(DataRow row, string col, int defaultValue = 0) =>
        HasValue(row, col) ? Convert.ToInt32(row[col]) : defaultValue;

    // Returns the result produced by get int32 or null.
    private static int? GetInt32OrNull(DataRow row, string col) =>
        HasValue(row, col) ? Convert.ToInt32(row[col]) : null;

    // Returns the result produced by get boolean or default.
    private static bool GetBooleanOrDefault(DataRow row, string col, bool defaultValue = false) =>
        HasValue(row, col) ? Convert.ToBoolean(row[col]) : defaultValue;

    // Returns the result produced by get string or null.
    private static string? GetStringOrNull(DataRow row, string col) =>
        HasValue(row, col) ? row[col].ToString() : null;

    // Returns the result produced by get string or default.
    private static string GetStringOrDefault(DataRow row, string col, string defaultValue = "") =>
        HasValue(row, col) ? row[col].ToString() ?? defaultValue : defaultValue;
    #endregion
}
