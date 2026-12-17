using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles employee API requests, validation, and responses.
public class EmployeeController : ControllerBase
{
    private static readonly HashSet<string> AllowedDocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".png"
    };

    private static readonly HashSet<string> AllowedDocumentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "NIC", "BANK_BOOK", "CONTRACT", "CERTIFICATE", "OTHER"
    };

    private const long MaxDocumentSizeBytes = 5 * 1024 * 1024;
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly string _employeeDocumentRoot;

    public EmployeeController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        IWebHostEnvironment? environment = null)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _employeeDocumentRoot = Path.Combine(
            environment?.ContentRootPath ?? AppContext.BaseDirectory,
            "App_Data",
            "EmployeeDocuments");
    }

    // Checks whether the current user can manage employee documents using Employee Management access 4001.
    private bool CanManageEmployeeDocuments() =>
        _apiHelper.AccessValidate(new[] { 4001 }, _httpContextAccessor.HttpContext ?? HttpContext);

    // Verifies that an uploaded file's binary header matches its PDF, JPEG, or PNG extension.
    private static bool HasValidFileSignature(string extension, byte[] header, int bytesRead)
    {
        if (bytesRead < 4) return false;

        return extension.ToLowerInvariant() switch
        {
            ".pdf" => header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46,
            ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            _ => false
        };
    }

    // Converts a validated extension into the content type returned during preview or download.
    private static string GetDocumentContentType(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        _ => "application/octet-stream"
    };

    /// <summary>
    /// GET Admin/GetAvailableUsersForEmployee
    /// Returns active users from GP_Users who do not yet have an employee profile.
    /// AccessID: 4001 (Human Resources - Employee Directory)
    /// </summary>
    [HttpGet("GetAvailableUsersForEmployee")]
    public IActionResult GetAvailableUsersForEmployee()
    {
        var accessList = new[] { 4001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Employee Registration." });try
        {
            var sp = "[dbo].[GetAvailableUsersForEmployee]";
            var dt = _dba.GetData(sp, Array.Empty<SqlParameter>());
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "GetAvailableUsersForEmployee");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/InsertOrUpdateEmployee
    /// Inserts (@Action = 'I') or updates (@Action = 'U') an employee profile in dbo.GP_Employees.
    /// AccessID: 4001 (Human Resources - Employee Directory)
    /// </summary>
    [HttpPost("InsertOrUpdateEmployee")]
    public IActionResult InsertOrUpdateEmployee([FromBody] InsertOrUpdateEmployeeRequest request)
    {
        var accessList = new[] { 4001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Employee Registration." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (action == "U" && (!request.EmployeeId.HasValue || request.EmployeeId.Value < 0))
                return BadRequest(new { message = "Valid EmployeeID is required for update." });

            var trimmedNumber = string.IsNullOrWhiteSpace(request.EmployeeNumber)
                ? null
                : request.EmployeeNumber.Trim().ToUpperInvariant();
            if (action == "U" && string.IsNullOrWhiteSpace(trimmedNumber))
                return BadRequest(new { message = "Employee number is required for update." });
            if (trimmedNumber != null && trimmedNumber.Length > 50)
                return BadRequest(new { message = "Employee number cannot exceed 50 characters." });

            string? trimmedEpf = string.IsNullOrWhiteSpace(request.EpfNumber)
                ? null
                : request.EpfNumber.Trim().ToUpperInvariant();
            if (trimmedEpf != null && (trimmedEpf.Length < 2 || trimmedEpf.Length > 30 || !System.Text.RegularExpressions.Regex.IsMatch(trimmedEpf, "^[A-Z0-9/-]+$")))
                return BadRequest(new { message = "EPF Number must be 2 to 30 alphanumeric characters (letters, numbers, hyphen, or slash)." });

            if (string.IsNullOrWhiteSpace(request.FirstName))
                return BadRequest(new { message = "First name is required." });

            var trimmedFirstName = request.FirstName.Trim();
            if (trimmedFirstName.Length > 150)
                return BadRequest(new { message = "First name cannot exceed 150 characters." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var actingUser))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            DateTime? parsedDob = null;
            if (!string.IsNullOrWhiteSpace(request.DateOfBirth) && DateTime.TryParse(request.DateOfBirth, out var dob))
                parsedDob = dob;

            DateTime? parsedHireDate = null;
            if (!string.IsNullOrWhiteSpace(request.HireDate) && DateTime.TryParse(request.HireDate, out var hd))
                parsedHireDate = hd;

            var sp = "[dbo].[InsertOrUpdateEmployee]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = action == "U" ? (object)request.EmployeeId!.Value : DBNull.Value },
                new SqlParameter("@EmployeeNumber", SqlDbType.NVarChar, 50) { Value = (object?)trimmedNumber ?? DBNull.Value },
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50)
                    { Value = !string.IsNullOrWhiteSpace(request.LoginId) ? (object)request.LoginId.Trim() : DBNull.Value },
                new SqlParameter("@FirstName", SqlDbType.NVarChar, 150) { Value = trimmedFirstName },
                new SqlParameter("@LastName", SqlDbType.NVarChar, 150)
                    { Value = !string.IsNullOrWhiteSpace(request.LastName) ? (object)request.LastName.Trim() : DBNull.Value },
                new SqlParameter("@DisplayName", SqlDbType.NVarChar, 300)
                    { Value = !string.IsNullOrWhiteSpace(request.DisplayName) ? (object)request.DisplayName.Trim() : DBNull.Value },
                new SqlParameter("@NIC", SqlDbType.NVarChar, 20)
                    { Value = !string.IsNullOrWhiteSpace(request.Nic) ? (object)request.Nic.Trim() : DBNull.Value },
                new SqlParameter("@DateOfBirth", SqlDbType.Date)
                    { Value = parsedDob.HasValue ? (object)parsedDob.Value : DBNull.Value },
                new SqlParameter("@Gender", SqlDbType.NVarChar, 30)
                    { Value = !string.IsNullOrWhiteSpace(request.Gender) ? (object)request.Gender.Trim() : DBNull.Value },
                new SqlParameter("@Email", SqlDbType.NVarChar, 256)
                    { Value = !string.IsNullOrWhiteSpace(request.Email) ? (object)request.Email.Trim() : DBNull.Value },
                new SqlParameter("@ContactNumber", SqlDbType.NVarChar, 20)
                    { Value = !string.IsNullOrWhiteSpace(request.ContactNumber) ? (object)request.ContactNumber.Trim() : DBNull.Value },
                new SqlParameter("@Address", SqlDbType.NVarChar, 500)
                    { Value = !string.IsNullOrWhiteSpace(request.Address) ? (object)request.Address.Trim() : DBNull.Value },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = request.DepartmentId.HasValue && request.DepartmentId.Value > 0 ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@DesignationID", SqlDbType.Int)
                    { Value = request.DesignationId.HasValue && request.DesignationId.Value > 0 ? (object)request.DesignationId.Value : DBNull.Value },
                new SqlParameter("@ManagerEmployeeID", SqlDbType.Int)
                    { Value = request.ManagerEmployeeId.HasValue && request.ManagerEmployeeId.Value > 0 ? (object)request.ManagerEmployeeId.Value : DBNull.Value },
                new SqlParameter("@EmploymentType", SqlDbType.NVarChar, 50)
                    { Value = !string.IsNullOrWhiteSpace(request.EmploymentType) ? (object)request.EmploymentType.Trim() : DBNull.Value },
                new SqlParameter("@HireDate", SqlDbType.Date)
                    { Value = parsedHireDate.HasValue ? (object)parsedHireDate.Value : DBNull.Value },
                new SqlParameter("@EmploymentStatus", SqlDbType.NVarChar, 50)
                    { Value = !string.IsNullOrWhiteSpace(request.EmploymentStatus) ? (object)request.EmploymentStatus.Trim() : (object)"Active" },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request.IsActive ?? true },
                new SqlParameter("@EPFNumber", SqlDbType.NVarChar, 50)
                    { Value = (object?)trimmedEpf ?? DBNull.Value },
                new SqlParameter("@ETFNumber", SqlDbType.NVarChar, 50)
                    { Value = !string.IsNullOrWhiteSpace(request.EtfNumber) ? (object)request.EtfNumber.Trim() : DBNull.Value },
                new SqlParameter("@IsEpfApplicable", SqlDbType.Bit)
                    { Value = request.IsEpfApplicable ?? true },
                new SqlParameter("@IsEtfApplicable", SqlDbType.Bit)
                    { Value = request.IsEtfApplicable ?? true },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100)
                    { Value = actingUser },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);

            // If a new active employee was created, automatically initialize leave balances for the current year
            if (action == "I" && (request.IsActive ?? true) && dt.Rows.Count > 0 && dt.Columns.Contains("EmployeeID") && dt.Rows[0]["EmployeeID"] != DBNull.Value)
            {
                var newEmpId = Convert.ToInt32(dt.Rows[0]["EmployeeID"]);
                try
                {
                    var initSp = "[dbo].[ReconcileMissingEmployeeLeaveBalances]";
                    var initParams = new[]
                    {
                        new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = DateTime.Now.Year },
                        new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = newEmpId },
                        new SqlParameter("@DryRun", SqlDbType.Bit) { Value = false },
                        new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = actingUser },
                        new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value }
                    };
                    _dba.GetData(initSp, initParams);
                }
                catch
                {
                    // Non-blocking: leave balances can also be initialized via HR reconciliation
                }
            }

            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "InsertOrUpdateEmployee");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/GetEmployeeList
    /// Retrieves employee list with filters.
    /// AccessID: 4001 (Human Resources - Employee Directory)
    /// </summary>
    [HttpPost("GetEmployeeList")]
    public IActionResult GetEmployeeList([FromBody] GetEmployeeListRequest? request)
    {
        var accessList = new[] { 4001, 1001, 4002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[GetEmployeeList]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = request?.DepartmentId.HasValue == true && request.DepartmentId.Value >= 0 ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@DesignationID", SqlDbType.Int)
                    { Value = request?.DesignationId.HasValue == true && request.DesignationId.Value >= 0 ? (object)request.DesignationId.Value : DBNull.Value },
                new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 100)
                    { Value = !string.IsNullOrWhiteSpace(request?.SearchTerm) ? (object)request.SearchTerm.Trim() : DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "InsertOrUpdateEmployee");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetEmployeeById/{employeeId}
    /// Retrieves a single employee by ID.
    /// AccessID: 4001 (Human Resources - Employee Directory)
    /// </summary>
    [HttpGet("GetEmployeeById/{employeeId:int}")]
    public IActionResult GetEmployeeById(int employeeId)
    {
        var accessList = new[] { 4001, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });if (employeeId <= 0)
            return BadRequest(new { message = "Invalid EmployeeID." });

        try
        {
            var sp = "[dbo].[GetEmployeeById]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt == null || dt.Rows.Count == 0)
                return NotFound(new { message = "Employee profile not found." });

            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "InsertOrUpdateEmployee");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/UpdateEmployeeStatus
    /// Soft activates or deactivates an employee profile.
    /// AccessID: 4001 (Human Resources - Employee Directory)
    /// </summary>
    [HttpPost("UpdateEmployeeStatus")]
    public IActionResult UpdateEmployeeStatus([FromBody] UpdateEmployeeStatusRequest request)
    {
        var accessList = new[] { 4001 };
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

            var sp = "[dbo].[UpdateEmployeeStatus]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = request.EmployeeId },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = actingUser },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);

            // If employee was reactivated, automatically reconcile/initialize leave balances for the current year
            if (request.IsActive)
            {
                try
                {
                    var initSp = "[dbo].[ReconcileMissingEmployeeLeaveBalances]";
                    var initParams = new[]
                    {
                        new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = DateTime.Now.Year },
                        new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = request.EmployeeId },
                        new SqlParameter("@DryRun", SqlDbType.Bit) { Value = false },
                        new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = actingUser },
                        new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value }
                    };
                    _dba.GetData(initSp, initParams);
                }
                catch
                {
                    // Non-blocking
                }
            }

            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "InsertOrUpdateEmployee");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetDesignationLookup
    /// Helper endpoint to populate designations dropdown.
    /// AccessID: 4001, 4002, 1001
    /// </summary>
    [HttpGet("GetDesignationLookup")]
    [HttpPost("GetDesignationLookup")]
    public IActionResult GetDesignationLookup([FromQuery] int? departmentId = null)
    {
        var accessList = new[] { 4001, 4002, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[GetDesignationLookup]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = departmentId.HasValue && departmentId.Value >= 0 ? (object)departmentId.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "InsertOrUpdateEmployee");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Employee/GetActiveManagerLookup
    /// Helper endpoint to populate reporting managers and department heads dropdown.
    /// AccessID: 4001, 1001, 1002, 4002
    /// </summary>
    [HttpGet("GetActiveManagerLookup")]
    [HttpPost("GetActiveManagerLookup")]
    public IActionResult GetActiveManagerLookup([FromQuery] bool? isActive = true)
    {
        var accessList = new[] { 4001, 1001, 1002, 4002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[GetEmployeeLookup]";
            var parameters = new[]
            {
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = isActive.HasValue ? (object)isActive.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "InsertOrUpdateEmployee");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET api/Employee/lookup?search=...&pageNumber=1&pageSize=20&activeOnly=true
    /// Canonical server-side search and paginated lookup for employee selection.
    /// Accessible by authenticated modules requiring employee lookup (HR, Payroll, Leave, Attendance, Admin).
    /// </summary>
    [HttpGet("lookup")]
    public IActionResult SearchEmployeeLookup(
        [FromQuery] string? search = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool activeOnly = true,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? excludeEmployeeId = null)
    {
        var httpContext = _httpContextAccessor.HttpContext ?? HttpContext;

        // Modules that legitimately require employee lookup across HR, Leave, Attendance, Payroll, and Admin
        var accessList = new[]
        {
            1001, // Dashboard
            1002, // User Management
            1003, // User Access Overrides
            1005, // Assign Roles
            4001, // Employee Management
            4002, // Department Management
            5002, // Leave Approvals
            5006, // Manager Leave Approvals
            5007, // HR Leave Approvals
            5003, // Leave Balances
            6001, // Daily Attendance
            6002, // Biometric Logs
            6003, // Shift Assignments
            6005, // Attendance Correction Approvals
            6006, // Attendance Correction HR Approvals
            7001, // Payroll Processing
            7002, // Salary Slips
            7005  // Employee Salary Configuration
        };

        if (!_apiHelper.AccessValidate(accessList, httpContext))
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to search employees." });

        // Safe inactive filtering: activeOnly=true is the default.
        // Inactive records are only returned if caller explicitly requests activeOnly=false AND possesses HR/Admin/Salary management access.
        bool effectiveActiveOnly = true;
        if (!activeOnly)
        {
            var managementAccess = new[] { 1002, 4001, 7001, 7005 };
            if (_apiHelper.AccessValidate(managementAccess, httpContext))
            {
                effectiveActiveOnly = false;
            }
        }

        try
        {
            var result = EmployeeLookupHelper.ExecuteEmployeeLookup(
                _dba,
                search,
                pageNumber,
                pageSize,
                effectiveActiveOnly,
                departmentId is > 0 ? departmentId : null,
                excludeEmployeeId is > 0 ? excludeEmployeeId : null);

            return Ok(new
            {
                success = true,
                message = "Employees retrieved successfully.",
                data = result
            });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "SearchEmployeeLookup");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// Returns active document counts for employees in one query.
    /// AccessID: 4001 (Employee Management).
    /// </summary>
    [HttpGet("document-counts")]
    public IActionResult GetEmployeeDocumentCounts()
    {
        if (!CanManageEmployeeDocuments())
            return StatusCode(403, new { success = false, message = "Access denied. Employee Management permission is required." });

        try
        {
            const string query = """
                SELECT EmployeeID, COUNT_BIG(*) AS DocumentCount
                FROM dbo.GP_EmployeeDocuments
                WHERE IsActive = 1
                GROUP BY EmployeeID;
                """;

            var dt = _dba.GetDataByQuery(query);
            return Ok(new { success = true, data = APIHelper.ConvertAnonymousType(dt) });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "GetEmployeeDocumentCounts");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// Lists active documents attached to an employee profile.
    /// AccessID: 4001 (Employee Management).
    /// </summary>
    [HttpGet("{employeeId:int}/documents")]
    public IActionResult GetEmployeeDocuments(int employeeId)
    {
        if (!CanManageEmployeeDocuments())
            return StatusCode(403, new { success = false, message = "Access denied. Employee Management permission is required." });

        if (employeeId <= 0)
            return BadRequest(new { success = false, message = "A valid employee ID is required." });

        try
        {
            const string query = """
                SELECT
                    EmployeeDocumentID,
                    EmployeeID,
                    DocumentType,
                    OriginalFileName,
                    ContentType,
                    FileSize,
                    Notes,
                    UploadedBy,
                    UploadedDate
                FROM dbo.GP_EmployeeDocuments
                WHERE EmployeeID = @EmployeeID AND IsActive = 1
                ORDER BY UploadedDate DESC, EmployeeDocumentID DESC;
                """;

            var dt = _dba.GetDataByQuery(query, new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId }
            });

            return Ok(new { success = true, data = APIHelper.ConvertAnonymousType(dt) });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "GetEmployeeDocuments");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// Uploads a PDF/JPG/PNG employee document (maximum 5 MB).
    /// AccessID: 4001 (Employee Management).
    /// </summary>
    [HttpPost("{employeeId:int}/documents")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadEmployeeDocument(
        int employeeId,
        IFormFile? file,
        [FromForm] string? documentType,
        [FromForm] string? notes)
    {
        if (!CanManageEmployeeDocuments())
            return StatusCode(403, new { success = false, message = "Access denied. Employee Management permission is required." });

        if (employeeId <= 0)
            return BadRequest(new { success = false, message = "A valid employee ID is required." });

        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "Select a document to upload." });

        if (file.Length > MaxDocumentSizeBytes)
            return BadRequest(new { success = false, message = "The document exceeds the 5 MB size limit." });

        var normalizedType = documentType?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedType) || !AllowedDocumentTypes.Contains(normalizedType))
            return BadRequest(new { success = false, message = "Document type must be NIC, BANK_BOOK, CONTRACT, CERTIFICATE, or OTHER." });

        if (!string.IsNullOrWhiteSpace(notes) && notes.Trim().Length > 500)
            return BadRequest(new { success = false, message = "Notes cannot exceed 500 characters." });

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedDocumentExtensions.Contains(extension))
            return BadRequest(new { success = false, message = "Only PDF, JPG, JPEG, and PNG documents are allowed." });

        await using (var input = file.OpenReadStream())
        {
            var header = new byte[8];
            var bytesRead = await input.ReadAsync(header.AsMemory(0, header.Length));
            if (!HasValidFileSignature(extension, header, bytesRead))
                return BadRequest(new { success = false, message = "The file content does not match its extension or is corrupted." });
        }

        string? storedPath = null;
        try
        {
            var employeeCheck = _dba.GetDataByQuery(
                "SELECT EmployeeID FROM dbo.GP_Employees WHERE EmployeeID = @EmployeeID;",
                new[] { new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId } });
            if (employeeCheck.Rows.Count == 0)
                return NotFound(new { success = false, message = "Employee profile was not found." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var actingUser))
                return Unauthorized(new { success = false, message = "Authentication is required." });

            var employeeDirectory = Path.Combine(_employeeDocumentRoot, employeeId.ToString());
            Directory.CreateDirectory(employeeDirectory);

            var storedFileName = $"{Guid.NewGuid():N}{extension}";
            storedPath = Path.Combine(employeeDirectory, storedFileName);
            await using (var output = new FileStream(storedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await file.CopyToAsync(output);
            }

            var originalFileName = Path.GetFileName(file.FileName);
            if (originalFileName.Length > 260)
                originalFileName = originalFileName[..260];

            const string insert = """
                INSERT INTO dbo.GP_EmployeeDocuments
                    (EmployeeID, DocumentType, OriginalFileName, StoredFileName, ContentType, FileSize, Notes, UploadedBy)
                OUTPUT
                    inserted.EmployeeDocumentID,
                    inserted.EmployeeID,
                    inserted.DocumentType,
                    inserted.OriginalFileName,
                    inserted.ContentType,
                    inserted.FileSize,
                    inserted.Notes,
                    inserted.UploadedBy,
                    inserted.UploadedDate
                VALUES
                    (@EmployeeID, @DocumentType, @OriginalFileName, @StoredFileName, @ContentType, @FileSize, @Notes, @UploadedBy);
                """;

            var dt = _dba.GetDataByQuery(insert, new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId },
                new SqlParameter("@DocumentType", SqlDbType.NVarChar, 30) { Value = normalizedType },
                new SqlParameter("@OriginalFileName", SqlDbType.NVarChar, 260) { Value = originalFileName },
                new SqlParameter("@StoredFileName", SqlDbType.NVarChar, 100) { Value = storedFileName },
                new SqlParameter("@ContentType", SqlDbType.NVarChar, 100) { Value = GetDocumentContentType(extension) },
                new SqlParameter("@FileSize", SqlDbType.BigInt) { Value = file.Length },
                new SqlParameter("@Notes", SqlDbType.NVarChar, 500) { Value = string.IsNullOrWhiteSpace(notes) ? DBNull.Value : notes.Trim() },
                new SqlParameter("@UploadedBy", SqlDbType.NVarChar, 100) { Value = actingUser }
            });

            return Ok(new
            {
                success = true,
                message = "Employee document uploaded successfully.",
                data = APIHelper.ConvertAnonymousType(dt)
            });
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrWhiteSpace(storedPath) && System.IO.File.Exists(storedPath))
                System.IO.File.Delete(storedPath);

            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "UploadEmployeeDocument");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// Downloads an employee document after validating Employee Management access.
    /// </summary>
    [HttpGet("{employeeId:int}/documents/{documentId:long}/download")]
    public IActionResult DownloadEmployeeDocument(int employeeId, long documentId)
    {
        if (!CanManageEmployeeDocuments())
            return StatusCode(403, new { success = false, message = "Access denied. Employee Management permission is required." });

        if (employeeId <= 0 || documentId <= 0)
            return BadRequest(new { success = false, message = "Valid employee and document IDs are required." });

        try
        {
            const string query = """
                SELECT StoredFileName, OriginalFileName, ContentType
                FROM dbo.GP_EmployeeDocuments
                WHERE EmployeeDocumentID = @DocumentID AND EmployeeID = @EmployeeID AND IsActive = 1;
                """;

            var dt = _dba.GetDataByQuery(query, new[]
            {
                new SqlParameter("@DocumentID", SqlDbType.BigInt) { Value = documentId },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId }
            });

            if (dt.Rows.Count == 0)
                return NotFound(new { success = false, message = "Employee document was not found." });

            var row = dt.Rows[0];
            var storedFileName = Path.GetFileName(Convert.ToString(row["StoredFileName"]) ?? string.Empty);
            var originalFileName = Path.GetFileName(Convert.ToString(row["OriginalFileName"]) ?? "employee-document");
            var contentType = Convert.ToString(row["ContentType"]) ?? "application/octet-stream";
            var filePath = Path.Combine(_employeeDocumentRoot, employeeId.ToString(), storedFileName);

            if (string.IsNullOrWhiteSpace(storedFileName) || !System.IO.File.Exists(filePath))
                return NotFound(new { success = false, message = "The stored document file is unavailable." });

            return File(System.IO.File.ReadAllBytes(filePath), contentType, originalFileName);
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "DownloadEmployeeDocument");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// Archives employee-document metadata. The underlying file is retained for recovery/audit purposes.
    /// </summary>
    [HttpDelete("{employeeId:int}/documents/{documentId:long}")]
    public IActionResult ArchiveEmployeeDocument(int employeeId, long documentId)
    {
        if (!CanManageEmployeeDocuments())
            return StatusCode(403, new { success = false, message = "Access denied. Employee Management permission is required." });

        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var actingUser))
            return Unauthorized(new { success = false, message = "Authentication is required." });

        try
        {
            const string query = """
                UPDATE dbo.GP_EmployeeDocuments
                SET IsActive = 0, ArchivedBy = @ArchivedBy, ArchivedDate = SYSUTCDATETIME()
                OUTPUT inserted.EmployeeDocumentID
                WHERE EmployeeDocumentID = @DocumentID AND EmployeeID = @EmployeeID AND IsActive = 1;
                """;

            var dt = _dba.GetDataByQuery(query, new[]
            {
                new SqlParameter("@DocumentID", SqlDbType.BigInt) { Value = documentId },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId },
                new SqlParameter("@ArchivedBy", SqlDbType.NVarChar, 100) { Value = actingUser }
            });

            if (dt.Rows.Count == 0)
                return NotFound(new { success = false, message = "Employee document was not found." });

            return Ok(new { success = true, message = "Employee document archived successfully." });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "ArchiveEmployeeDocument");
            return StatusCode(statusCode, result);
        }
    }
}
