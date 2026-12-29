namespace Store.DAL.Entities;

// כל ה-Enums נשמרים במסד כטקסט (ראו AppDbContext.ConfigureConventions), כך שהוספת ערך לא שוברת נתונים קיימים.

/// <summary>מצב פרסום של מוצר באתר.</summary>
public enum ProductStatus { Draft, Published, Hidden }

/// <summary>רכישה באתר, או "מחיר לפי הצעה" עם טופס ליד (F11).</summary>
public enum SaleType { Purchase, Quote }

/// <summary>
/// תוויות שהמנהלת מסמנת על מוצר (F04). SALE נגזר ממחיר המבצע ולא נשמר כאן. נשמר כמספר כי זה Flags.
/// WeeklyDeal = המוצר מופיע ראשון ב"מבצעי השבוע" בדף הבית (D54); לא מוצג כתווית על הכרטיס.
/// </summary>
[Flags]
public enum ProductLabels { None = 0, New = 1, BestSeller = 2, CustomMade = 4, WeeklyDeal = 8 }

/// <summary>סוג הערך של מאפיין: בחירה אחת, כמה בחירות, מספר, כן/לא או טקסט לתצוגה.</summary>
public enum AttributeDataType { Option, MultiOption, Number, Boolean, Text }

/// <summary>
/// איך מאפיין משמש בקטגוריה (D17): Info = ערך קבוע של המוצר; Variant = יוצר וריאציות עם מק"ט, מחיר ומלאי;
/// PriceOption = הלקוח בוחר והמחיר משתנה, בלי מק"ט ומלאי (ידיות, רגליים, צבע שני).
/// </summary>
public enum AttributeUsage { Info, Variant, PriceOption }

/// <summary>"מוצרים דומים" או "השלימו את החדר" (F12).</summary>
public enum RelatedProductType { Similar, Complete }

/// <summary>סטטוסי הזמנה. המעברים המותרים יוגדרו במקום אחד ב-BL/Domain.</summary>
public enum OrderStatus { PendingPayment, Paid, InProduction, ReadyForDelivery, DeliveryScheduled, Delivered, Cancelled, Returned }

/// <summary>תוצאת עסקה מנדרים פלוס. Unverified = ה-callback הגיע, אבל האימות מול נדרים פלוס נכשל (D14).</summary>
public enum PaymentTransactionStatus { Approved, Rejected, AmountMismatch, Unverified }

/// <summary>מאיפה נודע על העסקה: מה-callback, או מההתאמה היומית מול היסטוריית העסקאות.</summary>
public enum PaymentSource { Callback, Reconciliation }

/// <summary>
/// למה עסקה דורשת טיפול של המנהלת (D14). None = תקינה. TemporaryTransaction = עסקה זמנית בלי מספר אישור, שעוד לא
/// חויבה בחברת האשראי (D82).
/// </summary>
public enum PaymentAttentionReason { None, PaidAfterCancel, DuplicatePayment, OutOfStock, NoMatchingOrder, MissingCallback, NonceMismatch, AmountMismatch, TemporaryTransaction }

/// <summary>הנחה באחוזים או בסכום קבוע (F32).</summary>
public enum CouponType { Percent, FixedAmount }

/// <summary>סוג פנייה: שאלה על מוצר (F10), הצעת מחיר (F11) או צור קשר.</summary>
public enum LeadType { Question, Quote, Contact }

/// <summary>מצב הטיפול בפנייה (F31).</summary>
public enum LeadStatus { New, InProgress, Closed }

/// <summary>מצב הודעה בתור המיילים (Outbox). Expired = לא נשלחה בזמן (קוד אימות או קישור שכבר לא תקפים).</summary>
public enum EmailStatus { Pending, Sent, Failed, Expired }
