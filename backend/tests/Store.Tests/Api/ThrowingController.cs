using Microsoft.AspNetCore.Mvc;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.Tests.Api;

/// <summary>Controller שקיים רק בבדיקות וזורק את החריגות שנבדקות. נטען רק כשבדיקה מוסיפה אותו כ-ApplicationPart.</summary>
[ApiController]
[Route("test-errors")]
public sealed class ThrowingController : ControllerBase
{
    public const string Email = "customer@example.com";
    public const string Phone = "050-123-4567";

    /// <summary>זורק ValidationException עם שגיאה בשדה PageSize.</summary>
    [HttpGet("validation")]
    public IActionResult Validation() => throw new ValidationException("PageSize", "גודל העמוד גדול מדי.");

    /// <summary>זורק חריגה לא צפויה בסגנון שגיאת מפתח כפול של SQL Server, עם מייל וטלפון בתוך ההודעה ובחריגה הפנימית.</summary>
    [HttpGet("crash")]
    public IActionResult Crash() => throw new InvalidOperationException(
        $"Cannot insert duplicate key. The duplicate key value is ({Email}).",
        new InvalidOperationException($"Inner detail for {Phone}"));

    /// <summary>חריגה לא צפויה בנתיב עם טוקן סודי, כמו עמוד ההזמנה: הטוקן לא אמור להגיע ללוג.</summary>
    [HttpGet("orders/{token:guid}/status")]
    public IActionResult CrashWithToken(Guid token) => throw new InvalidOperationException("Database unavailable.");
}
