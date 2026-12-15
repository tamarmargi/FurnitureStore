using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Admin;
using Store.BL.Services.Account;
using Store.BL.Services.Admin;

namespace Store.Api.Controllers.Admin;

/// <summary>לוח הבקרה בניהול (F29). למנהלת בלבד; ה-Cache בשרת (עד דקה), לא בדפדפן.</summary>
[ApiController]
[Route("api/admin/dashboard")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminDashboardController(IDashboardQueryService dashboard) : ControllerBase
{
    /// <summary>המדדים: הזמנות היום, מחזור החודש, ממתינות לתיאום, הובלות היום, לידים, תשלומים לטיפול ומוצרים שאזלו.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardStatsDto>> Get(CancellationToken ct) => Ok(await dashboard.GetAsync(ct));
}
