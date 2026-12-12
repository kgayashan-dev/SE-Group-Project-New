using System.Text.Json.Serialization;

namespace backend.Model;

// Carries login request data between application layers.
public class LoginRequest
{
    public string? Username { get; set; }
    public string? Password { get; set; }
}

// Carries password change request data between application layers.
public class PasswordChangeRequest
{
    public string? CurrentPassword { get; set; }
    public string? Password { get; set; }
    public string? ConfirmPassword { get; set; }
}

// Carries get menu idrequest data between application layers.
public class GetMenuIDRequest
{
    [JsonPropertyName("menuId")]
    public string? MenuID { get; set; }
}
