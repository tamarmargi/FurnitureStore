using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Services.Account;

namespace Store.Tests.Api;

/// <summary>Endpoint שקיים רק בבדיקות ומוגן ב-Policy של הניהול, כדי לבדוק מי מקבל גישה.</summary>
[ApiController]
[Route("test-admin")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
public sealed class AdminProbeController : ControllerBase
{
    /// <summary>מחזיר 200 רק למנהלת שנכנסה עם קוד אימות.</summary>
    [HttpGet]
    public IActionResult Get() => Ok();
}
