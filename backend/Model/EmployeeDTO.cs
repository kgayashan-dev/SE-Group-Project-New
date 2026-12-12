namespace backend.Model;

// Carries insert or update employee request data between application layers.
public class InsertOrUpdateEmployeeRequest
{
    public string? Action { get; set; }
    public int? EmployeeId { get; set; }
    public string? EmployeeNumber { get; set; }
    public string? LoginId { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? DisplayName { get; set; }
    public string? Nic { get; set; }
    public string? DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public string? Email { get; set; }
    public string? ContactNumber { get; set; }
    public string? Address { get; set; }
    public int? DepartmentId { get; set; }
    public int? DesignationId { get; set; }
    public int? ManagerEmployeeId { get; set; }
    public string? EmploymentType { get; set; }
    public string? HireDate { get; set; }
    public string? EmploymentStatus { get; set; } = "Active";
    public bool? IsActive { get; set; } = true;
    public string? EpfNumber { get; set; }
    public string? EtfNumber { get; set; }
    public bool? IsEpfApplicable { get; set; } = true;
    public bool? IsEtfApplicable { get; set; } = true;
}

// Carries get employee list request data between application layers.
public class GetEmployeeListRequest
{
    public int? DepartmentId { get; set; }
    public int? DesignationId { get; set; }
    public string? SearchTerm { get; set; }
    public bool? IsActive { get; set; }
}

// Carries update employee status request data between application layers.
public class UpdateEmployeeStatusRequest
{
    public int EmployeeId { get; set; }
    public bool IsActive { get; set; }
}

// Carries employee document data between application layers.
public class EmployeeDocumentDTO
{
    public long EmployeeDocumentID { get; set; }
    public int EmployeeID { get; set; }
    public string DocumentType { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string? Notes { get; set; }
    public string? UploadedBy { get; set; }
    public DateTime UploadedDate { get; set; }
}

// Carries available user data between application layers.
public class AvailableUserDTO
{
    public string LoginID { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string? FullName { get; set; }
    public string? DisplayName { get; set; }
    public string? Email { get; set; }
    public string? ContactNumber { get; set; }
    public string? NIC { get; set; }
}

// Carries designation lookup data between application layers.
public class DesignationLookupDTO
{
    public int DesignationID { get; set; }
    public string? DesignationCode { get; set; }
    public string? DesignationName { get; set; }
    public int? DepartmentID { get; set; }
    public string? DepartmentName { get; set; }
    public int JobLevelID { get; set; } = 1;
    public int JobLevel { get => JobLevelID; set => JobLevelID = value; }
    public string? JobLevelCode { get; set; }
    public string? JobLevelName { get; set; }
    public int RankOrder { get; set; } = 1;
    public string? DisplayName { get; set; }
    public bool IsActive { get; set; }
}
