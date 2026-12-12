using backend.HelperClasses;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// DEV ONLY — Remove before production!
/// Utility endpoints for local development setup.
/// </summary>
[Route("api/[controller]")]
[ApiController]
public class DevUtilController : ControllerBase
{
    // POST dev/hash
    // Generates an Argon2 hash (HashType=3) for the given password.
    // Use this in Swagger to get a real hash, then insert into DataGrip to seed users.
    [HttpPost("hash")]
    public IActionResult GenerateHash([FromBody] HashRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Password is required." });

        var hash = CryptoHelper.PasswordHash(request.Password, 3); // HashType=3 → Argon2
        return Ok(new { password = request.Password, hashType = "Argon2", hash });
    }
}

// Carries hash request data between application layers.
public class HashRequest
{
    public string? Password { get; set; }
}
