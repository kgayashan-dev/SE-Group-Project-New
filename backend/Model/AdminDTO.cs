namespace backend.Model;

// Carries insert or update user request data between application layers.
public class InsertOrUpdateUserRequest
{
    public string Action { get; set; } = "I"; // 'I' for Insert, 'U' for Update
    public string? LoginID { get; set; }       // e.g. USR001 or Guid
    public string UserName { get; set; } = string.Empty;
    public string? FullName { get; set; }
    public int? UserTitle { get; set; }
    public string? NIC { get; set; }
    public string? ContactNumber { get; set; }
    public string? Email { get; set; }
    public string? Password { get; set; }      // Plain text, will be hashed with Argon2
    public bool IsLockedOut { get; set; } = false;
    public bool? IsLockedPermanently { get; set; } = false;
    public DateTime? PermanentlyLockedDate { get; set; }
    public DateTime? LastPasswordChangedDate { get; set; }
    public short IsPwdChanged { get; set; } = 0;
}

// Carries get user list request data between application layers.
public class GetUserListRequest
{
    public string? LoginID { get; set; }
    public string? UserName { get; set; }
    public bool? IsLockedOut { get; set; }
    public string? SearchTerm { get; set; }
    public int? PageNumber { get; set; }
    public int? PageSize { get; set; }
}

// Carries insert or update user roles request data between application layers.
public class InsertOrUpdateUserRolesRequest
{
    public string Action { get; set; } = "I"; // 'I' for Insert, 'U' for Update
    public int? RoleID { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int IsActive { get; set; } = 1;
}

// Carries get user roles request data between application layers.
public class GetUserRolesRequest
{
    public int? RoleID { get; set; }
    public string? RoleName { get; set; }
    public int? IsActive { get; set; }
}

// Carries insert or update role wise users request data between application layers.
public class InsertOrUpdateRoleWiseUsersRequest
{
    public string Action { get; set; } = "I"; // 'I' for Insert/Assign, 'U' for Update
    public int RoleID { get; set; }
    public string UserID { get; set; } = string.Empty; // Maps to GP_Users.LoginID
    public int IsActive { get; set; } = 1;
}

// Carries get role wise users request data between application layers.
public class GetRoleWiseUsersRequest
{
    public int? RoleID { get; set; }
    public string? UserID { get; set; }
    public int? IsActive { get; set; }
}

// Carries grant or revoke role wise menu access request data between application layers.
public class GrantOrRevokeRoleWiseMenuAccessRequest
{
    public int RoleID { get; set; }
    public int MenuID { get; set; } // Maps to AccessID
    public int IsActive { get; set; } = 1; // 1 = Grant, 0 = Revoke
}

// Carries get role wise menu access request data between application layers.
public class GetRoleWiseMenuAccessRequest
{
    public int? RoleID { get; set; }
    public int? MenuID { get; set; }
    public int? IsActive { get; set; }
}

// Carries insert or delete user specific access request data between application layers.
public class InsertOrDeleteUserSpecificAccessRequest
{
    public string Action { get; set; } = "I"; // 'I' = Insert/Grant, 'D' = Delete/Revoke
    public string LoginID { get; set; } = string.Empty;
    public int AccessID { get; set; }
}

// Carries get user specific access request data between application layers.
public class GetUserSpecificAccessRequest
{
    public string? LoginID { get; set; }
    public int? AccessID { get; set; }
}

// Carries access validate request data between application layers.
public class AccessValidateRequest
{
    public string? LoginID { get; set; }
    public string? AccessIDList { get; set; } // Comma separated e.g. "1001,1002"
    public int? AccessID { get; set; }
    public int[]? AccessList { get; set; }
}

