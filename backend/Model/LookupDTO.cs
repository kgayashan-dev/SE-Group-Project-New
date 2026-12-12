using System.Data;
using System.Data.SqlClient;
using System.Text.Json.Serialization;
using backend.HelperClasses;

namespace backend.Model;

// Carries employee lookup search request data between application layers.
public class EmployeeLookupSearchRequest
{
    public string? Search { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public bool ActiveOnly { get; set; } = true;
}

// Defines the paged lookup result behavior and data used by this feature.
public class PagedLookupResult<T>
{
    public List<T> Items { get; set; } = new();
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalRecords { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalRecords / PageSize) : 0;
}

// Carries employee lookup item data between application layers.
public class EmployeeLookupItemDTO
{
    [JsonPropertyName("employeeId")]
    public int EmployeeID { get; set; }
    [JsonPropertyName("employeeNumber")]
    public string EmployeeNumber { get; set; } = string.Empty;
    [JsonPropertyName("employeeName")]
    public string EmployeeName { get; set; } = string.Empty;
    [JsonPropertyName("firstName")]
    public string? FirstName { get; set; }
    [JsonPropertyName("lastName")]
    public string? LastName { get; set; }
    [JsonPropertyName("email")]
    public string? Email { get; set; }
    [JsonPropertyName("departmentId")]
    public int? DepartmentID { get; set; }
    [JsonPropertyName("departmentName")]
    public string DepartmentName { get; set; } = string.Empty;
    [JsonPropertyName("designationId")]
    public int? DesignationID { get; set; }
    [JsonPropertyName("designationName")]
    public string DesignationName { get; set; } = string.Empty;
    [JsonPropertyName("employmentStatus")]
    public string EmploymentStatus { get; set; } = string.Empty;
    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }
}

// Defines the employee lookup behavior and data used by this feature.
public static class EmployeeLookupHelper
{
    // Handles the employee lookup workflow.
    public static PagedLookupResult<EmployeeLookupItemDTO> ExecuteEmployeeLookup(
        DBAccess dba,
        string? search,
        int pageNumber,
        int pageSize,
        bool activeOnly,
        int? departmentId = null,
        int? excludeEmployeeId = null)
    {
        int clampedPage = pageNumber < 1 ? 1 : pageNumber;
        int clampedSize = pageSize < 1 ? 20 : (pageSize > 100 ? 100 : pageSize);
        string? trimmedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var pList = new[]
        {
            new SqlParameter("@Search", (object?)trimmedSearch ?? DBNull.Value),
            new SqlParameter("@PageNumber", clampedPage),
            new SqlParameter("@PageSize", clampedSize),
            new SqlParameter("@ActiveOnly", activeOnly),
            new SqlParameter("@DepartmentID", (object?)departmentId ?? DBNull.Value),
            new SqlParameter("@ExcludeEmployeeID", (object?)excludeEmployeeId ?? DBNull.Value)
        };

        var dt = dba.GetData("dbo.SearchEmployeesLookup", pList);
        int totalRecords = 0;
        var items = new List<EmployeeLookupItemDTO>();

        if (dt != null && dt.Rows.Count > 0)
        {
            totalRecords = Convert.ToInt32(dt.Rows[0]["TotalRecords"]);
            foreach (DataRow row in dt.Rows)
            {
                items.Add(new EmployeeLookupItemDTO
                {
                    EmployeeID = Convert.ToInt32(row["EmployeeID"]),
                    EmployeeNumber = row["EmployeeNumber"]?.ToString() ?? string.Empty,
                    EmployeeName = row["EmployeeName"]?.ToString() ?? string.Empty,
                    FirstName = row["FirstName"]?.ToString(),
                    LastName = row["LastName"]?.ToString(),
                    Email = row["Email"]?.ToString(),
                    DepartmentID = row["DepartmentID"] != DBNull.Value ? Convert.ToInt32(row["DepartmentID"]) : null,
                    DepartmentName = row["DepartmentName"]?.ToString() ?? "Unassigned",
                    DesignationID = row["DesignationID"] != DBNull.Value ? Convert.ToInt32(row["DesignationID"]) : null,
                    DesignationName = row["DesignationName"]?.ToString() ?? "Unassigned",
                    EmploymentStatus = row["EmploymentStatus"]?.ToString() ?? "Active",
                    IsActive = Convert.ToBoolean(row["IsActive"])
                });
            }
        }

        return new PagedLookupResult<EmployeeLookupItemDTO>
        {
            Items = items,
            PageNumber = clampedPage,
            PageSize = clampedSize,
            TotalRecords = totalRecords
        };
    }
}
