# FurnitureStore

אתר מסחר לחנות רהיטים: קטלוג לפי חדרים, סינון בצד השרת, סל וקופה עם תשלום בנדרים פלוס, וממשק ניהול לבעלת החנות.

## מסמכים
- [איפיון](docs/spec/) — מה האתר עושה (F01–F39)
- [תוכנית פיתוח ומשימות](docs/work-plan.html) — מבנה, מודל נתונים, API ומשימות
- [החלטות](docs/decisions.md)
- [עיצוב](docs/design/)

## טכנולוגיות
ASP.NET Core · EF Core · SQL Server Express · Angular (SSR) · xUnit + Testcontainers

## הרצה מקומית (צד שרת)
דרישות: .NET 9 SDK (הגרסה ננעלת ב-`global.json`), ו-SQL Server מקומי (`localhost`, אימות Windows) עם Full-Text.

```
cd backend
dotnet tool restore
dotnet build
dotnet test
cd src/Store.Api
dotnet bin/Debug/net9.0/Store.Api.dll --environment Development --urls http://localhost:5281
```

ההרצה היא דרך `dotnet Store.Api.dll` ולא `dotnet run`: במחשב עם Windows 11 21H2 קובץ ה-exe קורס בגלל CET (ראו D12 ב-decisions.md).

בדיקת חיים: `GET http://localhost:5281/api/health`. מחרוזת החיבור המקומית נמצאת ב-`appsettings.Development.json`. בשרת היא מגיעה ממשתני סביבה (ראו `.env.example`).
