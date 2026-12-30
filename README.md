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
דרישות: .NET 10 SDK (הגרסה ננעלת ב-`global.json`), ו-SQL Server מקומי (`localhost`, אימות Windows) עם Full-Text.

```
cd backend
dotnet tool restore
dotnet build
dotnet test
cd src/Store.Api
dotnet bin/Debug/net10.0/Store.Api.dll --environment Development --urls http://localhost:5281
```

אפשר גם `dotnet run` או `Store.Api.exe`. ההרצה דרך ה-DLL נשארה מהתקופה שבה ה-exe קרס ב-Windows 11 21H2 בגלל CET; מאז עדכון Windows ל-26H2 שתי הדרכים עובדות (D85).

בדיקת חיים: `GET http://localhost:5281/api/health`.

בעלייה הראשונה נוצרת המנהלת (המייל ב-`Store:InitialAdminEmail`) בלי סיסמה. כדי לקבוע סיסמה: `POST /api/account/forgot-password`, והמייל עם הקישור נכתב לתיקייה `src/Store.Api/App_Data/emails`. גם קוד הכניסה של המנהלת מגיע לשם.

**שליחת מיילים אמיתית (D72):** כבויה כברירת מחדל, וכל המיילים נכתבים לתיקייה שלמעלה. כדי להדליק, ממלאים את `Email:Smtp` (שרת, פורט, משתמש וכתובת שולח). הסיסמה **לא** נכתבת ב-`appsettings`: במחשב הפיתוח שומרים אותה ב-user-secrets, ובשרת במשתנה סביבה (`Email__Smtp__Password`) או במאגר סודות. דוגמה לבדיקה עם Gmail (סיסמת אפליקציה של חשבון Google), מתוך `src/Store.Api`:

```
dotnet user-secrets set "Email:Smtp:Host" "smtp.gmail.com"
dotnet user-secrets set "Email:Smtp:UserName" "<כתובת הג'ימייל>"
dotnet user-secrets set "Email:Smtp:FromAddress" "<כתובת הג'ימייל>"
dotnet user-secrets set "Email:Smtp:Password" "<סיסמת האפליקציה>"
```

כשמוגדר שרת, המיילים יוצאים באמת (גם מהמחשב המקומי) ולא נכתבים לתיקייה. כדי לכבות: `dotnet user-secrets remove "Email:Smtp:Host"`. פורט 587 (ברירת המחדל) עובד עם STARTTLS, ופורט 465 עם SSL. בענן (T-71) אותו קוד עובד עם Amazon SES, ומשתנות רק ההגדרות.

**נתוני בדיקה (T-03):** מתוך `src/Store.Api`:

```
dotnet bin/Debug/net10.0/Store.Api.dll --environment Development --seed
```

`--seed` יוצר כמות קטנה לפיתוח יומיומי (300 מוצרים, 2,000 הזמנות, 500 פניות) תוך שניות. `--seed-full` יוצר את הכמות המלאה של התוכנית (2,000 מוצרים, 100,000 הזמנות, 20,000 פניות) למדידת ביצועים, וזה לוקח כמה דקות. שתי הפקודות מוחקות את הקטלוג, ההזמנות, התשלומים, הפניות, הסלים והקופונים ויוצרות אותם מחדש (משתמשים לא נמחקים). הן רצות רק בסביבת Development ורק כשמוגדר `Store:AllowDemoSeed=true` (קיים רק ב-`appsettings.Development.json`), כדי שהרצה בטעות מול מסד של שרת אמיתי תיחסם. `--migrate` רק מעדכן את מבנה המסד.

**בדיקות Integration** צריכות SQL Server: עם Docker פועל הן מקימות אותו לבד (Testcontainers), ובלי Docker אפשר להריץ מול השרת המקומי:

```
set STORE_TEST_SQL=Server=localhost;Trusted_Connection=True;TrustServerCertificate=True
dotnet test
```

כל הרצה יוצרת מסד זמני ומוחקת אותו בסוף. מחרוזת החיבור המקומית נמצאת ב-`appsettings.Development.json`. בשרת היא מגיעה ממשתני סביבה (ראו `.env.example`).

## הרצה מקומית (צד לקוח)
דרישות: Node.js 24.15 ומעלה (Angular 22).

```
cd frontend
npm install
npm start
```

האתר עולה ב-`http://localhost:4200` עם SSR. קריאות `/api` ו-`/media` עוברות דרך `proxy.conf.json` ל-API שרץ ב-`http://localhost:5281` (ההרצה שלמעלה), וגם שרת ה-SSR פונה לשם (`API_BASE_URL` משנה את הכתובת).

בדיקות ובנייה:

```
npx ng test --watch=false
npx ng build
```

הבנייה יוצרת את `dist/frontend`. בשרת מריצים `node dist/frontend/server/server.mjs` עם המשתנים:
- `PORT`: הפורט (ברירת מחדל 4000).
- `API_BASE_URL`: כתובת ה-API מהשרת.
- `NG_ALLOWED_HOSTS`: הדומיין של האתר. Angular דוחה בקשה עם שם שרת שלא ברשימה (400), ומקומית מותר רק `localhost`.
- `NODE_ENV=production`.

ב-API צריך לכלול ב-`ReverseProxy:KnownNetworks` גם את שרת ה-SSR, ולקבוע `ReverseProxy:ForwardLimit` = מספר ה-proxies שלפני שרת ה-SSR ועוד 1, כדי שמגבלות הקצב יישארו לפי לקוח (D47).
