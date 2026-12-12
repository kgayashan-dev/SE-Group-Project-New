using System;
using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles salary component API requests, validation, and responses.
public class SalaryComponentController : ControllerBase
{
    private const int ACCESS_ID_SALARY_COMPONENTS = 7004;
    private const int ACCESS_ID_EMPLOYEE_SALARY = 7005;

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<SalaryComponentController> _logger;

    public SalaryComponentController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<SalaryComponentController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 58100 && ex.Number <= 58199)
        {
            _logger.LogWarning("Business validation rejection in SalaryComponentController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }
        else
        {
            _logger.LogError(ex, "SQL error in SalaryComponentController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }

        switch (ex.Number)
        {
            case 58101:
                return BadRequest(new { success = false, message = "Component code is required." });
            case 58102:
                return BadRequest(new { success = false, message = "Component name is required." });
            case 58103:
                return BadRequest(new { success = false, message = "Invalid component type. Must be EARNING, DEDUCTION, EMPLOYER_CONTRIBUTION, or INFORMATIONAL." });
            case 58104:
                return BadRequest(new { success = false, message = "Invalid calculation type. Must be FIXED, PERCENTAGE, FORMULA, or SYSTEM_CALCULATED." });
            case 58105:
                return BadRequest(new { success = false, message = "Invalid percentage base. Must be BASIC_SALARY, GROSS_EARNINGS, PENSIONABLE_EARNINGS, TAXABLE_EARNINGS, or NONE." });
            case 58106:
                return BadRequest(new { success = false, message = "Calculation order must be a positive integer greater than 0." });
            case 58107:
                return BadRequest(new { success = false, message = "Effective-to date cannot be earlier than effective-from date." });
            case 58108:
                return Conflict(new { success = false, message = "A salary component with this code already exists." });
            case 58109:
                return BadRequest(new { success = false, message = "Fixed components require a valid non-negative default amount." });
            case 58110:
                return BadRequest(new { success = false, message = "Percentage components require a percentage between 0 and 100, and a valid base (cannot be NONE)." });
            case 58113:
                return NotFound(new { success = false, message = "Salary component not found." });
            case 58114:
                return BadRequest(new { success = false, message = "Invalid action specified." });
            case 58115:
                return BadRequest(new { success = false, message = "Component type and calculation type cannot be modified once the component has financial usage." });
            case 58116:
                return BadRequest(new { success = false, message = "Cannot deactivate a salary component that is actively assigned to current employee salary configurations." });
            default:
                return StatusCode(500, new { success = false, message = "An internal database error occurred while processing the salary component operation." });
        }
    }

    [HttpGet("GetSalaryComponentList")]
    // Returns the result produced by get salary component list.
    public IActionResult GetSalaryComponentList(
        [FromQuery] string? searchText = null,
        [FromQuery] string? componentType = null,
        [FromQuery] string? calculationType = null,
        [FromQuery] string? isActive = "ALL",
        [FromQuery] bool includeExpired = true)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_SALARY_COMPONENTS }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to manage salary components." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@SearchText", (object?)searchText ?? DBNull.Value),
                new SqlParameter("@ComponentType", (object?)componentType ?? DBNull.Value),
                new SqlParameter("@CalculationType", (object?)calculationType ?? DBNull.Value),
                new SqlParameter("@IsActive", (object?)isActive ?? "ALL"),
                new SqlParameter("@IncludeExpired", includeExpired)
            };

            var dt = _dba.GetData("dbo.GetSalaryComponentList", pList);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Salary component list retrieved successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetSalaryComponentList));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetSalaryComponentList");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving the salary component list." });
        }
    }

    [HttpGet("GetSalaryComponentById")]
    // Returns the result produced by get salary component by id.
    public IActionResult GetSalaryComponentById([FromQuery] int salaryComponentID)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_SALARY_COMPONENTS }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to view salary components." });

        if (salaryComponentID <= 0)
            return BadRequest(new { success = false, message = "Valid salaryComponentID is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@SalaryComponentID", salaryComponentID)
            };

            var dt = _dba.GetData("dbo.GetSalaryComponentById", pList);
            if (dt == null || dt.Rows.Count == 0)
                return NotFound(new { success = false, message = "Salary component not found." });

            var result = APIHelper.ConvertAnonymousType(dt);
            var record = result is IEnumerable<object> list ? System.Linq.Enumerable.FirstOrDefault(list) : result;

            return Ok(new
            {
                success = true,
                message = "Salary component details retrieved successfully.",
                data = record
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetSalaryComponentById));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetSalaryComponentById");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving the salary component." });
        }
    }

    [HttpPost("SaveSalaryComponent")]
    // Updates data through save salary component and keeps the state consistent.
    public IActionResult SaveSalaryComponent([FromBody] SalaryComponentSaveRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_SALARY_COMPONENTS }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to manage salary components." });

        if (request == null)
            return BadRequest(new { success = false, message = "Invalid request payload." });

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var actingUser))
            return Unauthorized(new { success = false, message = "Authentication required." });
        string? ipAddress = httpCtx?.Connection.RemoteIpAddress?.ToString();

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@SalaryComponentID", (object?)request.SalaryComponentID ?? DBNull.Value),
                new SqlParameter("@Action", string.IsNullOrWhiteSpace(request.Action) ? "I" : request.Action.ToUpper()),
                new SqlParameter("@ComponentCode", (object?)request.ComponentCode ?? DBNull.Value),
                new SqlParameter("@ComponentName", (object?)request.ComponentName ?? DBNull.Value),
                new SqlParameter("@ComponentType", (object?)request.ComponentType ?? DBNull.Value),
                new SqlParameter("@CalculationType", (object?)request.CalculationType ?? DBNull.Value),
                new SqlParameter("@DefaultAmount", request.DefaultAmount),
                new SqlParameter("@DefaultPercentage", request.DefaultPercentage),
                new SqlParameter("@PercentageBase", (object?)request.PercentageBase ?? "NONE"),
                new SqlParameter("@IsTaxable", request.IsTaxable),
                new SqlParameter("@IsPensionable", request.IsPensionable),
                new SqlParameter("@IsEpfEligible", request.IsEpfEligible),
                new SqlParameter("@IsEtfEligible", request.IsEtfEligible),
                new SqlParameter("@IsRecurring", request.IsRecurring),
                new SqlParameter("@AffectsGrossSalary", request.AffectsGrossSalary),
                new SqlParameter("@AffectsNetSalary", request.AffectsNetSalary),
                new SqlParameter("@CalculationOrder", request.CalculationOrder),
                new SqlParameter("@EffectiveFrom", (object?)request.EffectiveFrom ?? DBNull.Value),
                new SqlParameter("@EffectiveTo", (object?)request.EffectiveTo ?? DBNull.Value),
                new SqlParameter("@IsActive", request.IsActive),
                new SqlParameter("@Description", (object?)request.Description ?? DBNull.Value),
                new SqlParameter("@BSPUserID", actingUser),
                new SqlParameter("@IPAddress", (object?)ipAddress ?? DBNull.Value)
            };

            var dt = _dba.GetData("dbo.InsertOrUpdateSalaryComponent", pList);
            var result = APIHelper.ConvertAnonymousType(dt);
            var record = result is IEnumerable<object> list ? System.Linq.Enumerable.FirstOrDefault(list) : result;

            string actionVerb = request.Action?.ToUpper() == "U" ? "updated" : "created";
            return Ok(new
            {
                success = true,
                message = $"Salary component {actionVerb} successfully.",
                data = record
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveSalaryComponent));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveSalaryComponent");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while saving the salary component." });
        }
    }

    [HttpPost("SetSalaryComponentActiveStatus")]
    // Updates data through set salary component active status and keeps the state consistent.
    public IActionResult SetSalaryComponentActiveStatus([FromBody] SalaryComponentActiveToggleRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_SALARY_COMPONENTS }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to manage salary components." });

        if (request == null || request.SalaryComponentID <= 0)
            return BadRequest(new { success = false, message = "Valid salaryComponentID is required." });

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var actingUser))
            return Unauthorized(new { success = false, message = "Authentication required." });
        string? ipAddress = httpCtx?.Connection.RemoteIpAddress?.ToString();

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@SalaryComponentID", request.SalaryComponentID),
                new SqlParameter("@IsActive", request.IsActive),
                new SqlParameter("@BSPUserID", actingUser),
                new SqlParameter("@IPAddress", (object?)ipAddress ?? DBNull.Value),
                new SqlParameter("@Remarks", (object?)request.Remarks ?? DBNull.Value)
            };

            var dt = _dba.GetData("dbo.SetSalaryComponentActiveStatus", pList);
            var result = APIHelper.ConvertAnonymousType(dt);
            var record = result is IEnumerable<object> list ? System.Linq.Enumerable.FirstOrDefault(list) : result;

            string statusStr = request.IsActive ? "activated" : "deactivated";
            return Ok(new
            {
                success = true,
                message = $"Salary component {statusStr} successfully.",
                data = record
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SetSalaryComponentActiveStatus));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SetSalaryComponentActiveStatus");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while toggling the salary component status." });
        }
    }

    [HttpGet("GetActiveSalaryComponentLookup")]
    // Returns the result produced by get active salary component lookup.
    public IActionResult GetActiveSalaryComponentLookup([FromQuery] string? componentType = null)
    {
        var httpCtx = _httpContextAccessor.HttpContext;
        // Allowed for users who have either Salary Component Management (7004) OR Employee Salary Configuration (7005)
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_SALARY_COMPONENTS, ACCESS_ID_EMPLOYEE_SALARY }, httpCtx))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to view salary components." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@ComponentType", (object?)componentType ?? DBNull.Value)
            };

            var dt = _dba.GetData("dbo.GetActiveSalaryComponentLookup", pList);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Active salary components lookup retrieved successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetActiveSalaryComponentLookup));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetActiveSalaryComponentLookup");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving active salary components." });
        }
    }
}
