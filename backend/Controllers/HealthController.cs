using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[ApiController]
[Route("api/[controller]")]
// Handles health API requests, validation, and responses.
public class HealthController : ControllerBase
{
    [HttpGet]
    // Returns the result produced by get status.
    public IActionResult GetStatus()
    {
        return Ok(new
        {
            Status = "Healthy",
            Service = ".NET 8 Web API",
            Timestamp = DateTime.UtcNow,
            Version = "1.0.0",
            Environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development"
        });
    }

    [HttpGet("features")]
    // Returns the result produced by get features.
    public IActionResult GetFeatures()
    {
        var features = new[]
        {
            new { Id = 1, Title = "ASP.NET Core Web API", Description = "High-performance RESTful services built with C# and .NET 8", Icon = "server" },
            new { Id = 2, Title = "Swagger / OpenAPI Documentation", Description = "Interactive API specification and test playground", Icon = "book-open" },
            new { Id = 3, Title = "CORS Enabled", Description = "Cross-Origin Resource Sharing configured for Next.js frontend", Icon = "shield-check" },
            new { Id = 4, Title = "Entity Framework Core Ready", Description = "Prepared for database connection and data modeling", Icon = "database" }
        };

        return Ok(features);
    }
}
