using System.Diagnostics;
using Store.Api.ErrorHandling;
using Store.Api.Startup;
using Store.BL;
using Store.DAL;

// נקודת הכניסה של ה-API: רישום השכבות (BL ו-DAL) ובניית צינור הבקשות.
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

builder.Services
    .AddBl()
    .AddDal(builder.Configuration.GetConnectionString("Default"));

var app = builder.Build();

// הלוג של הבקשה עוטף את טיפול השגיאות, כך שהוא רושם את קוד התשובה הסופי ולא את החריגה עצמה.
app.UseStoreRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Makes Program visible to WebApplicationFactory<Program> in the integration tests.
public partial class Program;
