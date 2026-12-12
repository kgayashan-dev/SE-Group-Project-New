using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles department API requests, validation, and responses.
public class DepartmentController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;

    public DepartmentController(DBAccess dba, IHttpContextAccessor httpContextAccessor, APIHelper apiHelper)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
    }

    /// <summary>
    /// GET/POST Admin/GetActiveDepartmentLookup
    /// Lightweight active department lookup for HR, Attendance, Payroll, and Report transaction forms.
    /// Supports both GET and POST with comprehensive access verification.
    /// </summary>
    [HttpGet("GetActiveDepartmentLookup")]
    [HttpPost("GetActiveDepartmentLookup")]
    public IActionResult GetActiveDepartmentLookup()
    {
        var accessList = new[]
        {
            1001, 1002, 1003, 1004, 1005, 1008, 2001, 3001, 3002, 3101, 3102, 3104,
            4001, 4002, 4003, 4004, 5001, 5002, 5003, 5006, 5007, 6001, 6002, 6003,
            7001, 7002, 7003, 7004, 7005, 7006
        };
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(403, new { message = "Access denied. Insufficient permissions to load departments." });

        try
        {
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = DBNull.Value },
                new SqlParameter("@DepartmentCode", SqlDbType.NVarChar, 50) { Value = DBNull.Value },
                new SqlParameter("@DepartmentName", SqlDbType.NVarChar, 200) { Value = DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = true }
            };
            var dt = _dba.GetData("[dbo].[GetDepartmentList]", parameters);
            var options = dt.Rows.Cast<DataRow>().Select(row =>
            {
                var id = Convert.ToInt32(row["DepartmentID"]);
                var code = row.Table.Columns.Contains("DepartmentCode") ? row["DepartmentCode"]?.ToString() ?? "" : "";
                var name = row["DepartmentName"]?.ToString() ?? "Department";
                return new
                {
                    value = id,
                    label = !string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(name) ? $"{code} - {name}" : name,
                    description = code,
                    departmentId = id,
                    departmentCode = code,
                    departmentName = name,
                    isActive = true
                };
            });
            return Ok(new { success = true, data = options });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "GetActiveDepartmentLookup");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/InsertOrUpdateDepartment
    /// Inserts (@Action = 'I') or updates (@Action = 'U') a department in dbo.GP_Departments.
    /// AccessID: 4002 (Human Resources - Departments)
    /// </summary>
    [HttpPost("InsertOrUpdateDepartment")]
    public IActionResult InsertOrUpdateDepartment([FromBody] InsertOrUpdateDepartmentRequest request)
    {
        var accessList = new[] { 4002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Department Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (action == "U" && (!request.DepartmentId.HasValue || request.DepartmentId.Value <= 0))
                return BadRequest(new { message = "Valid DepartmentID is required for update." });

            if (string.IsNullOrWhiteSpace(request.DepartmentCode))
                return BadRequest(new { message = "Department code is required." });

            var trimmedCode = request.DepartmentCode.Trim().ToUpperInvariant();
            if (trimmedCode.Length > 50)
                return BadRequest(new { message = "Department code cannot exceed 50 characters." });

            if (string.IsNullOrWhiteSpace(request.DepartmentName))
                return BadRequest(new { message = "Department name is required." });

            var trimmedName = request.DepartmentName.Trim();
            if (trimmedName.Length > 200)
                return BadRequest(new { message = "Department name cannot exceed 200 characters." });

            if (request.Description != null && request.Description.Length > 500)
                return BadRequest(new { message = "Description cannot exceed 500 characters." });

            if (action == "I" && request.DepartmentHeadId.HasValue && request.DepartmentHeadId.Value > 0)
                return BadRequest(new { message = "Department must initially be created without a department head. Please create the department first, assign employees to it, and then update the department head." });

            if (action == "U" && request.DepartmentId.HasValue && request.ParentDepartmentId.HasValue && request.ParentDepartmentId.Value == request.DepartmentId.Value)
                return BadRequest(new { message = "A department cannot be its own parent." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[InsertOrUpdateDepartment]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = request.DepartmentId.HasValue ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@DepartmentCode", SqlDbType.NVarChar, 50) { Value = trimmedCode },
                new SqlParameter("@DepartmentName", SqlDbType.NVarChar, 200) { Value = trimmedName },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Description) ? DBNull.Value : (object)request.Description.Trim() },
                new SqlParameter("@ParentDepartmentID", SqlDbType.Int)
                    { Value = (request.ParentDepartmentId.HasValue && request.ParentDepartmentId.Value > 0) ? (object)request.ParentDepartmentId.Value : DBNull.Value },
                new SqlParameter("@DepartmentHeadID", SqlDbType.Int)
                    { Value = (request.DepartmentHeadId.HasValue && request.DepartmentHeadId.Value > 0) ? (object)request.DepartmentHeadId.Value : DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request.IsActive.GetValueOrDefault(true) },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            var returnId = request.DepartmentId;
            if (dt.Rows.Count > 0 && dt.Columns.Contains("DepartmentID") && dt.Rows[0]["DepartmentID"] != DBNull.Value)
            {
                returnId = Convert.ToInt32(dt.Rows[0]["DepartmentID"]);
            }

            var message = action == "I" ? "Department created successfully." : "Department updated successfully.";
            return Ok(new
            {
                message,
                departmentId = returnId,
                data = result.FirstOrDefault()
            });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DepartmentController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/GetDepartmentList
    /// Retrieves department list with optional filters.
    /// AccessID: 4002 (Human Resources - Departments)
    /// </summary>
    [HttpPost("GetDepartmentList")]
    public IActionResult GetDepartmentList([FromBody] GetDepartmentListRequest? request)
    {
        var accessList = new[] { 4002, 4001, 4003, 1001, 3002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[GetDepartmentList]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = request?.DepartmentId.HasValue == true ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@DepartmentCode", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request?.DepartmentCode) ? DBNull.Value : (object)request.DepartmentCode.Trim() },
                new SqlParameter("@DepartmentName", SqlDbType.NVarChar, 200)
                    { Value = string.IsNullOrWhiteSpace(request?.DepartmentName) ? DBNull.Value : (object)request.DepartmentName.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DepartmentController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetDepartmentById/{departmentId}
    /// Retrieves a single department by its ID.
    /// AccessID: 4002 (Human Resources - Departments)
    /// </summary>
    [HttpGet("GetDepartmentById/{departmentId}")]
    public IActionResult GetDepartmentById([FromRoute] int departmentId)
    {
        var accessList = new[] { 4002, 4001, 4003, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (departmentId <= 0)
                return BadRequest(new { message = "Valid DepartmentID is required." });

            var sp = "[dbo].[GetDepartmentById]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = departmentId }
            };

            var dt = _dba.GetData(sp, parameters);
            var list = APIHelper.ConvertAnonymousType(dt);

            if (list == null || list.Count == 0)
                return NotFound(new { message = $"Department with ID {departmentId} not found." });

            return Ok(list[0]);
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DepartmentController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/UpdateDepartmentStatus
    /// Activates or deactivates a department (soft status toggle).
    /// AccessID: 4002 (Human Resources - Departments)
    /// </summary>
    [HttpPost("UpdateDepartmentStatus")]
    public IActionResult UpdateDepartmentStatus([FromBody] UpdateDepartmentStatusRequest request)
    {
        var accessList = new[] { 4002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.DepartmentId <= 0)
                return BadRequest(new { message = "Valid DepartmentID is required." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[UpdateDepartmentStatus]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = request.DepartmentId },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            var statusMsg = request.IsActive ? "Department activated successfully." : "Department deactivated successfully.";
            return Ok(new
            {
                message = statusMsg,
                departmentId = request.DepartmentId,
                isActive = request.IsActive,
                data = result.FirstOrDefault()
            });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DepartmentController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetEmployeeLookup
    /// Helper endpoint to populate active employees for department heads.
    /// AccessID: 4002 (Human Resources - Departments)
    /// </summary>
    [HttpGet("GetEmployeeLookup")]
    [HttpPost("GetEmployeeLookup")]
    [HttpGet("GetActiveEmployeeLookup")]
    [HttpPost("GetActiveEmployeeLookup")]
    // Returns the result produced by get employee lookup.
    public IActionResult GetEmployeeLookup([FromQuery] bool? isActive = true, [FromQuery] int? departmentId = null)
    {
        var accessList = new[] { 4002, 4001, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[GetActiveEmployeeLookup]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (departmentId.HasValue && departmentId.Value > 0) ? (object)departmentId.Value : DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = isActive.HasValue ? (object)isActive.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DepartmentController");
            return StatusCode(statusCode, result);
        }
    }
}
