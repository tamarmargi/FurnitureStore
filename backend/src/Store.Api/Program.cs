using System.Diagnostics;
using Microsoft.Extensions.Options;
using Store.Api.BackgroundJobs;
using Store.Api.ErrorHandling;
using Store.Api.Startup;
using Store.BL;
using Store.BL.Services.Account;
using Store.DAL;

// נקודת הכניסה של ה-API: רישום השכבות (BL ו-DAL), ההתחברות, ובניית צינור הבקשות.
var builder = WebApplication.CreateBuilder(args);

builder.AddStoreLogging();

builder.Services.AddControllers();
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

// שולח מיילים לקבצים רק בפיתוח. ב-Production אין עדיין ספק, והמיילים מחכים בתור עד שייבחר.
var emailPickupFolder = builder.Environment.IsProduction() ? null : builder.Configuration["Email:PickupFolder"];
builder.Services
    .AddBl()
    .AddDal(new DalOptions
    {
        ConnectionString = builder.Configuration.GetConnectionString("Default"),
        EmailPickupFolder = string.IsNullOrWhiteSpace(emailPickupFolder)
            ? null
            : Path.Combine(builder.Environment.ContentRootPath, emailPickupFolder),
    });

builder.Services.AddStoreAuth(builder.Environment);
builder.Services.AddStoreRateLimiting(builder.Configuration);

// משימת הרקע של המיילים: שולחת כשיש שולח, ותמיד מסמנת קודים וקישורים שפג תוקפם. כבויה בבדיקות.
if (builder.Configuration.GetValue("Email:OutboxJobEnabled", true))
{
    builder.Services.AddHostedService<EmailOutboxJob>();
}

var app = builder.Build();

if (app.Services.GetRequiredService<IOptions<StoreOptions>>().Value.SeedIdentityOnStartup)
{
    await SeedIdentityAsync(app);
}

// הלוג של הבקשה עוטף את טיפול השגיאות, כך שהוא רושם את קוד התשובה הסופי ולא את החריגה עצמה.
app.UseStoreRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();

app.Run();

// יוצר את התפקידים ואת המנהלת הראשונה. אם המסד לא זמין או שלא הורצו מיגרציות, כותב הודעה ברורה ועוצר את העלייה.
static async Task SeedIdentityAsync(WebApplication app)
{
    try
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogCritical(ex,
            "Startup stopped: could not create roles and the initial admin. Check the database connection and that migrations ran");
        throw;
    }
}

// Makes Program visible to WebApplicationFactory<Program> in the integration tests.
public partial class Program;
