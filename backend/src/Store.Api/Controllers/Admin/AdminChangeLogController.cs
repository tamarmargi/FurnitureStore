using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Common;
using Store.BL.Services.Account;
using Store.BL.Services.ChangeLog;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// היומן המרכזי של ממשק הניהול (R7, D70): מי שינה מה ומתי, בכל המסכים, מהחדש לישן, 90 יום אחורה. למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin/change-log")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminChangeLogController(IChangeLogQueryService changeLog) : ControllerBase
{
    /// <summary>עמוד של רשומות לפי סוג, שם וטווח תאריכים. 200, או 400 לפרמטרים לא תקינים.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<ChangeLogEntryDto>>> List([FromQuery] ChangeLogQueryParameters query,
        CancellationToken ct) =>
        Ok(await changeLog.ListAsync(query, ct));
}
