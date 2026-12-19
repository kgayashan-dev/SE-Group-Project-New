using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Session;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles admin API requests, validation, and responses.
public class AdminController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ISessionManagerService _sessionManager;

    public AdminController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ISessionManagerService sessionManager)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _sessionManager = sessionManager;
    }

    /// <summary>
    /// POST Admin/InsertOrUpdate_User
    /// Inserts or updates user records in dbo.GP_Users.
    /// Passwords are automatically hashed with Argon2 (Type 3).
    /// </summary>
    [HttpPost("InsertOrUpdate_User")]
    public async Task<IActionResult> InsertOrUpdate_User([FromBody] InsertOrUpdateUserRequest request)
    {
        var accessList = new[] { 1002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (string.IsNullOrWhiteSpace(request.Action))
                return BadRequest(new { message = "Action ('I' for Insert, 'U' for Update) is required." });

            if (string.IsNullOrWhiteSpace(request.UserName))
                return BadRequest(new { message = "UserName is required." });

            if (request.Action.ToUpper() == "U" && string.IsNullOrWhiteSpace(request.LoginID))
                return BadRequest(new { message = "LoginID is required for update operation." });

            if (request.Action.ToUpper() == "I" && string.IsNullOrWhiteSpace(request.Password))
                return BadRequest(new { message = "Password is required for insert operation." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });

            if (!APIHelper.ValidateRecentAuthentication(_httpContextAccessor.HttpContext ?? HttpContext, 15, out var reauthErr))
                return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });

            // Hash password with Argon2 (Type 3) if provided
            object passwordValue = DBNull.Value;
            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                passwordValue = CryptoHelper.PasswordHash(request.Password.Trim(), 3);
            }

            var sp = "[dbo].[InsertOrUpdate_User]";

            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = request.Action.ToUpper() },
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50)
                    { Value = (object?)request.LoginID ?? DBNull.Value },
                new SqlParameter("@UserName", SqlDbType.NVarChar, 100) { Value = request.UserName.Trim() },
                new SqlParameter("@FullName", SqlDbType.NVarChar, 200)
                    { Value = (object?)request.FullName?.Trim() ?? DBNull.Value },
                new SqlParameter("@UserTitle", SqlDbType.Int)
                    { Value = (object?)request.UserTitle ?? DBNull.Value },
                new SqlParameter("@NIC", SqlDbType.VarChar, 15)
                    { Value = (object?)request.NIC?.Trim() ?? DBNull.Value },
                new SqlParameter("@ContactNumber", SqlDbType.NVarChar, 20)
                    { Value = (object?)request.ContactNumber?.Trim() ?? DBNull.Value },
                new SqlParameter("@Email", SqlDbType.NVarChar, 200)
                    { Value = (object?)request.Email?.Trim() ?? DBNull.Value },
                new SqlParameter("@Password", SqlDbType.NVarChar, 500) { Value = passwordValue },
                new SqlParameter("@IsLockedOut", SqlDbType.Bit) { Value = request.IsLockedOut },
                new SqlParameter("@IsLockedPermanently", SqlDbType.Bit)
                    { Value = (object?)request.IsLockedPermanently ?? DBNull.Value },
                new SqlParameter("@PermanentlyLockedDate", SqlDbType.DateTime)
                    { Value = (object?)request.PermanentlyLockedDate ?? DBNull.Value },
                new SqlParameter("@LastPasswordChangedDate", SqlDbType.DateTime)
                    { Value = (object?)request.LastPasswordChangedDate ?? DBNull.Value },
                new SqlParameter("@IsPwdChanged", SqlDbType.SmallInt) { Value = request.IsPwdChanged },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            string? savedLoginId = request.LoginID;
            if (dt != null && dt.Rows.Count > 0 && dt.Columns.Contains("LoginID") && dt.Rows[0]["LoginID"] != DBNull.Value)
            {
                savedLoginId = dt.Rows[0]["LoginID"].ToString();
            }

            if (!string.IsNullOrWhiteSpace(request.LoginID))
            {
                var isEditingSelf = string.Equals(request.LoginID.Trim(), sessionUserId, StringComparison.OrdinalIgnoreCase);
                var isSecuritySensitiveUpdate = !string.IsNullOrWhiteSpace(request.Password)
                    || request.IsLockedOut
                    || request.IsLockedPermanently == true;

                if (!isEditingSelf || isSecuritySensitiveUpdate)
                {
                    await _sessionManager.RevokeAllSessionsForUserAsync(request.LoginID.Trim(), sessionUserId, "AdminUserUpdate", rotateSecurityStamp: true);
                }
            }

            return Ok(new { message = "User saved successfully", loginID = savedLoginId, userName = request.UserName.Trim() });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// GET Admin/getUserTitleList
    /// Returns list of titles from ClientTitle table.
    /// </summary>
    [HttpGet("getUserTitleList")]
    public IActionResult GetUserTitleList()
    {
        var accessList = new[] { 1001, 1002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[getUserTitleList]";
            var dt = _dba.GetData(sp);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/getUserList
    /// Retrieves list of users from dbo.GP_Users with optional filtering.
    /// </summary>
    [HttpPost("getUserList")]
    public IActionResult GetUserList([FromBody] GetUserListRequest? request)
    {
        var accessList = new[] { 1001, 1002, 1003, 1005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[getUserList]";
            var parameters = new[]
            {
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request?.LoginID) ? DBNull.Value : (object)request.LoginID },
                new SqlParameter("@UserName", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(request?.UserName) ? DBNull.Value : (object)request.UserName },
                new SqlParameter("@IsLockedOut", SqlDbType.Bit)
                    { Value = request?.IsLockedOut.HasValue == true ? (object)request.IsLockedOut.Value : DBNull.Value },
                new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 150)
                    { Value = string.IsNullOrWhiteSpace(request?.SearchTerm) ? DBNull.Value : (object)request.SearchTerm.Trim() },
                new SqlParameter("@PageNumber", SqlDbType.Int)
                    { Value = request?.PageNumber.HasValue == true ? (object)request.PageNumber.Value : DBNull.Value },
                new SqlParameter("@PageSize", SqlDbType.Int)
                    { Value = request?.PageSize.HasValue == true ? (object)request.PageSize.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var items = APIHelper.ConvertAnonymousType(dt);

            if (request?.PageNumber.HasValue == true && request?.PageSize.HasValue == true)
            {
                int totalCount = 0;
                if (dt != null && dt.Rows.Count > 0 && dt.Columns.Contains("TotalCount") && dt.Rows[0]["TotalCount"] != DBNull.Value)
                {
                    totalCount = Convert.ToInt32(dt.Rows[0]["TotalCount"]);
                }
                return Ok(new
                {
                    items,
                    totalCount,
                    pageNumber = request.PageNumber.Value,
                    pageSize = request.PageSize.Value
                });
            }

            return Ok(items);
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/InsertOrUpdatateUserRoles
    /// Creates or updates a user role in GP_UserRoles.
    /// </summary>
    [HttpPost("InsertOrUpdateUserRoles")]
    public async Task<IActionResult> InsertOrUpdateUserRoles([FromBody] InsertOrUpdateUserRolesRequest request)
    {
        var accessList = new[] { 1008 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (string.IsNullOrWhiteSpace(request.Action))
                return BadRequest(new { message = "Action ('I' for Insert, 'U' for Update) is required." });

            if (string.IsNullOrWhiteSpace(request.RoleName))
                return BadRequest(new { message = "RoleName is required." });

            if (request.Action.ToUpper() == "U" && (!request.RoleID.HasValue || request.RoleID.Value <= 0))
                return BadRequest(new { message = "Valid RoleID is required for update." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });

            var sp = "[dbo].[InsertOrUpdatateUserRoles]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = request.Action.ToUpper() },
                new SqlParameter("@RoleID", SqlDbType.Int)
                    { Value = request.RoleID.HasValue ? (object)request.RoleID.Value : DBNull.Value },
                new SqlParameter("@RoleName", SqlDbType.NVarChar, 200) { Value = request.RoleName.Trim() },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500)
                    { Value = (object?)request.Description?.Trim() ?? DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Int) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 100) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            await _dba.ExecuteCommandAsync(sp, parameters);
            return Ok(new { message = "User role saved successfully" });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/GetUserRoles
    /// Retrieves user roles list with user count and permission count.
    /// </summary>
    [HttpPost("GetUserRoles")]
    public IActionResult GetUserRoles([FromBody] GetUserRolesRequest? request)
    {
        var accessList = new[] { 1001, 1004, 1005, 1008 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[getUserRoles]";
            var parameters = new[]
            {
                new SqlParameter("@RoleID", SqlDbType.Int)
                    { Value = request?.RoleID.HasValue == true ? (object)request.RoleID.Value : DBNull.Value },
                new SqlParameter("@RoleName", SqlDbType.NVarChar, 200)
                    { Value = string.IsNullOrWhiteSpace(request?.RoleName) ? DBNull.Value : (object)request.RoleName.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Int)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);


            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/InsertOrUpdateRoleWiseUsers
    /// Assigns or updates a user's role mapping in GP_RoleWiseUsers.
    /// </summary>
    [HttpPost("InsertOrUpdateRoleWiseUsers")]
    public async Task<IActionResult> InsertOrUpdateRoleWiseUsers([FromBody] InsertOrUpdateRoleWiseUsersRequest request)
    {
        var accessList = new[] { 1005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.RoleID <= 0)
                return BadRequest(new { message = "Valid RoleID is required." });

            if (string.IsNullOrWhiteSpace(request.UserID))
                return BadRequest(new { message = "UserID (LoginID) is required." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });

            if (!APIHelper.ValidateRecentAuthentication(_httpContextAccessor.HttpContext ?? HttpContext, 15, out var reauthErr))
                return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });

            var sp = "[dbo].[InsertOrUpdateRoleWiseUsers]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = string.IsNullOrWhiteSpace(request.Action) ? "I" : request.Action.ToUpper() },
                new SqlParameter("@RoleID", SqlDbType.Int) { Value = request.RoleID },
                new SqlParameter("@UserID", SqlDbType.NVarChar, 50) { Value = request.UserID.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Int) { Value = request.IsActive },
                new SqlParameter("@AddedBy", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 100) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            await _dba.ExecuteCommandAsync(sp, parameters);

            // Revoke active sessions for target user so old role permissions are immediately invalidated
            await _sessionManager.RevokeAllSessionsForUserAsync(request.UserID.Trim(), sessionUserId, "RoleAssignmentChange", rotateSecurityStamp: true);

            return Ok(new { message = "User role assignment saved successfully" });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/GetRoleWiseUsers
    /// Retrieves user-to-role mappings.
    /// </summary>
    [HttpPost("GetRoleWiseUsers")]
    public IActionResult GetRoleWiseUsers([FromBody] GetRoleWiseUsersRequest? request)
    {
        var accessList = new[] { 1001, 1005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[getRoleWiseUsers]";
            var parameters = new[]
            {
                new SqlParameter("@RoleID", SqlDbType.Int)
                    { Value = request?.RoleID.HasValue == true ? (object)request.RoleID.Value : DBNull.Value },
                new SqlParameter("@UserID", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request?.UserID) ? DBNull.Value : (object)request.UserID.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Int)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/GrantOrRevokeRoleWiseMenuAccess
    /// Grants or revokes a menu/function permission for a role.
    /// </summary>
    [HttpPost("GrantOrRevokeRoleWiseMenuAccess")]
    public async Task<IActionResult> GrantOrRevokeRoleWiseMenuAccess([FromBody] GrantOrRevokeRoleWiseMenuAccessRequest request)
    {
        var accessList = new[] { 1004 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.RoleID <= 0)
                return BadRequest(new { message = "Valid RoleID is required." });

            if (request.MenuID <= 0)
                return BadRequest(new { message = "Valid MenuID is required." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });

            if (!APIHelper.ValidateRecentAuthentication(_httpContextAccessor.HttpContext ?? HttpContext, 15, out var reauthErr))
                return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });

            var sp = "[dbo].[GrantOrRevokeRoleWiseMenuAccess]";
            var parameters = new[]
            {
                new SqlParameter("@RoleID", SqlDbType.Int) { Value = request.RoleID },
                new SqlParameter("@MenuID", SqlDbType.Int) { Value = request.MenuID },
                new SqlParameter("@IsActive", SqlDbType.Int) { Value = request.IsActive },
                new SqlParameter("@UserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 100) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            await _dba.ExecuteCommandAsync(sp, parameters);
            return Ok(new { message = "Role menu access updated successfully" });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/GetRoleWiseMenuAccess
    /// Retrieves role-to-menu permissions matrix.
    /// </summary>
    [HttpPost("GetRoleWiseMenuAccess")]
    public IActionResult GetRoleWiseMenuAccess([FromBody] GetRoleWiseMenuAccessRequest? request)
    {
        var accessList = new[] { 1001, 1004 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[getRoleWiseMenuAccess]";
            var parameters = new[]
            {
                new SqlParameter("@RoleID", SqlDbType.Int)
                    { Value = request?.RoleID.HasValue == true ? (object)request.RoleID.Value : DBNull.Value },
                new SqlParameter("@MenuID", SqlDbType.Int)
                    { Value = request?.MenuID.HasValue == true ? (object)request.MenuID.Value : DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Int)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/InsertOrDeleteUserSpecificAccess
    /// Grants ('I') or Revokes ('D') user-specific override access.
    /// </summary>
    [HttpPost("InsertOrDeleteUserSpecificAccess")]
    public async Task<IActionResult> InsertOrDeleteUserSpecificAccess([FromBody] InsertOrDeleteUserSpecificAccessRequest request)
    {
        var accessList = new[] { 1003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (string.IsNullOrWhiteSpace(request.Action))
                return BadRequest(new { message = "Action ('I', 'D', or 'R') is required." });

            var actionUpper = request.Action.Trim().ToUpper();
            if (actionUpper != "I" && actionUpper != "D" && actionUpper != "R")
                return BadRequest(new { message = "Invalid action. Use 'I' (Grant), 'D' (Revoke), or 'R' (Reset to default)." });

            if (string.IsNullOrWhiteSpace(request.LoginID))
                return BadRequest(new { message = "LoginID is required." });

            if (request.AccessID <= 0)
                return BadRequest(new { message = "Valid AccessID is required." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });

            if (!APIHelper.ValidateRecentAuthentication(_httpContextAccessor.HttpContext ?? HttpContext, 15, out var reauthErr))
                return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });

            var sp = "[dbo].[InsertOrDelete_UserSpecificAccess]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = actionUpper },
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = request.LoginID.Trim() },
                new SqlParameter("@AccessID", SqlDbType.Int) { Value = request.AccessID },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 100) { Value = (object?)ipAddress ?? DBNull.Value }
            };

            await _dba.ExecuteCommandAsync(sp, parameters);

            // Revoke active sessions for target user so permission change takes effect immediately
            await _sessionManager.RevokeAllSessionsForUserAsync(request.LoginID.Trim(), sessionUserId, "UserSpecificAccessChange", rotateSecurityStamp: true);

            return Ok(new { message = "User specific access updated successfully" });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/GetUserSpecificAccess
    /// Retrieves user-specific access overrides.
    /// </summary>
    [HttpPost("GetUserSpecificAccess")]
    public IActionResult GetUserSpecificAccess([FromBody] GetUserSpecificAccessRequest? request)
    {
        var accessList = new[] { 1001, 1003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[getUserSpecificAccess]";
            var parameters = new[]
            {
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request?.LoginID) ? DBNull.Value : (object)request.LoginID.Trim() },
                new SqlParameter("@AccessID", SqlDbType.Int)
                    { Value = request?.AccessID.HasValue == true ? (object)request.AccessID.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// GET Admin/getMenuDetails
    /// Returns full master list of all available system modules and menu access functions.
    /// </summary>
    [HttpGet("getMenuDetails")]
    public IActionResult GetMenuDetails()
    {
        var accessList = new[] { 1001, 1003, 1004 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[getMenuDetails]";
            var dt = _dba.GetData(sp);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }

    /// <summary>
    /// POST Admin/AccessValidate
    /// Validates whether a user has permission to access a set of AccessIDs.
    /// Supports LoginID, AccessID, AccessList, or comma-separated AccessIDList.
    /// </summary>
    [HttpPost("AccessValidate")]
    public IActionResult AccessValidate([FromBody] AccessValidateRequest request)
    {
        try
        {
            if (request == null)
                return BadRequest(new { message = "Request is required." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });

            var loginId = !string.IsNullOrWhiteSpace(request.LoginID) ? request.LoginID : sessionUserId;

            if (string.IsNullOrWhiteSpace(loginId))
                return BadRequest(new { message = "User session or LoginID is required for access validation." });

            List<int> ids = new();
            if (request.AccessID.HasValue) ids.Add(request.AccessID.Value);
            if (request.AccessList != null) ids.AddRange(request.AccessList);
            if (!string.IsNullOrWhiteSpace(request.AccessIDList))
            {
                foreach (var part in request.AccessIDList.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(part.Trim(), out var parsedId))
                        ids.Add(parsedId);
                }
            }

            if (ids.Count == 0)
                return BadRequest(new { message = "AccessID or AccessIDList is required." });

            var accessIdString = string.Join(",", ids.Distinct());

            var sp = "[dbo].[AccessValidate]";
            var parameters = new[]
            {
                new SqlParameter("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId.Trim() },
                new SqlParameter("@AccessIDList", SqlDbType.NVarChar, -1) { Value = accessIdString }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the admin request." });
        }
    }
}

