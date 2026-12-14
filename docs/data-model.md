# מודל הנתונים (T-02)

המודל ממומש ב-`backend/src/Store.DAL`: ישות לכל טבלה ב-`Entities`, והגדרות (אורכים, אינדקסים, קשרים, RowVersion) ב-`Configurations`. המיגרציה הראשונה: `Migrations/*_InitialCreate`.

## כללים לכל המודל
- Collation של המסד: `Hebrew_CI_AS`.
- מחירים: `decimal(10,2)`. תאריכים: UTC, נקראים עם `Kind=Utc`.
- Enums נשמרים כטקסט (`nvarchar(30)`), חוץ מ-`ProductLabels` שהוא Flags ונשמר כמספר.
- `CreatedAt`/`UpdatedAt` מתמלאים אוטומטית ב-`AppDbContext` לכל ישות שמממשת `ITimestamped`.
- `RowVersion` מוגדר רק ב-Configurations (כלל ניידות 3). קיים ב: Categories, Products, ProductVariants, Attributes, Coupons, Orders, PaymentTransactions, Leads, Banners, ContentPages.
- מספר הזמנה: Sequence בשם `OrderNumbers` שמתחיל ב-10001.
- ה-Collation נקבע גם במיגרציה הראשונה (`AlterDatabase`), כך שמסד שנוצר מראש עם Collation לטיני יקבל עברית לפני שנוצרת טבלה.
- אילוצי CHECK: מלאי לא שלילי, מחיר וריאציה לא שלילי, 1–12 תשלומים, כמות חיובית בסל ובהזמנה.
- ייחודיות עם NULL: ב-SQL Server ערכי NULL באינדקס ייחודי בלי Filter נחשבים שווים (`Categories(ParentId, Slug)`, `ProductAttributeValues(ProductId, AttributeId, OptionId)`). במעבר ל-PostgreSQL צריך `NULLS NOT DISTINCT`.
- **Concurrency בישויות-בן של מוצר** (תמונות, תוספות, אפשרויות מחיר, ערכי מאפיינים): אין להן RowVersion משלהן. כל שמירה שמשנה אותן מעדכנת גם את המוצר (`UpdatedAt`, `UpdatedBy`), כך שה-RowVersion של המוצר משתנה ועריכה מתחרה מקבלת 409 (T-42).
- קופון שמוגבל לקטגוריה חוסם את מחיקת הקטגוריה (Restrict). במחיקת קטגוריה (T-43) מטפלים בקופונים במפורש.

## ERD

```mermaid
erDiagram
    Categories ||--o{ Categories : "ParentId"
    Categories ||--o{ ProductCategories : ""
    Products ||--o{ ProductCategories : ""
    Categories ||--o{ CategoryAttributes : ""
    Attributes ||--o{ CategoryAttributes : ""
    Attributes ||--o{ AttributeOptions : ""
    Brands |o--o{ Products : ""
    Products ||--o{ ProductVariants : ""
    ProductVariants ||--o{ VariantAttributeValues : ""
    AttributeOptions ||--o{ VariantAttributeValues : ""
    Products ||--o{ ProductAttributeValues : ""
    Products ||--o{ ProductPriceOptions : ""
    AttributeOptions ||--o{ ProductPriceOptions : ""
    Products ||--o{ ProductAddons : ""
    Products ||--o{ ProductImages : ""
    Products ||--o{ RelatedProducts : ""

    Users ||--o| UserAddresses : ""
    Users |o--o| Carts : ""
    Carts ||--o{ CartItems : ""
    ProductVariants ||--o{ CartItems : ""
    Coupons |o--o{ Carts : ""

    Users |o--o{ Orders : ""
    Coupons |o--o{ Orders : ""
    Orders ||--o{ OrderItems : ""
    Orders ||--o{ OrderStatusHistory : ""
    Orders |o--o{ PaymentTransactions : ""

    Products |o--o{ Leads : ""
    Leads ||--o{ LeadStatusHistory : ""
```

טבלאות נוספות בלי קשרים: `Banners`, `SiteSettings`, `ContentPages`, `AdminChangeLogs`, `UrlRedirects`, `EmailOutbox`, וטבלאות Identity (`Roles`, `UserRoles`, `UserClaims`, `UserLogins`, `UserTokens`, `RoleClaims`).

## הבדלים מתוכנית העבודה, ולמה
| מה | בתוכנית | במימוש | סיבה |
|---|---|---|---|
| שם המחלקה של מאפיין | `Attribute` | `CatalogAttribute` (הטבלה עדיין `Attributes`) | התנגשות עם `System.Attribute` ב-C# |
| סוג השימוש במאפיין | `CategoryAttributes.IsVariant` | `Usage`: Info / Variant / PriceOption | D17 |
| אפשרויות שמשנות מחיר בלי מלאי | — | טבלה `ProductPriceOptions` | D17 |
| מחיר לסינון ולמיון | `(Status, MinPrice)` | `Products.EffectiveMinPrice` ואינדקס `(Status, EffectiveMinPrice)` | D16 |
| זמן אספקה בווריאציה | — | `ProductVariants.LeadTimeMin/MaxDays` | לפי האיפיון ("לכל וריאציה: זמן אספקה") |
| כתובת ציבורית להזמנה | לפי מספר הזמנה | `Orders.PublicToken` (GUID ייחודי) | D15 |
| שם המזמין | `CustomerName` | `FirstName`, `LastName` | הקופה מבקשת את שניהם בנפרד, וכך גם נדרים פלוס |
| אישור תקנון | — | `Orders.TermsAcceptedAt` | תיבת "אני מאשר/ת את התקנון" בקופה |
| עסקה שדורשת טיפול | — | `PaymentTransactions.AttentionReason`, `Source`, `VerifiedAt`, `ResolvedAt/By` | D14 |
| עסקה בלי הזמנה | `OrderId` חובה | `OrderId` אופציונלי | ההתאמה היומית יכולה למצוא עסקה בלי הזמנה |
| מעלית בכתובת שמורה | — | `UserAddresses.HasElevator` | הקופה כוללת מעלית (F16), והכתובת השמורה ממלאת אותה |
| טקסט עליון בקטגוריה | — | `Categories.TopText` | מופיע באיפיון בשדות הקטגוריה |
| תוספות בסל | `AddonIds` JSON | `AddonIds`, `PriceOptionIds` (רשימות מספרים ש-EF שומר כ-JSON) | D17 |
| טבלאות Identity | — | בשמות קצרים: `Users`, `Roles`... | קריאות |

## מחיקות ושמירת נתונים
- מחיקת מוצר מוחקת וריאציות, תמונות, ערכים, תוספות ושורות סל. שורות הזמנה **לא** נמחקות: ה-Repository מאפס את `ProductId`/`VariantId`, וה-Snapshot נשאר (T-42).
- מאפיין או ערך שבשימוש במוצר לא נמחקים (Restrict).
- עסקאות תשלום לא נמחקות לעולם יחד עם הזמנה.
- קטגוריה עם תתי-קטגוריות או מוצרים ראשיים לא נמחקת ישירות; ההעברה מתבצעת קודם (T-43).

## עוד לא במודל (ממתין להחלטה)
- שדות החזר כספי ודמי ביטול בהזמנה.
- עיר ומידות רצויות בפנייה מסוג הצעת מחיר.
- "קנה X קבל Y" בקופונים.
- חסימת הזמנות בשבת ובחג.
- אינדקס Full-Text לחיפוש (T-13).
