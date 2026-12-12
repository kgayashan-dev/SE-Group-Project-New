using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles designation API requests, validation, and responses.
public class DesignationController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;

    public DesignationController(DBAccess dba, IHttpContextAccessor httpContextAccessor, APIHelper apiHelper)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
    }

    /// <summary>
    /// POST Admin/InsertOrUpdateDesignation
    /// Inserts (@Action = 'I') or updates (@Action = 'U') a designation in dbo.GP_Designations with JobLevelID.
    /// AccessID: 4003 (Human Resources - Designations)
    /// </summary>
    [HttpPost("InsertOrUpdateDesignation")]
    public IActionResult InsertOrUpdateDesignation([FromBody] InsertOrUpdateDesignationRequest request)
    {
        var accessList = new[] { 4003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Designation Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (action == "U")
            {
                if (!request.DesignationId.HasValue || request.DesignationId.Value <= 0)
                {
                    if (int.TryParse(HttpContext.Request.Query["designationId"], out var qId) && qId > 0)
                        request.DesignationId = qId;
                    else if (int.TryParse(HttpContext.Request.Query["designationID"], out var qId2) && qId2 > 0)
                        request.DesignationId = qId2;
                    else if (int.TryParse(HttpContext.Request.Query["id"], out var qId3) && qId3 > 0)
                        request.DesignationId = qId3;
                }

                if ((!request.DesignationId.HasValue || request.DesignationId.Value <= 0) && string.IsNullOrWhiteSpace(request.DesignationCode))
                    return BadRequest(new { message = "Valid DesignationID is required for update." });
            }

            if (string.IsNullOrWhiteSpace(request.DesignationCode))
                return BadRequest(new { message = "Designation code is required." });

            var trimmedCode = request.DesignationCode.Trim().ToUpperInvariant();
            if (trimmedCode.Length > 50)
                return BadRequest(new { message = "Designation code cannot exceed 50 characters." });

            if (string.IsNullOrWhiteSpace(request.DesignationName))
                return BadRequest(new { message = "Designation name is required." });

            var trimmedName = request.DesignationName.Trim();
            if (trimmedName.Length > 200)
                return BadRequest(new { message = "Designation name cannot exceed 200 characters." });

            if (request.JobLevelId <= 0)
                return BadRequest(new { message = "Valid JobLevelID is required." });

            if (request.Description != null && request.Description.Length > 500)
                return BadRequest(new { message = "Description cannot exceed 500 characters." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[InsertOrUpdateDesignation]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@DesignationID", SqlDbType.Int)
                    { Value = (action == "U" && request.DesignationId.HasValue && request.DesignationId.Value > 0) ? (object)request.DesignationId.Value : DBNull.Value },
                new SqlParameter("@DesignationCode", SqlDbType.NVarChar, 50) { Value = trimmedCode },
                new SqlParameter("@DesignationName", SqlDbType.NVarChar, 200) { Value = trimmedName },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (request.DepartmentId.HasValue && request.DepartmentId.Value > 0) ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@JobLevelID", SqlDbType.Int) { Value = request.JobLevelId },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Description) ? DBNull.Value : (object)request.Description.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request.IsActive.GetValueOrDefault(true) },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            var returnId = request.DesignationId;
            if (dt.Rows.Count > 0 && dt.Columns.Contains("DesignationID") && dt.Rows[0]["DesignationID"] != DBNull.Value)
            {
                returnId = Convert.ToInt32(dt.Rows[0]["DesignationID"]);
            }

            return Ok(new
            {
                success = true,
                message = action == "I" ? "Designation created successfully." : "Designation updated successfully.",
                designationId = returnId,
                data = result
            });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DesignationController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/GetDesignationList
    /// Retrieves designations with optional filtering by code, name, department, job level, status, and search text.
    /// AccessID: 4003 (Human Resources - Designations)
    /// </summary>
    [HttpPost("GetDesignationList")]
    public IActionResult GetDesignationList([FromBody] GetDesignationListRequest? request)
    {
        var accessList = new[] { 4003, 4001, 4002, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Designation Management." });try
        {
            var sp = "[dbo].[GetDesignationList]";
            var parameters = new[]
            {
                new SqlParameter("@DesignationID", SqlDbType.Int)
                    { Value = (request?.DesignationId.HasValue == true && request.DesignationId.Value >= 0) ? (object)request.DesignationId.Value : DBNull.Value },
                new SqlParameter("@DesignationCode", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request?.DesignationCode) ? DBNull.Value : (object)request.DesignationCode.Trim() },
                new SqlParameter("@DesignationName", SqlDbType.NVarChar, 200)
                    { Value = string.IsNullOrWhiteSpace(request?.DesignationName) ? DBNull.Value : (object)request.DesignationName.Trim() },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (request?.DepartmentId.HasValue == true && request.DepartmentId.Value > 0) ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@JobLevelID", SqlDbType.Int)
                    { Value = (request?.JobLevelId.HasValue == true && request.JobLevelId.Value > 0) ? (object)request.JobLevelId.Value : DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value },
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 200)
                    { Value = string.IsNullOrWhiteSpace(request?.SearchText) ? DBNull.Value : (object)request.SearchText.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DesignationController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetDesignationById/{designationId}
    /// Retrieves a single designation by DesignationID.
    /// AccessID: 4003 (Human Resources - Designations)
    /// </summary>
    [HttpGet("GetDesignationById/{designationId}")]
    public IActionResult GetDesignationById(int designationId)
    {
        var accessList = new[] { 4003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });if (designationId < 0)
            return BadRequest(new { message = "Valid DesignationID is required." });

        try
        {
            var sp = "[dbo].[GetDesignationById]";
            var parameters = new[]
            {
                new SqlParameter("@DesignationID", SqlDbType.Int) { Value = designationId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count == 0)
                return NotFound(new { message = "Designation not found." });

            var list = APIHelper.ConvertAnonymousType(dt) as IEnumerable<object>;
            return Ok(list != null ? list.Cast<object>().FirstOrDefault() : null);
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DesignationController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetActiveDesignationLookup
    /// Helper endpoint returning active designations for dropdown selections.
    /// When departmentId or jobLevelId is supplied, filters accordingly.
    /// AccessID: 4003, 4001, 4002, 1001
    /// </summary>
    [HttpGet("GetActiveDesignationLookup")]
    [HttpPost("GetActiveDesignationLookup")]
    public IActionResult GetActiveDesignationLookup([FromQuery] int? departmentId = null, [FromQuery] int? jobLevelId = null)
    {
        var accessList = new[]
        {
            1001, 1002, 1003, 1004, 1005, 1008, 2001, 3001, 3002, 3101, 3102, 3104,
            4001, 4002, 4003, 4004, 5001, 5002, 5003, 5006, 5007, 6001, 6002, 6003,
            7001, 7002, 7003, 7004, 7005, 7006
        };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[GetActiveDesignationLookup]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (departmentId.HasValue && departmentId.Value >= 0) ? (object)departmentId.Value : DBNull.Value },
                new SqlParameter("@JobLevelID", SqlDbType.Int)
                    { Value = (jobLevelId.HasValue && jobLevelId.Value >= 0) ? (object)jobLevelId.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var options = dt.Rows.Cast<DataRow>().Select(row =>
            {
                var id = Convert.ToInt32(row["DesignationID"]);
                var code = row["DesignationCode"]?.ToString() ?? "";
                var name = row["DesignationName"]?.ToString() ?? "";
                var deptId = row.Table.Columns.Contains("DepartmentID") && row["DepartmentID"] != DBNull.Value ? (int?)Convert.ToInt32(row["DepartmentID"]) : null;
                var deptName = row.Table.Columns.Contains("DepartmentName") && row["DepartmentName"] != DBNull.Value ? row["DepartmentName"]?.ToString() : null;
                var jLevelId = row.Table.Columns.Contains("JobLevelID") && row["JobLevelID"] != DBNull.Value ? (int?)Convert.ToInt32(row["JobLevelID"]) : null;
                var jLevelCode = row.Table.Columns.Contains("JobLevelCode") && row["JobLevelCode"] != DBNull.Value ? row["JobLevelCode"]?.ToString() : null;
                var isActive = !row.Table.Columns.Contains("IsActive") || row["IsActive"] == DBNull.Value || Convert.ToBoolean(row["IsActive"]);

                return new
                {
                    value = id.ToString(),
                    label = string.IsNullOrWhiteSpace(code) ? name : $"{code} – {name}",
                    description = !string.IsNullOrWhiteSpace(deptName) ? deptName : "Global / Shared",
                    isActive = isActive,
                    designationId = id,
                    designationCode = code,
                    designationName = name,
                    departmentId = deptId,
                    departmentName = deptName,
                    jobLevelId = jLevelId,
                    jobLevelCode = jLevelCode,
                    displayName = string.IsNullOrWhiteSpace(code) ? name : $"{code} – {name}"
                };
            }).ToList();

            return Ok(new { success = true, data = options });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DesignationController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/UpdateDesignationStatus
    /// Activates or deactivates a designation.
    /// Rejects deactivation if active employees are currently assigned to this designation.
    /// AccessID: 4003 (Human Resources - Designations)
    /// </summary>
    [HttpPost("UpdateDesignationStatus")]
    public IActionResult UpdateDesignationStatus([FromBody] UpdateDesignationStatusRequest request)
    {
        var accessList = new[] { 4003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });if (request != null && (!request.DesignationId.HasValue || request.DesignationId.Value <= 0))
        {
            if (int.TryParse(HttpContext.Request.Query["designationId"], out var qId) && qId > 0)
                request.DesignationId = qId;
            else if (int.TryParse(HttpContext.Request.Query["designationID"], out var qId2) && qId2 > 0)
                request.DesignationId = qId2;
            else if (int.TryParse(HttpContext.Request.Query["id"], out var qId3) && qId3 > 0)
                request.DesignationId = qId3;
        }

        if (request == null || !request.DesignationId.HasValue || request.DesignationId.Value <= 0)
            return BadRequest(new { message = "Valid DesignationID is required." });

        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var actingUser))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[UpdateDesignationStatus]";
            var parameters = new[]
            {
                new SqlParameter("@DesignationID", SqlDbType.Int) { Value = request.DesignationId },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = actingUser },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DesignationController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/AssignEmployeeDesignation
    /// Assigns or modifies an employee's designation.
    /// Validates active status and department compatibility.
    /// AccessID: 4003, 4001
    /// </summary>
    [HttpPost("AssignEmployeeDesignation")]
    public IActionResult AssignEmployeeDesignation([FromBody] AssignEmployeeDesignationRequest request)
    {
        var accessList = new[] { 4003, 4001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });if (request == null || request.EmployeeId <= 0)
            return BadRequest(new { message = "Valid EmployeeID is required." });

        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var actingUser))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[AssignEmployeeDesignation]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = request.EmployeeId },
                new SqlParameter("@DesignationID", SqlDbType.Int)
                    { Value = (request.DesignationId.HasValue && request.DesignationId.Value > 0) ? (object)request.DesignationId.Value : DBNull.Value },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = actingUser },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DesignationController");
            return StatusCode(statusCode, result);
        }
    }
}
