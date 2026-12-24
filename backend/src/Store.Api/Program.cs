using System.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Store.Api.BackgroundJobs;
using Store.Api.ErrorHandling;
using Store.Api.Startup;
using Store.BL;
using Store.BL.Caching;
using Store.DAL;
using Store.DAL.External.Email;
using Store.DAL.External.Images;

// נקודת הכניסה של ה-API: רישום השכבות (BL ו-DAL), ההתחברות, ובניית צינור הבקשות.
var builder = WebApplication.CreateBuilder(DatabaseStartup.WithoutDatabaseCommands(args));

builder.AddStoreLogging();

// בלי כותרת Server: לא מפרסמים איזה שרת ואיזו גרסה רצים (T-54).
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddStoreSecurity(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<Store.BL.Services.ChangeLog.IAdminActor, Store.Api.Http.HttpAdminActor>();
builder.Services.AddOpenApi();

// כל שגיאה חוזרת כ-ProblemDetails אחיד. ה-traceId זהה ל-TraceId שבלוג, כדי שאפשר יהיה למצוא את השגיאה לפי צילום מסך.
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] =
            Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// הגדרות החנות. כתובת האתר חובה, כי בלעדיה קישורי איפוס הסיסמה במייל שבורים.
builder.Services.AddOptions<StoreOptions>()
    .Bind(builder.Configuration.GetSection(StoreOptions.SectionName))
    .Validate(o => Uri.TryCreate(o.PublicBaseUrl, UriKind.Absolute, out _), "Store:PublicBaseUrl must be an absolute URL.")
    .ValidateOnStart();

// המיילים: שליחה אמיתית כשמוגדר Email:Smtp:Host (הסיסמה מ-user-secrets או ממשתנה סביבה, לא מ-appsettings); אחרת קבצים
// בתיקייה, רק מחוץ ל-Production. בלי שניהם המיילים מחכים בתור.
var emailPickupFolder = builder.Environment.IsProduction() ? null : builder.Configuration["Email:PickupFolder"];
var smtp = builder.Configuration.GetSection(SmtpOptions.SectionName).Get<SmtpOptions>() ?? new SmtpOptions();
builder.Services.Configure<CacheOptions>(builder.Configuration.GetSection(CacheOptions.SectionName));

// התמונות שמועלות (T-53): תיקייה על השרת (נתיב יחסי מתחיל בתיקיית האפליקציה), או S3 עם CDN.
var images = builder.Configuration.GetSection(ImageStorageOptions.SectionName).Get<ImageStorageOptions>() ?? new ImageStorageOptions();
images = images with { LocalPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, images.LocalPath)) };
builder.Services
    .AddBl()
    .AddDal(new DalOptions
    {
        ConnectionString = builder.Configuration.GetConnectionString("Default"),
        EmailPickupFolder = string.IsNullOrWhiteSpace(emailPickupFolder)
            ? null
            : Path.Combine(builder.Environment.ContentRootPath, emailPickupFolder),
        Smtp = smtp,
        StoreName = builder.Configuration[$"{StoreOptions.SectionName}:Name"] ?? StoreOptions.DefaultName,
        TurnstileSecretKey = builder.Configuration["Turnstile:SecretKey"],
        Images = images,
    });

builder.Services.AddStoreAuth(builder.Environment);
builder.Services.AddStoreRateLimiting(builder.Configuration);

// משימת הרקע של המיילים: שולחת כשיש שולח, ותמיד מסמנת קודים וקישורים שפג תוקפם. כבויה בבדיקות.
if (builder.Configuration.GetValue("Email:OutboxJobEnabled", true))
{
    builder.Services.AddHostedService<EmailOutboxJob>();
}

// מחיקת סלי אורח שלא השתנו 30 יום, וביטול הזמנות שלא שולמו 24 שעות.
if (builder.Configuration.GetValue("Cart:CleanupJobEnabled", true))
{
    builder.Services.AddHostedService<CartCleanupJob>();
}

// מחיקת רשומות בנות יותר מ-90 יום מיומן השינויים (R7).
if (builder.Configuration.GetValue("Admin:ChangeLogCleanupJobEnabled", true))
{
    builder.Services.AddHostedService<ChangeLogCleanupJob>();
}

if (builder.Configuration.GetValue("Orders:ExpiryJobEnabled", true))
{
    builder.Services.AddHostedService<OrderExpiryJob>();
}

var app = builder.Build();

// "dotnet Store.Api.dll --migrate" או "--seed": פעולה על המסד ויציאה, בלי להפעיל את השרת.
if (DatabaseStartup.IsDatabaseCommand(args))
{
    await app.RunDatabaseCommandAsync(args);
    return;
}

// בלי מפתח של Turnstile הטפסים הציבוריים פתוחים לבוטים (רק Rate Limit מגן). בפיתוח זה מכוון, בשרת זו שכחה.
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing")
    && string.IsNullOrWhiteSpace(app.Configuration["Turnstile:SecretKey"]))
{
    app.Logger.LogWarning("Turnstile:SecretKey is not set; registration, login and lead forms are not checked for bots");
}

// בלי רשימת Proxies מוכרים, X-Forwarded-For לא מתקבל. מאחורי Load Balancer זה אומר שכל הלקוחות נראים כמו כתובת אחת.
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing")
    && SecurityStartup.KnownNetworks(app.Configuration).Count == 0)
{
    app.Logger.LogWarning("ReverseProxy:KnownNetworks is empty; behind a proxy every client shares the proxy's address");
}

if (app.Services.GetRequiredService<IOptions<StoreOptions>>().Value.SeedIdentityOnStartup)
{
    await app.SeedIdentityAsync();
}

// קודם הכתובת האמיתית של הלקוח (מה-Proxy) וכותרות האבטחה, כך שהן חלות על כל תשובה, גם על שגיאות.
app.UseStoreSecurity();

// הלוג של הבקשה עוטף את טיפול השגיאות, כך שהוא רושם את קוד התשובה הסופי ולא את החריגה עצמה.
app.UseStoreRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

// המגבלות לפני הקבצים וההתחברות, כך שגם בקשות שנדחות (401/403) נספרות, ובדיקת העוגייה לא רצה לפני ההגבלה.
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// תמונות מהתיקייה על השרת. שם כל קובץ ייחודי ולא משתנה, ולכן Cache של שנה.
if (!string.Equals(images.Provider, "S3", StringComparison.OrdinalIgnoreCase) && images.PublicBaseUrl.StartsWith('/'))
{
    Directory.CreateDirectory(images.LocalPath);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(images.LocalPath),
        RequestPath = images.PublicBaseUrl.TrimEnd('/'),
        OnPrepareResponse = context =>
            context.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
    });
}
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Makes Program visible to WebApplicationFactory<Program> in the integration tests.
public partial class Program;
