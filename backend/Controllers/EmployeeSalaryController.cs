using System;
using System.Data;
using System.Data.SqlClient;
using System.Text.Json;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles employee salary API requests, validation, and responses.
public class EmployeeSalaryController : ControllerBase
{
    private const int ACCESS_ID_EMPLOYEE_SALARY = 7005;

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<EmployeeSalaryController> _logger;

    public EmployeeSalaryController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<EmployeeSalaryController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 58200 && ex.Number <= 58299)
        {
            _logger.LogWarning("Business validation rejection in EmployeeSalaryController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }
        else
        {
            _logger.LogError(ex, "SQL error in EmployeeSalaryController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }

        switch (ex.Number)
        {
            case 58201:
                return BadRequest(new { success = false, message = "Valid EmployeeID is required and employee must exist." });
            case 58202:
                return BadRequest(new { success = false, message = "Employee is inactive. Salary revisions can only be managed for active employees." });
            case 58203:
                return BadRequest(new { success = false, message = "Basic salary must be greater than or equal to zero." });
            case 58204:
                return BadRequest(new { success = false, message = "Effective-from date is required." });
            case 58205:
                return BadRequest(new { success = false, message = "Effective-to date cannot be earlier than effective-from date." });
            case 58206:
                return Conflict(new { success = false, message = "An overlapping active salary revision exists for this employee." });
            case 58207:
                return NotFound(new { success = false, message = "Salary revision record not found." });
            case 58208:
                return BadRequest(new { success = false, message = "This salary revision is referenced by finalized payroll records and is permanently locked." });
            case 58209:
                return BadRequest(new { success = false, message = "Valid salary component is required." });
            case 58210:
                return BadRequest(new { success = false, message = "Cannot assign an inactive salary component." });
            case 58211:
                return Conflict(new { success = false, message = "This salary component is already assigned to this revision." });
            case 58212:
                return NotFound(new { success = false, message = "Employee salary component assignment not found." });
            case 58213:
                return BadRequest(new { success = false, message = "Override amount cannot be negative." });
            case 58214:
                return BadRequest(new { success = false, message = "Override percentage must be between 0 and 100." });
            case 58215:
                return BadRequest(new { success = false, message = "Percentage override requires a valid percentage base (cannot be NONE)." });
            case 58216:
                return BadRequest(new { success = false, message = "Currency code is required." });
            case 58217:
                return BadRequest(new { success = false, message = "Pay frequency must be MONTHLY, WEEKLY, or BI_WEEKLY." });
            case 58220:
                return BadRequest(new { success = false, message = "Override calculation type must match the component base calculation type." });
            case 58221:
                return BadRequest(new { success = false, message = "Override percentage calculation requires a valid percentage base (cannot be NONE)." });
            case 58222:
                return BadRequest(new { success = false, message = "Employee salary component assignment is already inactive." });
            default:
                return StatusCode(500, new { success = false, message = "An internal database error occurred while processing the employee salary operation." });
        }
    }

    [HttpGet("GetEmployeeSalaryConfiguration")]
    // Returns the result produced by get employee salary configuration.
    public IActionResult GetEmployeeSalaryConfiguration([FromQuery] int employeeId, [FromQuery] DateTime? asOfDate = null)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to view employee salary configurations." });

        if (employeeId < 0)
            return BadRequest(new { success = false, message = "Valid employeeId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@EmployeeID", employeeId),
                new SqlParameter("@AsOfDate", (object?)asOfDate ?? DBNull.Value)
            };

            var ds = _dba.GetDataSet("dbo.GetEmployeeSalaryConfiguration", pList);
            var headerTable = ds?.Tables.Count > 0 ? ds.Tables[0] : null;
            var componentsTable = ds?.Tables.Count > 1 ? ds.Tables[1] : null;

            var headerList = headerTable != null ? APIHelper.ConvertAnonymousType(headerTable) : null;
            var header = headerList is IEnumerable<object> hList ? System.Linq.Enumerable.FirstOrDefault(hList) : headerList;
            var components = componentsTable != null ? APIHelper.ConvertAnonymousType(componentsTable) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "Employee salary configuration retrieved successfully.",
                data = new
                {
                    header,
                    components
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetEmployeeSalaryConfiguration));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetEmployeeSalaryConfiguration");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving employee salary configuration." });
        }
    }

    [HttpGet("GetEmployeeLookup")]
    // Returns the result produced by get employee lookup.
    public IActionResult GetEmployeeLookup([FromQuery] bool? isActive = true)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to view employee salary configurations." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@IsActive", isActive.HasValue ? (object)isActive.Value : DBNull.Value)
            };

            var dt = _dba.GetData("dbo.GetEmployeeLookup", pList);
            var result = APIHelper.ConvertAnonymousType(dt);
            return Ok(new
            {
                success = true,
                message = "Employee lookup retrieved successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetEmployeeLookup));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetEmployeeLookup");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving employee lookup." });
        }
    }

    [HttpGet("SearchEmployeeLookup")]
    // Loads the data needed for search employee lookup.
    public IActionResult SearchEmployeeLookup(
        [FromQuery] string? search = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool activeOnly = true)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to search employees." });

        try
        {
            var result = EmployeeLookupHelper.ExecuteEmployeeLookup(_dba, search, pageNumber, pageSize, activeOnly);

            return Ok(new
            {
                success = true,
                message = "Employees retrieved successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SearchEmployeeLookup));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SearchEmployeeLookup");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while searching employees." });
        }
    }

    [HttpGet("GetEmployeeSalaryHistory")]
    // Returns the result produced by get employee salary history.
    public IActionResult GetEmployeeSalaryHistory([FromQuery] int employeeId)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to view employee salary history." });

        if (employeeId < 0)
            return BadRequest(new { success = false, message = "Valid employeeId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@EmployeeID", employeeId)
            };

            var dt = _dba.GetData("dbo.GetEmployeeSalaryHistory", pList);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Employee salary revision history retrieved successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetEmployeeSalaryHistory));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetEmployeeSalaryHistory");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving employee salary history." });
        }
    }

    [HttpGet("GetEmployeeSalaryComponentAssignments")]
    // Returns the result produced by get employee salary component assignments.
    public IActionResult GetEmployeeSalaryComponentAssignments([FromQuery] long salaryHistoryId)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to view component assignments." });

        if (salaryHistoryId <= 0)
            return BadRequest(new { success = false, message = "Valid salaryHistoryId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@SalaryHistoryID", salaryHistoryId)
            };

            var dt = _dba.GetData("dbo.GetEmployeeSalaryComponentAssignments", pList);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Salary component assignments retrieved successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetEmployeeSalaryComponentAssignments));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetEmployeeSalaryComponentAssignments");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving salary component assignments." });
        }
    }

    [HttpPost("CreateEmployeeSalaryRevision")]
    // Creates the employee salary revision after applying the required checks.
    public IActionResult CreateEmployeeSalaryRevision([FromBody] CreateSalaryRevisionRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to configure employee salaries." });

        if (request == null)
            return BadRequest(new { success = false, message = "Invalid request payload." });

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var actingUser))
            return Unauthorized(new { success = false, message = "Authentication required." });
        string? ipAddress = httpCtx?.Connection.RemoteIpAddress?.ToString();

        string? componentsJson = null;
        if (request.InitialComponents != null && request.InitialComponents.Count > 0)
        {
            componentsJson = JsonSerializer.Serialize(request.InitialComponents);
        }

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@EmployeeID", request.EmployeeID),
                new SqlParameter("@BasicSalary", request.BasicSalary),
                new SqlParameter("@CurrencyCode", (object?)request.CurrencyCode ?? "LKR"),
                new SqlParameter("@PayFrequency", (object?)request.PayFrequency ?? "MONTHLY"),
                new SqlParameter("@EffectiveFrom", request.EffectiveFrom),
                new SqlParameter("@EffectiveTo", (object?)request.EffectiveTo ?? DBNull.Value),
                new SqlParameter("@RevisionReason", (object?)request.RevisionReason ?? DBNull.Value),
                new SqlParameter("@InitialComponentsJson", (object?)componentsJson ?? DBNull.Value),
                new SqlParameter("@BSPUserID", actingUser),
                new SqlParameter("@IPAddress", (object?)ipAddress ?? DBNull.Value)
            };

            var ds = _dba.GetDataSet("dbo.CreateEmployeeSalaryRevision", pList);
            var headerTable = ds?.Tables.Count > 0 ? ds.Tables[0] : null;
            var componentsTable = ds?.Tables.Count > 1 ? ds.Tables[1] : null;

            var headerList = headerTable != null ? APIHelper.ConvertAnonymousType(headerTable) : null;
            var header = headerList is IEnumerable<object> hList ? System.Linq.Enumerable.FirstOrDefault(hList) : headerList;
            var components = componentsTable != null ? APIHelper.ConvertAnonymousType(componentsTable) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "Employee salary revision created successfully.",
                data = new
                {
                    header,
                    components
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(CreateEmployeeSalaryRevision));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in CreateEmployeeSalaryRevision");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while creating employee salary revision." });
        }
    }

    [HttpPost("SaveEmployeeSalaryComponentAssignment")]
    // Updates data through save employee salary component assignment and keeps the state consistent.
    public IActionResult SaveEmployeeSalaryComponentAssignment([FromBody] SaveSalaryComponentAssignmentRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to modify salary components." });

        if (request == null || request.SalaryHistoryID <= 0 || request.SalaryComponentID <= 0)
            return BadRequest(new { success = false, message = "Valid salaryHistoryID and salaryComponentID are required." });

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var actingUser))
            return Unauthorized(new { success = false, message = "Authentication required." });
        string? ipAddress = httpCtx?.Connection.RemoteIpAddress?.ToString();

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@EmployeeSalaryComponentID", (object?)request.EmployeeSalaryComponentID ?? DBNull.Value),
                new SqlParameter("@SalaryHistoryID", request.SalaryHistoryID),
                new SqlParameter("@SalaryComponentID", request.SalaryComponentID),
                new SqlParameter("@OverrideCalculationType", (object?)request.OverrideCalculationType ?? DBNull.Value),
                new SqlParameter("@OverrideAmount", (object?)request.OverrideAmount ?? DBNull.Value),
                new SqlParameter("@OverridePercentage", (object?)request.OverridePercentage ?? DBNull.Value),
                new SqlParameter("@OverridePercentageBase", (object?)request.OverridePercentageBase ?? DBNull.Value),
                new SqlParameter("@EffectiveFrom", (object?)request.EffectiveFrom ?? DBNull.Value),
                new SqlParameter("@EffectiveTo", (object?)request.EffectiveTo ?? DBNull.Value),
                new SqlParameter("@IsActive", request.IsActive),
                new SqlParameter("@BSPUserID", actingUser),
                new SqlParameter("@IPAddress", (object?)ipAddress ?? DBNull.Value)
            };

            var dt = _dba.GetData("dbo.SaveEmployeeSalaryComponentAssignment", pList);
            var result = APIHelper.ConvertAnonymousType(dt);
            var record = result is IEnumerable<object> list ? System.Linq.Enumerable.FirstOrDefault(list) : result;

            return Ok(new
            {
                success = true,
                message = "Salary component assignment saved successfully.",
                data = record
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveEmployeeSalaryComponentAssignment));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveEmployeeSalaryComponentAssignment");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while saving component assignment." });
        }
    }

    [HttpPost("RemoveEmployeeSalaryComponentAssignment")]
    // Safely completes the remove employee salary component assignment operation.
    public IActionResult RemoveEmployeeSalaryComponentAssignment([FromBody] long employeeSalaryComponentId)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to remove salary components." });

        if (employeeSalaryComponentId <= 0)
            return BadRequest(new { success = false, message = "Valid employeeSalaryComponentId is required." });

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var actingUser))
            return Unauthorized(new { success = false, message = "Authentication required." });
        string? ipAddress = httpCtx?.Connection.RemoteIpAddress?.ToString();

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@EmployeeSalaryComponentID", employeeSalaryComponentId),
                new SqlParameter("@BSPUserID", actingUser),
                new SqlParameter("@IPAddress", (object?)ipAddress ?? DBNull.Value)
            };

            _dba.ExecuteCommand("dbo.RemoveEmployeeSalaryComponentAssignment", pList);

            return Ok(new
            {
                success = true,
                message = "Salary component assignment removed successfully."
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(RemoveEmployeeSalaryComponentAssignment));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in RemoveEmployeeSalaryComponentAssignment");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while removing component assignment." });
        }
    }

    [HttpPost("SetEmployeeSalaryRevisionActiveStatus")]
    // Updates data through set employee salary revision active status and keeps the state consistent.
    public IActionResult SetEmployeeSalaryRevisionActiveStatus([FromBody] SalaryRevisionActiveToggleRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to toggle salary revisions." });

        if (request == null || request.SalaryHistoryID <= 0)
            return BadRequest(new { success = false, message = "Valid salaryHistoryID is required." });

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var actingUser))
            return Unauthorized(new { success = false, message = "Authentication required." });
        string? ipAddress = httpCtx?.Connection.RemoteIpAddress?.ToString();

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@SalaryHistoryID", request.SalaryHistoryID),
                new SqlParameter("@IsActive", request.IsActive),
                new SqlParameter("@BSPUserID", actingUser),
                new SqlParameter("@IPAddress", (object?)ipAddress ?? DBNull.Value),
                new SqlParameter("@Remarks", (object?)request.Remarks ?? DBNull.Value)
            };

            var ds = _dba.GetDataSet("dbo.SetEmployeeSalaryRevisionActiveStatus", pList);
            var headerTable = ds?.Tables.Count > 0 ? ds.Tables[0] : null;
            var componentsTable = ds?.Tables.Count > 1 ? ds.Tables[1] : null;

            var headerList = headerTable != null ? APIHelper.ConvertAnonymousType(headerTable) : null;
            var header = headerList is IEnumerable<object> hList ? System.Linq.Enumerable.FirstOrDefault(hList) : headerList;
            var components = componentsTable != null ? APIHelper.ConvertAnonymousType(componentsTable) : new List<System.Dynamic.ExpandoObject>();

            string statusStr = request.IsActive ? "activated" : "deactivated";
            return Ok(new
            {
                success = true,
                message = $"Salary revision {statusStr} successfully.",
                data = new
                {
                    header,
                    components
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SetEmployeeSalaryRevisionActiveStatus));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SetEmployeeSalaryRevisionActiveStatus");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while toggling revision status." });
        }
    }

    [HttpGet("GetEmployeeSalaryPreview")]
    // Returns the result produced by get employee salary preview.
    public IActionResult GetEmployeeSalaryPreview(
        [FromQuery] int employeeId,
        [FromQuery] long? salaryHistoryId = null,
        [FromQuery] DateTime? asOfDate = null)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to preview employee salaries." });

        if (employeeId < 0)
            return BadRequest(new { success = false, message = "Valid employeeId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@EmployeeID", employeeId),
                new SqlParameter("@SalaryHistoryID", (object?)salaryHistoryId ?? DBNull.Value),
                new SqlParameter("@AsOfDate", (object?)asOfDate ?? DBNull.Value)
            };

            var ds = _dba.GetDataSet("dbo.GetEmployeeSalaryPreview", pList);
            var summaryTable = ds?.Tables.Count > 0 ? ds.Tables[0] : null;
            var itemsTable = ds?.Tables.Count > 1 ? ds.Tables[1] : null;

            var summaryList = summaryTable != null ? APIHelper.ConvertAnonymousType(summaryTable) : null;
            var summary = summaryList is IEnumerable<object> sList ? System.Linq.Enumerable.FirstOrDefault(sList) : summaryList;
            var items = itemsTable != null ? APIHelper.ConvertAnonymousType(itemsTable) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "Salary calculation preview generated successfully.",
                data = new
                {
                    summary,
                    items
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetEmployeeSalaryPreview));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetEmployeeSalaryPreview");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while previewing salary calculation." });
        }
    }
}
