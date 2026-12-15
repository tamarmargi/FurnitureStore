# Email templates

Draft wording, pending the store owner's final approval. Used by task T-36 (F18, F37).
Placeholders in `{{ }}` are filled from the order. Lines marked `{{if ...}}` appear only when the value exists.
Both emails are RTL, Hebrew, and start with בס"ד.

---

## 1. Order confirmation (to the customer)

**Subject:** הזמנה מספר {{OrderNumber}} התקבלה בהצלחה – {{StoreName}}

**Attachment:** none. The tax invoice is sent separately by Nedarim Plus (store owner's decision, Dec 2026, F38).

```
בס"ד

שלום {{FirstName}},

תודה שבחרת ב{{StoreName}}! ההזמנה שלך התקבלה והתשלום אושר.

מספר הזמנה: {{OrderNumber}}
תאריך: {{OrderDate}}

מה הזמנת
{{for each item}}
{{ProductName}} · {{SelectedOptions}} · כמות {{Quantity}} · {{LineTotal}} ₪
{{end}}

סיכום תשלום
סכום המוצרים: {{Subtotal}} ₪
הובלה: {{DeliveryFee}} ₪
{{if coupon}}הנחה: {{Discount}} ₪-{{end}}
סה"כ שולם: {{Total}} ₪ ({{Installments}} תשלומים)

כתובת להובלה
{{Street}}, {{City}} · קומה {{Floor}} · {{HasElevator ? "יש מעלית" : "אין מעלית"}}
{{if notes}}הערות למוביל: {{DeliveryNotes}}{{end}}

מה קורה עכשיו?
1. אנחנו מכינים את ההזמנה. זמן אספקה משוער: {{LeadTime}} ימי עבודה.
2. כשההזמנה תהיה מוכנה, נציג שלנו יתקשר אליך לתאם יום ושעה להובלה.
3. ההובלה וההרכבה מתבצעות אצלך בבית.

חשבונית המס תישלח אלייך במייל נפרד מנדרים פלוס, מערכת התשלומים שלנו.

יש שאלה? אפשר להתקשר אלינו ל-{{StorePhone}}, או לבוא לאולם התצוגה ב{{StoreAddress}}.
אנחנו פתוחים כל יום {{OpeningHours}}, בלי צורך לתאם מראש.

תודה,
צוות {{StoreName}}

תקנון · מדיניות ביטולים והחזרות · מדיניות פרטיות
```

---

## 2. New order notification (to the store)

**Subject:** 🛒 הזמנה חדשה {{OrderNumber}} – {{Total}} ₪

```
בס"ד

הזמנה חדשה התקבלה ושולמה.

מספר הזמנה: {{OrderNumber}} · {{OrderDateTime}}

לקוח
{{FullName}} · {{Phone}} · {{Email}}
{{Street}}, {{City}} · קומה {{Floor}} · {{HasElevator ? "יש מעלית" : "אין מעלית"}}
הערות למוביל: {{DeliveryNotes ?? "אין"}}

מוצרים
{{for each item}}
{{ProductName}} ({{Sku}}) · {{SelectedOptions}} · כמות {{Quantity}} · {{LineTotal}} ₪
{{end}}

תשלום
סה"כ {{Total}} ₪ · {{Installments}} תשלומים · אישור נדרים פלוס {{ApprovalNumber}}
{{if coupon}}קופון {{CouponCode}}{{end}}

צעד הבא: להעביר לייצור או לליקוט, ולתאם הובלה עם הלקוח בטלפון.

לפתיחת ההזמנה בממשק הניהול: {{AdminOrderUrl}}
```

---

## 3. New lead notification (to the store)

Sent for every lead: a product question (F10), a quote request (F11) and a contact message (F23). A lead that failed the spam check (Turnstile, F39) is still sent, with a mark (D33).

**Subject:** {{if spam}}[חשוד כספאם] {{end}}{{TypeLabel}} – {{StoreName}}

```
בס"ד

{{if spam}}הפנייה נכשלה בבדיקת הספאם. כדאי לבדוק לפני שחוזרים אליה.{{end}}
{{TypeLabel}} התקבלה באתר.

לאן לחזור
{{Name}} · {{Phone}} · {{Email}}
מוצר: {{ProductName}}
בחירות: {{SelectedOptions}}
עיר: {{City}}
מידות רצויות: {{DesiredDimensions}}
{{Message}}

לעמוד המוצר: {{ProductUrl}}
לפנייה בממשק הניהול: {{AdminLeadsUrl}}
```

Lines without a value are not shown. `TypeLabel` is "שאלה על מוצר", "בקשה להצעת מחיר" or "פנייה מצור קשר".

---

## Notes for implementation
- `OpeningHours` and store details come from SiteSettings (F28), not hard-coded.
- The footer links depend on the legal pages (F25), still open.
- Customer email must not be sent before the Nedarim Plus callback marks the order paid (R5); it goes through the email outbox.
