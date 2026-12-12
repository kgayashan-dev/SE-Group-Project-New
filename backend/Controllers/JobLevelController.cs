using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles job level API requests, validation, and responses.
public class JobLevelController : ControllerBase
{
    private const int ManagementAccessId = 4007;
    private static readonly int[] LookupAccessIds =
    {
        4001, 4003, 4004, 4007, 6003, 7001, 7005
    };

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;

    public JobLevelController(DBAccess dba, IHttpContextAccessor httpContextAccessor, APIHelper apiHelper)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
    }

    [HttpGet("GetActiveJobLevelLookup")]
    [HttpPost("GetActiveJobLevelLookup")]
    // Returns the result produced by get active job level lookup.
    public IActionResult GetActiveJobLevelLookup()
    {
        var authError = Authorize(LookupAccessIds, "load job levels");
        if (authError != null) return authError;

        try
        {
            var dt = _dba.GetData("[dbo].[GetActiveJobLevelLookup]", Array.Empty<SqlParameter>());
            var options = dt.Rows.Cast<DataRow>().Select(row =>
            {
                var id = Convert.ToInt32(row["JobLevelID"]);
                var code = row["JobLevelCode"]?.ToString() ?? string.Empty;
                var name = row["JobLevelName"]?.ToString() ?? string.Empty;
                var rank = Convert.ToInt32(row["RankOrder"]);
                return new
                {
                    value = id.ToString(),
                    label = $"{code} – {name}",
                    jobLevelId = id,
                    jobLevelCode = code,
                    jobLevelName = name,
                    description = row["Description"] == DBNull.Value ? null : row["Description"]?.ToString(),
                    rankOrder = rank,
                    isActive = true
                };
            }).ToList();

            return Ok(new { success = true, message = "Job levels loaded successfully.", data = options });
        }
        catch (Exception ex)
        {
            return SanitizedError(ex, "GetActiveJobLevelLookup");
        }
    }

    [HttpGet("GetJobLevelList")]
    [HttpPost("GetJobLevelList")]
    // Returns the result produced by get job level list.
    public IActionResult GetJobLevelList([FromBody] GetJobLevelListRequest? request = null)
    {
        var authError = Authorize(new[] { ManagementAccessId }, "manage job levels");
        if (authError != null) return authError;

        try
        {
            var parameters = new[]
            {
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100) { Value = string.IsNullOrWhiteSpace(request?.SearchText) ? DBNull.Value : request.SearchText.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request?.IsActive.HasValue == true ? request.IsActive.Value : DBNull.Value },
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = request?.PageNumber > 0 ? request.PageNumber : 1 },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = request?.PageSize > 0 ? request.PageSize : 20 }
            };
            var dt = _dba.GetData("[dbo].[GetJobLevelList]", parameters);
            var data = APIHelper.ConvertAnonymousType(dt);
            var totalRecords = dt.Rows.Count > 0 ? Convert.ToInt32(dt.Rows[0]["TotalRecords"]) : 0;
            var totalPages = dt.Rows.Count > 0 ? Convert.ToInt32(dt.Rows[0]["TotalPages"]) : 0;
            return Ok(new { success = true, message = "Job levels loaded successfully.", data, totalRecords, totalPages });
        }
        catch (Exception ex)
        {
            return SanitizedError(ex, "GetJobLevelList");
        }
    }

    [HttpGet("GetJobLevelByID")]
    // Returns the result produced by get job level by id.
    public IActionResult GetJobLevelByID([FromQuery] int jobLevelId)
    {
        var authError = Authorize(new[] { ManagementAccessId }, "manage job levels");
        if (authError != null) return authError;
        if (jobLevelId <= 0) return BadRequest(new { success = false, message = "A valid Job Level is required." });

        try
        {
            var dt = _dba.GetData("[dbo].[GetJobLevelByID]", new[] { new SqlParameter("@JobLevelID", SqlDbType.Int) { Value = jobLevelId } });
            if (dt.Rows.Count == 0) return NotFound(new { success = false, message = "Job level not found." });
            return Ok(new { success = true, message = "Job level loaded successfully.", data = APIHelper.ConvertAnonymousType(dt).First() });
        }
        catch (Exception ex)
        {
            return SanitizedError(ex, "GetJobLevelByID");
        }
    }

    [HttpPost("InsertOrUpdateJobLevel")]
    // Creates the or update job level after applying the required checks.
    public IActionResult InsertOrUpdateJobLevel([FromBody] InsertOrUpdateJobLevelRequest request)
    {
        var authError = Authorize(new[] { ManagementAccessId }, "manage job levels");
        if (authError != null) return authError;
        if (request == null) return BadRequest(new { success = false, message = "Request body is required." });

        var action = request.Action?.Trim().ToUpperInvariant();
        if (action is not ("I" or "U")) return BadRequest(new { success = false, message = "Action must be I or U." });
        if (action == "U" && request.JobLevelId.GetValueOrDefault() <= 0) return BadRequest(new { success = false, message = "A valid Job Level is required for update." });
        if (string.IsNullOrWhiteSpace(request.JobLevelCode)) return BadRequest(new { success = false, message = "Job level code is required." });
        if (request.JobLevelCode.Trim().Length > 20) return BadRequest(new { success = false, message = "Job level code cannot exceed 20 characters." });
        if (string.IsNullOrWhiteSpace(request.JobLevelName)) return BadRequest(new { success = false, message = "Job level name is required." });
        if (request.JobLevelName.Trim().Length > 100) return BadRequest(new { success = false, message = "Job level name cannot exceed 100 characters." });
        if ((request.Description?.Trim().Length ?? 0) > 500) return BadRequest(new { success = false, message = "Description cannot exceed 500 characters." });
        if (request.RankOrder <= 0) return BadRequest(new { success = false, message = "Rank order must be greater than zero." });
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var userId))
            return Unauthorized(new { success = false, message = "Authentication required." });

        try
        {
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@JobLevelID", SqlDbType.Int) { Value = request.JobLevelId.HasValue ? request.JobLevelId.Value : DBNull.Value },
                new SqlParameter("@JobLevelCode", SqlDbType.NVarChar, 20) { Value = request.JobLevelCode.Trim().ToUpperInvariant() },
                new SqlParameter("@JobLevelName", SqlDbType.NVarChar, 100) { Value = request.JobLevelName.Trim() },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500) { Value = string.IsNullOrWhiteSpace(request.Description) ? DBNull.Value : request.Description.Trim() },
                new SqlParameter("@RankOrder", SqlDbType.Int) { Value = request.RankOrder },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = HttpContext.Connection.RemoteIpAddress?.ToString() ?? (object)DBNull.Value }
            };
            var dt = _dba.GetData("[dbo].[InsertOrUpdateJobLevel]", parameters);
            var data = APIHelper.ConvertAnonymousType(dt).FirstOrDefault();
            var message = action == "I" ? "Job level created successfully." : "Job level updated successfully.";
            return Ok(new { success = true, message, data });
        }
        catch (Exception ex)
        {
            return SanitizedError(ex, "InsertOrUpdateJobLevel");
        }
    }

    [HttpPost("UpdateJobLevelStatus")]
    // Updates data through update job level status and keeps the state consistent.
    public IActionResult UpdateJobLevelStatus([FromBody] UpdateJobLevelStatusRequest request)
    {
        var authError = Authorize(new[] { ManagementAccessId }, "manage job levels");
        if (authError != null) return authError;
        if (request == null || request.JobLevelId <= 0) return BadRequest(new { success = false, message = "A valid Job Level is required." });
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var userId))
            return Unauthorized(new { success = false, message = "Authentication required." });

        try
        {
            var parameters = new[]
            {
                new SqlParameter("@JobLevelID", SqlDbType.Int) { Value = request.JobLevelId },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = HttpContext.Connection.RemoteIpAddress?.ToString() ?? (object)DBNull.Value }
            };
            var dt = _dba.GetData("[dbo].[UpdateJobLevelStatus]", parameters);
            return Ok(new
            {
                success = true,
                message = request.IsActive ? "Job level activated successfully." : "Job level deactivated successfully.",
                data = APIHelper.ConvertAnonymousType(dt).FirstOrDefault()
            });
        }
        catch (Exception ex)
        {
            return SanitizedError(ex, "UpdateJobLevelStatus");
        }
    }

    // Performs authorize for this feature.
    private IActionResult? Authorize(int[] accessIds, string operation)
    {
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required." });
        if (!_apiHelper.AccessValidate(accessIds, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(403, new { success = false, message = $"Access denied. You do not have permission to {operation}." });
        return null;
    }

    // Performs sanitized error for this feature.
    private IActionResult SanitizedError(Exception ex, string context)
    {
        var (statusCode, result) = APIHelper.SanitizeException(ex, null, context);
        return StatusCode(statusCode, result);
    }
}
