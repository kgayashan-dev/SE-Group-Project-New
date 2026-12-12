namespace backend.Model;

// Carries insert or update department request data between application layers.
public class InsertOrUpdateDepartmentRequest
{
    public string? Action { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public string? Description { get; set; }
    public int? ParentDepartmentId { get; set; }
    public int? DepartmentHeadId { get; set; }
    public bool? IsActive { get; set; } = true;
}

// Carries get department list request data between application layers.
public class GetDepartmentListRequest
{
    public int? DepartmentId { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public bool? IsActive { get; set; }
}

// Carries update department status request data between application layers.
public class UpdateDepartmentStatusRequest
{
    public int DepartmentId { get; set; }
    public bool IsActive { get; set; }
}

// Carries employee lookup data between application layers.
public class EmployeeLookupDTO
{
    public int EmployeeID { get; set; }
    public string? EmployeeNumber { get; set; }
    public string? FullName { get; set; }
    public bool IsActive { get; set; }
}
