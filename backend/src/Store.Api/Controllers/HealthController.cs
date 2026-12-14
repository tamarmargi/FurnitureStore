using Microsoft.AspNetCore.Mvc;

namespace Store.Api.Controllers;

[ApiController]
[Route("api/health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>בדיקת חיים לשרת: מחזיר 200 כשה-API עלה. משמש לניטור ולבדיקת הפריסה.</summary>
    [HttpGet]
    public IActionResult Get() => Ok(new { status = "ok" });
}
