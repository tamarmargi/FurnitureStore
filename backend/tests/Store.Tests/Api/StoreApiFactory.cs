using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Store.Tests.Api;

/// <summary>
/// מפעיל את ה-API לבדיקות שלא צריכות מסד נתונים: סביבת Testing, מחרוזת חיבור פיקטיבית, ובלי יצירת משתמשים בעלייה ובלי משימת המיילים.
/// </summary>
public sealed class StoreApiFactory : WebApplicationFactory<Program>
{
    /// <summary>מגדיר את ההגדרות של סביבת הבדיקה.</summary>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", "Server=unused;Database=unused");
        builder.UseSetting("Store:PublicBaseUrl", "http://localhost:4200");
        builder.UseSetting("Store:SeedIdentityOnStartup", "false");
        builder.UseSetting("Email:OutboxJobEnabled", "false");
        builder.UseSetting("Cart:CleanupJobEnabled", "false");
        builder.UseSetting("Orders:ExpiryJobEnabled", "false");
        builder.UseSetting("Nedarim:ReconcileJobEnabled", "false");
        builder.UseSetting("Admin:ChangeLogCleanupJobEnabled", "false");
        builder.UseSetting("RateLimiting:GlobalPermitPerMinute", "100000");

        // בלי מסד, מפתחות ההצפנה נשמרים בתיקייה זמנית במקום בטבלה.
        builder.ConfigureTestServices(services => services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(Path.GetTempPath(), "furniture-store-test-keys"))));
    }
}
