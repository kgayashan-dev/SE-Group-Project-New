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
// Handles payroll settings API requests, validation, and responses.
public class PayrollSettingsController : ControllerBase
{
    public const int ACCESS_ID_PAYROLL_PROCESSING = 7001;
    public const int ACCESS_ID_PAYROLL_SETTINGS = 7006;

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<PayrollSettingsController> _logger;

    public PayrollSettingsController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<PayrollSettingsController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    // Checks whether the access meets the required conditions.
    private IActionResult? ValidateAccess(out string userId, bool allowPayrollProcessor = false)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId))
        {
            return StatusCode(401, new { success = false, message = "Authentication required. Please log in." });
        }

        var requiredIds = allowPayrollProcessor
            ? new[] { ACCESS_ID_PAYROLL_SETTINGS, ACCESS_ID_PAYROLL_PROCESSING }
            : new[] { ACCESS_ID_PAYROLL_SETTINGS };

        if (!_apiHelper.AccessValidate(requiredIds, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to access Payroll Settings." });
        }

        return null;
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 59300 && ex.Number <= 59399)
        {
            _logger.LogWarning("Business validation rejection in PayrollSettingsController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }
        else
        {
            _logger.LogError(ex, "SQL error in PayrollSettingsController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }

        switch (ex.Number)
        {
            case 59301:
                return BadRequest(new { success = false, message = "Valid positive SettingID is required for update." });
            case 59302:
                return NotFound(new { success = false, message = "Payroll setting record not found." });
            case 59303:
                return BadRequest(new { success = false, message = "SettingCode is required and must be at least 2 characters." });
            case 59304:
                return Conflict(new { success = false, message = "A payroll configuration with this SettingCode already exists." });
            case 59305:
                return BadRequest(new { success = false, message = "StandardDailyHours must be greater than 0 and no more than 24 hours." });
            case 59306:
                return BadRequest(new { success = false, message = "Invalid OvertimeCalculationPolicy. Permitted values: BASIC_HOURLY, GROSS_HOURLY, NONE." });
            case 59307:
                return BadRequest(new { success = false, message = "OvertimeMultiplier must be greater than 0.00 and no more than 10.00 when overtime calculation is enabled." });
            case 59308:
                return BadRequest(new { success = false, message = "OvertimeSalaryComponentID must reference an active EARNING salary component." });
            case 59309:
                return BadRequest(new { success = false, message = "Invalid UnpaidLeaveCalculationPolicy. Permitted values: BASIC_SCHEDULED_DAYS, BASIC_CALENDAR_DAYS, NONE." });
            case 59310:
                return BadRequest(new { success = false, message = "UnpaidLeaveSalaryComponentID must reference an active DEDUCTION salary component." });
            case 59311:
                return BadRequest(new { success = false, message = "Invalid MissingAttendancePolicy. Permitted values: BLOCK, WARN_FULL_ATTENDANCE, DEDUCT_AS_ABSENT." });
            case 59312:
                return BadRequest(new { success = false, message = "EffectiveTo cannot be earlier than EffectiveFrom." });
            case 59313:
                return BadRequest(new { success = false, message = "SettingName is required and must be at least 2 characters." });
            case 59314:
                return BadRequest(new { success = false, message = "Action must be 'I' (Insert) or 'U' (Update)." });
            case 59320:
                return Conflict(new { success = false, message = "Deactivating this configuration will leave the payroll engine without an active policy. Confirm deactivation explicitly." });
            case 59321:
                return BadRequest(new { success = false, message = ex.Message });
            case 59325:
                return Conflict(new { success = false, message = "Multiple active organizational payroll settings found. Ambiguous configuration state." });
            case 59330:
                return StatusCode(401, new { success = false, message = "User context is required." });
            default:
                return StatusCode(500, new { success = false, message = "An internal database error occurred while processing payroll settings." });
        }
    }

    [HttpGet]
    // Returns the result produced by get payroll settings.
    public IActionResult GetPayrollSettings(
        [FromQuery] string? searchText = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] string? effectiveDate = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 50)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        try
        {
            var sp = "[dbo].[GetPayrollSettingsList]";
            var parameters = new List<SqlParameter>
            {
                new("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : (object)searchText.Trim() },
                new("@IsActive", SqlDbType.Bit)
                    { Value = isActive.HasValue ? (object)isActive.Value : DBNull.Value },
                new("@PageNumber", SqlDbType.Int) { Value = pageNumber < 1 ? 1 : pageNumber },
                new("@PageSize", SqlDbType.Int) { Value = pageSize < 1 ? 50 : (pageSize > 500 ? 500 : pageSize) }
            };

            if (!string.IsNullOrWhiteSpace(effectiveDate) && DateTime.TryParse(effectiveDate.Trim(), out var parsedEffDate))
            {
                parameters.Add(new SqlParameter("@EffectiveDate", SqlDbType.Date) { Value = parsedEffDate.Date });
            }
            else
            {
                parameters.Add(new SqlParameter("@EffectiveDate", SqlDbType.Date) { Value = DBNull.Value });
            }

            var dt = _dba.GetData(sp, parameters.ToArray());
            var list = new List<PayrollSettingsListItem>();
            int totalCount = 0;

            if (dt != null && dt.Rows.Count > 0)
            {
                totalCount = GetInt32OrDefault(dt.Rows[0], "TotalCount");
                var actorMap = APIHelper.ResolveActorDisplayNames(
                    dt.Rows.Cast<DataRow>().SelectMany(r => new[] { GetStringOrNull(r, "CreatedBy"), GetStringOrNull(r, "UpdatedBy") }));
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(MapPayrollSettingsListItem(row, actorMap));
                }
            }

            return Ok(new
            {
                success = true,
                data = new PayrollSettingsListResponse
                {
                    TotalCount = totalCount,
                    Records = list,
                    PageNumber = pageNumber < 1 ? 1 : pageNumber,
                    PageSize = pageSize < 1 ? 50 : (pageSize > 500 ? 500 : pageSize)
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetPayrollSettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollSettingsController.GetPayrollSettings: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An error occurred while retrieving payroll settings." });
        }
    }

    [HttpGet("{settingId:int}")]
    // Returns the result produced by get payroll setting by id.
    public IActionResult GetPayrollSettingById(int settingId)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (settingId <= 0)
            return BadRequest(new { success = false, message = "Valid positive settingId is required." });

        try
        {
            var sp = "[dbo].[GetPayrollSettingsById]";
            var parameters = new[]
            {
                new SqlParameter("@SettingID", SqlDbType.Int) { Value = settingId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt == null || dt.Rows.Count == 0)
                return NotFound(new { success = false, message = "Payroll setting configuration not found." });

            var item = MapPayrollSettingsListItem(dt.Rows[0]);
            return Ok(new { success = true, data = item });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetPayrollSettingById));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollSettingsController.GetPayrollSettingById: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An error occurred while retrieving setting details." });
        }
    }

    [HttpGet("active")]
    // Returns the result produced by get active payroll settings.
    public IActionResult GetActivePayrollSettings()
    {
        var authError = ValidateAccess(out _, allowPayrollProcessor: true);
        if (authError != null) return authError;

        try
        {
            var sp = "[dbo].[GetActivePayrollSettings]";
            var dt = _dba.GetData(sp, Array.Empty<SqlParameter>());

            if (dt == null || dt.Rows.Count == 0)
            {
                return Ok(new
                {
                    success = true,
                    data = (PayrollSettingsListItem?)null,
                    message = "No active organizational payroll settings configured."
                });
            }

            var item = MapPayrollSettingsListItem(dt.Rows[0]);
            return Ok(new { success = true, data = item });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetActivePayrollSettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollSettingsController.GetActivePayrollSettings: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An error occurred while retrieving the active configuration." });
        }
    }

    [HttpGet("readiness")]
    // Returns the result produced by get payroll settings readiness.
    public IActionResult GetPayrollSettingsReadiness()
    {
        var authError = ValidateAccess(out _, allowPayrollProcessor: true);
        if (authError != null) return authError;

        try
        {
            var sp = "[dbo].[ValidatePayrollSettingsReadiness]";
            var ds = _dba.GetDataSet(sp, Array.Empty<SqlParameter>());

            var response = new PayrollSettingsReadinessResponse();

            if (ds != null && ds.Tables.Count > 0 && ds.Tables[0].Rows.Count > 0)
            {
                var row = ds.Tables[0].Rows[0];
                response.IsReady = GetBooleanOrDefault(row, "IsReady");
                response.ActiveSettingsCount = GetInt32OrDefault(row, "ActiveSettingsCount");
                response.SettingID = GetInt32OrNull(row, "SettingID");
                response.SettingCode = GetStringOrNull(row, "SettingCode");
                response.SettingName = GetStringOrNull(row, "SettingName");
                response.StandardDailyHours = GetDecimalOrNull(row, "StandardDailyHours");
                response.EffectiveFrom = GetDateStringOrNull(row, "EffectiveFrom", "yyyy-MM-dd");
                response.EffectiveTo = GetDateStringOrNull(row, "EffectiveTo", "yyyy-MM-dd");
                response.EffectivePeriod = GetStringOrNull(row, "EffectivePeriod");
            }

            if (ds != null && ds.Tables.Count > 1)
            {
                foreach (DataRow row in ds.Tables[1].Rows)
                {
                    var item = new PayrollSettingsValidationItem
                    {
                        Severity = GetStringOrDefault(row, "Severity", "ERROR"),
                        Code = GetStringOrDefault(row, "Code", "UNKNOWN"),
                        Message = GetStringOrDefault(row, "Message", ""),
                        FieldName = GetStringOrNull(row, "FieldName")
                    };

                    if (item.Severity.Equals("WARNING", StringComparison.OrdinalIgnoreCase))
                        response.Warnings.Add(item);
                    else
                        response.Errors.Add(item);
                }
            }

            return Ok(new { success = true, data = response });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetPayrollSettingsReadiness));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollSettingsController.GetPayrollSettingsReadiness: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An error occurred while checking configuration readiness." });
        }
    }

    [HttpPost]
    // Updates data through save payroll settings and keeps the state consistent.
    public IActionResult SavePayrollSettings([FromBody] PayrollSettingsSaveRequest request)
    {
        var authError = ValidateAccess(out var userId);
        if (authError != null) return authError;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.ValidateRecentAuthentication(httpCtx, 15, out var reauthErr))
        {
            return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });
        }

        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        try
        {
            var sp = "[dbo].[InsertOrUpdatePayrollSettings]";
            var parameters = new List<SqlParameter>
            {
                new("@Action", SqlDbType.Char, 1) { Value = request.Action.Trim().ToUpperInvariant() },
                new("@SettingID", SqlDbType.Int)
                    { Value = request.SettingID.HasValue && request.SettingID.Value > 0 ? (object)request.SettingID.Value : DBNull.Value },
                new("@SettingCode", SqlDbType.NVarChar, 50) { Value = request.SettingCode.Trim() },
                new("@SettingName", SqlDbType.NVarChar, 150) { Value = request.SettingName.Trim() },
                new("@Description", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Description) ? DBNull.Value : (object)request.Description.Trim() },
                new("@StandardDailyHours", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = request.StandardDailyHours },
                new("@OvertimeMultiplier", SqlDbType.Decimal)
                    { Precision = 5, Scale = 2, Value = request.OvertimeMultiplier.HasValue ? (object)request.OvertimeMultiplier.Value : DBNull.Value },
                new("@OvertimeCalculationPolicy", SqlDbType.NVarChar, 50) { Value = request.OvertimeCalculationPolicy.Trim().ToUpperInvariant() },
                new("@UnpaidLeaveCalculationPolicy", SqlDbType.NVarChar, 50) { Value = request.UnpaidLeaveCalculationPolicy.Trim().ToUpperInvariant() },
                new("@MissingAttendancePolicy", SqlDbType.NVarChar, 50) { Value = request.MissingAttendancePolicy.Trim().ToUpperInvariant() },
                new("@RequireApprovedAttendance", SqlDbType.Bit) { Value = request.RequireApprovedAttendance },
                new("@RequireApprovedOvertime", SqlDbType.Bit) { Value = request.RequireApprovedOvertime },
                new("@OvertimeSalaryComponentID", SqlDbType.Int)
                    { Value = request.OvertimeSalaryComponentID.HasValue && request.OvertimeSalaryComponentID.Value > 0 ? (object)request.OvertimeSalaryComponentID.Value : DBNull.Value },
                new("@UnpaidLeaveSalaryComponentID", SqlDbType.Int)
                    { Value = request.UnpaidLeaveSalaryComponentID.HasValue && request.UnpaidLeaveSalaryComponentID.Value > 0 ? (object)request.UnpaidLeaveSalaryComponentID.Value : DBNull.Value },
                new("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId },
                new("@OvertimeMinimumMinutes", SqlDbType.Int) { Value = request.OvertimeMinimumMinutes },
                new("@OvertimeRoundingMethod", SqlDbType.NVarChar, 50) { Value = string.IsNullOrWhiteSpace(request.OvertimeRoundingMethod) ? "NONE" : request.OvertimeRoundingMethod.Trim().ToUpperInvariant() },
                new("@OvertimeRoundingIntervalMinutes", SqlDbType.Int) { Value = request.OvertimeRoundingIntervalMinutes <= 0 ? 1 : request.OvertimeRoundingIntervalMinutes },
                new("@OvertimeDailyThresholdMinutes", SqlDbType.Int) { Value = request.OvertimeDailyThresholdMinutes },
                new("@OvertimeWeeklyThresholdMinutes", SqlDbType.Int) { Value = request.OvertimeWeeklyThresholdMinutes },
                new("@ExcludeBreakMinutesFromOvertime", SqlDbType.Bit) { Value = request.ExcludeBreakMinutesFromOvertime },
                new("@HolidayOvertimeMultiplier", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = request.HolidayOvertimeMultiplier },
                new("@RestDayOvertimeMultiplier", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = request.RestDayOvertimeMultiplier },
                new("@CurrencyRoundingScale", SqlDbType.Int) { Value = request.CurrencyRoundingScale },
                new("@CurrencyRoundingMethod", SqlDbType.NVarChar, 50) { Value = string.IsNullOrWhiteSpace(request.CurrencyRoundingMethod) ? "AWAY_FROM_ZERO" : request.CurrencyRoundingMethod.Trim().ToUpperInvariant() },
                new("@EnableEpfEtf", SqlDbType.Bit) { Value = request.EnableEpfEtf },
                new("@EmployeeEpfRate", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = request.EmployeeEpfRate },
                new("@EmployerEpfRate", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = request.EmployerEpfRate },
                new("@EmployerEtfRate", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = request.EmployerEtfRate },
                new("@EmployeeEpfComponentID", SqlDbType.Int)
                    { Value = request.EmployeeEpfComponentID.HasValue && request.EmployeeEpfComponentID.Value > 0 ? (object)request.EmployeeEpfComponentID.Value : DBNull.Value },
                new("@EmployerEpfComponentID", SqlDbType.Int)
                    { Value = request.EmployerEpfComponentID.HasValue && request.EmployerEpfComponentID.Value > 0 ? (object)request.EmployerEpfComponentID.Value : DBNull.Value },
                new("@EmployerEtfComponentID", SqlDbType.Int)
                    { Value = request.EmployerEtfComponentID.HasValue && request.EmployerEtfComponentID.Value > 0 ? (object)request.EmployerEtfComponentID.Value : DBNull.Value }
            };

            if (!string.IsNullOrWhiteSpace(request.EffectiveFrom) && DateTime.TryParse(request.EffectiveFrom.Trim(), out var parsedEffFrom))
                parameters.Add(new SqlParameter("@EffectiveFrom", SqlDbType.Date) { Value = parsedEffFrom.Date });
            else
                parameters.Add(new SqlParameter("@EffectiveFrom", SqlDbType.Date) { Value = DBNull.Value });

            if (!string.IsNullOrWhiteSpace(request.EffectiveTo) && DateTime.TryParse(request.EffectiveTo.Trim(), out var parsedEffTo))
                parameters.Add(new SqlParameter("@EffectiveTo", SqlDbType.Date) { Value = parsedEffTo.Date });
            else
                parameters.Add(new SqlParameter("@EffectiveTo", SqlDbType.Date) { Value = DBNull.Value });

            var dt = _dba.GetData(sp, parameters.ToArray());
            if (dt == null || dt.Rows.Count == 0)
                return StatusCode(500, new { success = false, message = "Failed to retrieve the saved settings record." });

            var saved = MapPayrollSettingsListItem(dt.Rows[0]);
            var message = request.Action.ToUpperInvariant() == "I"
                ? $"Payroll configuration '{saved.SettingCode}' created successfully."
                : $"Payroll configuration '{saved.SettingCode}' updated successfully.";

            return Ok(new { success = true, message, data = saved });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SavePayrollSettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollSettingsController.SavePayrollSettings: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An error occurred while saving the payroll settings." });
        }
    }

    [HttpPost("status")]
    // Updates data through set payroll settings active status and keeps the state consistent.
    public IActionResult SetPayrollSettingsActiveStatus([FromBody] PayrollSettingsStatusRequest request)
    {
        var authError = ValidateAccess(out var userId);
        if (authError != null) return authError;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.ValidateRecentAuthentication(httpCtx, 15, out var reauthErr))
        {
            return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });
        }

        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        try
        {
            var sp = "[dbo].[SetPayrollSettingsActiveStatus]";
            var parameters = new[]
            {
                new SqlParameter("@SettingID", SqlDbType.Int) { Value = request.SettingID },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@AllowDeactivationWithoutReplacement", SqlDbType.Bit) { Value = request.AllowDeactivationWithoutReplacement },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt == null || dt.Rows.Count == 0)
                return StatusCode(500, new { success = false, message = "Failed to retrieve updated settings status." });

            var updated = MapPayrollSettingsListItem(dt.Rows[0]);
            var message = request.IsActive
                ? $"Payroll configuration '{updated.SettingCode}' successfully activated as the active organizational policy."
                : $"Payroll configuration '{updated.SettingCode}' deactivated.";

            return Ok(new { success = true, message, data = updated });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SetPayrollSettingsActiveStatus));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollSettingsController.SetPayrollSettingsActiveStatus: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An error occurred while updating settings status." });
        }
    }

    [HttpGet("salary-components")]
    // Returns the result produced by get salary components.
    public IActionResult GetSalaryComponents([FromQuery] string? componentType = null, [FromQuery] int? includeInactiveId = null)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        try
        {
            var sp = "[dbo].[GetPayrollSalaryComponentLookup]";
            var parameters = new[]
            {
                new SqlParameter("@ComponentType", SqlDbType.VarChar, 20)
                    { Value = string.IsNullOrWhiteSpace(componentType) ? DBNull.Value : (object)componentType.Trim().ToUpperInvariant() },
                new SqlParameter("@IncludeInactiveID", SqlDbType.Int)
                    { Value = includeInactiveId.HasValue && includeInactiveId.Value > 0 ? (object)includeInactiveId.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var list = new List<PayrollSalaryComponentLookupItem>();

            if (dt != null)
            {
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new PayrollSalaryComponentLookupItem
                    {
                        SalaryComponentID = GetInt32OrDefault(row, "SalaryComponentID"),
                        ComponentCode = GetStringOrDefault(row, "ComponentCode"),
                        ComponentName = GetStringOrDefault(row, "ComponentName"),
                        ComponentType = GetStringOrDefault(row, "ComponentType"),
                        CalculationType = GetStringOrDefault(row, "CalculationType"),
                        DefaultAmount = GetDecimalOrDefault(row, "DefaultAmount"),
                        DefaultPercentage = GetDecimalOrDefault(row, "DefaultPercentage"),
                        IsActive = GetBooleanOrDefault(row, "IsActive")
                    });
                }
            }

            return Ok(new { success = true, data = list });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetSalaryComponents));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollSettingsController.GetSalaryComponents: {Message}", ex.Message);
            return StatusCode(500, new { success = false, message = "An error occurred while loading salary components." });
        }
    }

    // Converts data through map payroll settings list item into the expected format.
    private static PayrollSettingsListItem MapPayrollSettingsListItem(DataRow row, IReadOnlyDictionary<string, string>? actorMap = null)
    {
        return new PayrollSettingsListItem
        {
            SettingID = GetInt32OrDefault(row, "SettingID"),
            SettingCode = GetStringOrDefault(row, "SettingCode"),
            SettingName = GetStringOrDefault(row, "SettingName"),
            Description = GetStringOrNull(row, "Description"),
            StandardDailyHours = GetDecimalOrDefault(row, "StandardDailyHours", 8.00m),
            OvertimeMultiplier = GetDecimalOrNull(row, "OvertimeMultiplier"),
            OvertimeCalculationPolicy = GetStringOrDefault(row, "OvertimeCalculationPolicy", "NONE"),
            UnpaidLeaveCalculationPolicy = GetStringOrDefault(row, "UnpaidLeaveCalculationPolicy", "NONE"),
            MissingAttendancePolicy = GetStringOrDefault(row, "MissingAttendancePolicy", "BLOCK"),
            RequireApprovedAttendance = GetBooleanOrDefault(row, "RequireApprovedAttendance", true),
            RequireApprovedOvertime = GetBooleanOrDefault(row, "RequireApprovedOvertime", true),
            OvertimeSalaryComponentID = GetInt32OrNull(row, "OvertimeSalaryComponentID"),
            OvertimeComponentCode = GetStringOrNull(row, "OvertimeComponentCode"),
            OvertimeComponentName = GetStringOrNull(row, "OvertimeComponentName"),
            UnpaidLeaveSalaryComponentID = GetInt32OrNull(row, "UnpaidLeaveSalaryComponentID"),
            UnpaidLeaveComponentCode = GetStringOrNull(row, "UnpaidLeaveComponentCode"),
            UnpaidLeaveComponentName = GetStringOrNull(row, "UnpaidLeaveComponentName"),
            EffectiveFrom = GetDateStringOrNull(row, "EffectiveFrom", "yyyy-MM-dd"),
            EffectiveTo = GetDateStringOrNull(row, "EffectiveTo", "yyyy-MM-dd"),
            OvertimeMinimumMinutes = GetInt32OrDefault(row, "OvertimeMinimumMinutes", 0),
            OvertimeRoundingMethod = GetStringOrDefault(row, "OvertimeRoundingMethod", "NONE"),
            OvertimeRoundingIntervalMinutes = GetInt32OrDefault(row, "OvertimeRoundingIntervalMinutes", 1),
            OvertimeDailyThresholdMinutes = GetInt32OrDefault(row, "OvertimeDailyThresholdMinutes", 0),
            OvertimeWeeklyThresholdMinutes = GetInt32OrDefault(row, "OvertimeWeeklyThresholdMinutes", 0),
            ExcludeBreakMinutesFromOvertime = GetBooleanOrDefault(row, "ExcludeBreakMinutesFromOvertime", false),
            HolidayOvertimeMultiplier = GetDecimalOrDefault(row, "HolidayOvertimeMultiplier", 2.00m),
            RestDayOvertimeMultiplier = GetDecimalOrDefault(row, "RestDayOvertimeMultiplier", 1.50m),
            CurrencyRoundingScale = GetInt32OrDefault(row, "CurrencyRoundingScale", 2),
            CurrencyRoundingMethod = GetStringOrDefault(row, "CurrencyRoundingMethod", "AWAY_FROM_ZERO"),
            EnableEpfEtf = GetBooleanOrDefault(row, "EnableEpfEtf", true),
            EmployeeEpfRate = GetDecimalOrDefault(row, "EmployeeEpfRate", 8.00m),
            EmployerEpfRate = GetDecimalOrDefault(row, "EmployerEpfRate", 12.00m),
            EmployerEtfRate = GetDecimalOrDefault(row, "EmployerEtfRate", 3.00m),
            EmployeeEpfComponentID = GetInt32OrNull(row, "EmployeeEpfComponentID"),
            EmployeeEpfComponentCode = GetStringOrNull(row, "EmployeeEpfComponentCode"),
            EmployeeEpfComponentName = GetStringOrNull(row, "EmployeeEpfComponentName"),
            EmployerEpfComponentID = GetInt32OrNull(row, "EmployerEpfComponentID"),
            EmployerEpfComponentCode = GetStringOrNull(row, "EmployerEpfComponentCode"),
            EmployerEpfComponentName = GetStringOrNull(row, "EmployerEpfComponentName"),
            EmployerEtfComponentID = GetInt32OrNull(row, "EmployerEtfComponentID"),
            EmployerEtfComponentCode = GetStringOrNull(row, "EmployerEtfComponentCode"),
            EmployerEtfComponentName = GetStringOrNull(row, "EmployerEtfComponentName"),
            IsActive = GetBooleanOrDefault(row, "IsActive"),
            CreatedDate = GetDateStringOrNull(row, "CreatedDate", "yyyy-MM-dd HH:mm:ss"),
            CreatedBy = APIHelper.ResolveActorDisplayName(GetStringOrNull(row, "CreatedBy"), actorMap),
            UpdatedDate = GetDateStringOrNull(row, "UpdatedDate", "yyyy-MM-dd HH:mm:ss"),
            UpdatedBy = APIHelper.ResolveActorDisplayName(GetStringOrNull(row, "UpdatedBy"), actorMap),
            IsConfiguredAndReady = GetBooleanOrDefault(row, "IsConfiguredAndReady")
        };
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

    // Returns the result produced by get decimal or default.
    private static decimal GetDecimalOrDefault(DataRow row, string col, decimal defaultValue = 0m) =>
        HasValue(row, col) ? Convert.ToDecimal(row[col]) : defaultValue;

    // Returns the result produced by get decimal or null.
    private static decimal? GetDecimalOrNull(DataRow row, string col) =>
        HasValue(row, col) ? Convert.ToDecimal(row[col]) : null;

    // Returns the result produced by get boolean or default.
    private static bool GetBooleanOrDefault(DataRow row, string col, bool defaultValue = false) =>
        HasValue(row, col) ? Convert.ToBoolean(row[col]) : defaultValue;

    // Returns the result produced by get string or null.
    private static string? GetStringOrNull(DataRow row, string col) =>
        HasValue(row, col) ? row[col].ToString() : null;

    // Returns the result produced by get string or default.
    private static string GetStringOrDefault(DataRow row, string col, string defaultValue = "") =>
        HasValue(row, col) ? row[col].ToString() ?? defaultValue : defaultValue;

    // Returns the result produced by get date string or null.
    private static string? GetDateStringOrNull(DataRow row, string col, string format) =>
        HasValue(row, col) ? Convert.ToDateTime(row[col]).ToString(format) : null;
    #endregion
}
