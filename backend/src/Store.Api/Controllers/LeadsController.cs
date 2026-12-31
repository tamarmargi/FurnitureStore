using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Startup;
using Store.BL.Dtos.Leads;
using Store.BL.Results;
using Store.BL.Services.Leads;

namespace Store.Api.Controllers;

/// <summary>פניות מהאתר: שאלה על מוצר (F10), הצעת מחיר (F11) וצור קשר (F23), עם הגנה מספאם (F39).</summary>
[ApiController]
[Route("api/leads")]
public sealed class LeadsController(ILeadCommandService leadCommands) : ControllerBase
{
    /// <summary>
    /// שולח פנייה. 202 כשהיא נשמרה (גם כשסומנה כחשודה בספאם, כדי לא לרמוז לבוט שנתפס); 400 לטופס לא תקין, למוצר שלא
    /// קיים, או להצעת מחיר למוצר שנמכר באתר; 429 ביותר מדי פניות מאותה כתובת.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimitingStartup.LeadsPolicy)]
    public async Task<IActionResult> Create(CreateLeadRequest request, CancellationToken ct)
    {
        var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        return await leadCommands.CreateAsync(request, remoteIp, ct) switch
        {
            CreateLeadResult.Accepted => Accepted(),
            CreateLeadResult.ProductNotFound => Problem(statusCode: StatusCodes.Status400BadRequest, title: "המוצר לא נמצא."),
            CreateLeadResult.QuoteNotOffered => Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "את המוצר הזה אפשר להזמין ישירות באתר, ולכן אין לו בקשת הצעת מחיר."),
            _ => throw new InvalidOperationException("Unhandled create lead result."),
        };
    }
}
