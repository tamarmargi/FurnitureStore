using FluentValidation;
using Microsoft.Extensions.Options;
using Store.BL.Domain;
using Store.BL.Dtos.Orders;

namespace Store.BL.Validation;

/// <summary>בדיקת פרמטרי רשימת ההזמנות בניהול: דפדוף, סטטוסים מוכרים, טווח תאריכים, מיון וחיפוש.</summary>
public sealed class AdminOrderQueryParametersValidator : PagedQueryValidator<AdminOrderQueryParameters>
{
    public const string AllStatuses = "all";
    public static readonly DateOnly MinDate = new(2020, 1, 1);
    public static readonly string[] Sorts = ["createdAt", "orderNumber", "total", "deliveryDate"];

    /// <summary>עד 100 הזמנות בעמוד; כל סטטוס מוכר (או "all"); "מתאריך" לא אחרי "עד תאריך"; מיון וכיוון מהרשימה.</summary>
    public AdminOrderQueryParametersValidator() : base(AdminOrderQueryParameters.MaxPageSize)
    {
        RuleForEach(q => q.Status)
            .Must(s => string.Equals(s, AllStatuses, StringComparison.OrdinalIgnoreCase) || OrderStatusTransitions.Parse(s) is not null)
            .WithMessage("סטטוס לא מוכר.");

        RuleFor(q => q.From).Must(BeReasonableDate).WithMessage("התאריך מחוץ לטווח.");
        RuleFor(q => q.To).Must(BeReasonableDate).WithMessage("התאריך מחוץ לטווח.");

        RuleFor(q => q)
            .Must(q => q.From is null || q.To is null || q.From <= q.To)
            .WithName("To")
            .WithMessage("טווח התאריכים הפוך.");

        RuleFor(q => q.Sort)
            .Must(s => s is null || Sorts.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"מיון לא מוכר. אפשר: {string.Join(", ", Sorts)}.");

        RuleFor(q => q.Dir)
            .Must(d => d is null || d.Equals("asc", StringComparison.OrdinalIgnoreCase) || d.Equals("desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage("כיוון המיון חייב להיות asc או desc.");

        RuleFor(q => q.Q).MaximumLength(100).WithMessage("טקסט החיפוש ארוך מדי.");
    }

    /// <summary>תאריך מ-2020 ועד שנה קדימה, כדי שהמרה לשעון ישראל לא תחרוג מטווח התאריכים (500 במקום 400).</summary>
    private static bool BeReasonableDate(DateOnly? date) =>
        date is null || (date >= MinDate && date <= IsraelTime.Today().AddYears(1));
}

/// <summary>
/// בדיקת עדכון סטטוס של הזמנה אחת. סטטוס לא מוכר ומעבר לא מותר נבדקים בשירות (422, R6); כאן רק צורת הבקשה.
/// </summary>
public sealed class UpdateOrderStatusRequestValidator : AbstractValidator<UpdateOrderStatusRequest>
{
    /// <summary>RowVersion תקין; הערה חובה בביטול ובהחזרה; תאריך וחלון שעות רק בתיאום הובלה, ושם הם חובה.</summary>
    public UpdateOrderStatusRequestValidator(IOptions<StoreOptions> storeOptions)
    {
        RuleFor(r => r.NewStatus).NotEmpty().WithMessage("יש לבחור סטטוס.");
        RuleFor(r => r.RowVersion).ValidRowVersion();
        RuleFor(r => r.Note).StatusNote(r => r.NewStatus);
        RuleFor(r => r.RefundedAmount).ValidAmount("סכום ההחזר");
        RuleFor(r => r.CancellationFee).ValidAmount("דמי הביטול");
        RuleFor(r => r)
            .Must(r => (r.RefundedAmount is null && r.CancellationFee is null)
                       || (OrderStatusTransitions.Parse(r.NewStatus) is { } s && OrderStatusTransitions.RequiresNote(s)))
            .WithName(nameof(UpdateOrderStatusRequest.RefundedAmount))
            .WithMessage("סכום החזר ודמי ביטול נרשמים רק בביטול או בהחזרה.");

        When(r => OrderStatusTransitions.Parse(r.NewStatus) is { } s && OrderStatusTransitions.RequiresDelivery(s),
            () => RuleFor(r => r).ValidDelivery(r => r.DeliveryDate, r => r.DeliveryWindow, storeOptions.Value, required: true))
            .Otherwise(() => RuleFor(r => r)
                .Must(r => r.DeliveryDate is null && r.DeliveryWindow is null)
                .WithName(nameof(UpdateOrderStatusRequest.DeliveryDate))
                .WithMessage("תאריך וחלון שעות נקבעים רק בתיאום הובלה."));
    }
}

/// <summary>בדיקת עדכון ההערות הפנימיות ומועד ההובלה.</summary>
public sealed class UpdateOrderDetailsRequestValidator : AbstractValidator<UpdateOrderDetailsRequest>
{
    /// <summary>RowVersion תקין; הערות עד 4000 תווים; תאריך וחלון שעות יחד או אף אחד מהם; סכומים לא שליליים.</summary>
    public UpdateOrderDetailsRequestValidator(IOptions<StoreOptions> storeOptions)
    {
        RuleFor(r => r.RowVersion).ValidRowVersion();
        RuleFor(r => r.InternalNotes).MaximumLength(4000).WithMessage("ההערות ארוכות מדי (עד 4000 תווים).");
        RuleFor(r => r.RefundedAmount).ValidAmount("סכום ההחזר");
        RuleFor(r => r.CancellationFee).ValidAmount("דמי הביטול");
        RuleFor(r => r).ValidDelivery(r => r.DeliveryDate, r => r.DeliveryWindow, storeOptions.Value, required: false);
    }
}

/// <summary>בדיקת עדכון Bulk: עד 100 הזמנות שונות, סטטוס מוכר, בלי תיאום הובלה (R8).</summary>
public sealed class BulkUpdateOrderStatusRequestValidator : AbstractValidator<BulkUpdateOrderStatusRequest>
{
    public const int MaxItems = 100;

    /// <summary>
    /// סטטוס מוכר שאינו DeliveryScheduled (לכל הזמנה תאריך משלה); 1 עד 100 פריטים בלי כפילויות, כל אחד עם RowVersion
    /// תקין; הערה חובה בביטול ובהחזרה.
    /// </summary>
    public BulkUpdateOrderStatusRequestValidator()
    {
        RuleFor(r => r.NewStatus)
            .Must(s => OrderStatusTransitions.Parse(s) is not null)
            .WithMessage("סטטוס לא מוכר.")
            .Must(s => OrderStatusTransitions.Parse(s) is not { } status || !OrderStatusTransitions.RequiresDelivery(status))
            .WithMessage("תיאום הובלה נעשה בכל הזמנה בנפרד, עם תאריך וחלון שעות.");

        RuleFor(r => r.Items)
            .NotNull().WithMessage("יש לבחור הזמנות.")
            .Must(items => items is { Count: > 0 and <= MaxItems })
            .WithMessage($"אפשר לעדכן בין 1 ל-{MaxItems} הזמנות בבקשה אחת.")
            .Must(items => items is null || items.All(i => i is not null))
            .WithMessage("יש פריט ריק ברשימה.")
            .Must(items => items is null || items.Any(i => i is null) || items.Select(i => i.Id).Distinct().Count() == items.Count)
            .WithMessage("אותה הזמנה מופיעה יותר מפעם אחת.");

        RuleForEach(r => r.Items)
            .Where(i => i is not null)
            .ChildRules(item => item.RuleFor(i => i.RowVersion).ValidRowVersion());
        RuleFor(r => r.Note).StatusNote(r => r.NewStatus);
    }
}

/// <summary>כללים משותפים לעדכוני הזמנות בניהול.</summary>
internal static class AdminOrderRules
{
    public const int MaxNoteLength = 1000;

    /// <summary>RowVersion ב-Base64 של 8 בתים.</summary>
    public static IRuleBuilderOptions<T, string> ValidRowVersion<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(v => RowVersions.Decode(v) is not null)
        .WithMessage("חסר RowVersion תקין. יש לטעון את ההזמנה מחדש.");

    /// <summary>סכום רשות: לא שלילי ולא מעל 1,000,000.</summary>
    public static IRuleBuilderOptions<T, decimal?> ValidAmount<T>(this IRuleBuilder<T, decimal?> rule, string label) => rule
        .InclusiveBetween(0m, 1_000_000m).WithMessage($"{label} חייב להיות בין 0 ל-1,000,000.");

    /// <summary>הערה עד 1000 תווים, וחובה כשהסטטוס החדש הוא ביטול או החזרה.</summary>
    public static IRuleBuilderOptions<T, string?> StatusNote<T>(this IRuleBuilder<T, string?> rule, Func<T, string> newStatus) => rule
        .MaximumLength(MaxNoteLength).WithMessage($"ההערה ארוכה מדי (עד {MaxNoteLength} תווים).")
        .Must((request, note) => OrderStatusTransitions.Parse(newStatus(request)) is not { } status
            || !OrderStatusTransitions.RequiresNote(status)
            || !string.IsNullOrWhiteSpace(note))
        .WithMessage("בביטול או בהחזרה יש לכתוב הערה, למשל איך בוצע ההחזר הכספי.");

    /// <summary>
    /// תאריך וחלון שעות להובלה: שניהם יחד (או, כשלא חובה, אף אחד מהם); תאריך מהיום והלאה בשעון ישראל; חלון שעות מתוך
    /// הרשימה הקבועה בהגדרות.
    /// </summary>
    public static void ValidDelivery<T>(this IRuleBuilderInitial<T, T> rule, Func<T, DateOnly?> date, Func<T, string?> window,
        StoreOptions options, bool required)
    {
        rule.Custom((request, context) =>
        {
            var deliveryDate = date(request);
            var deliveryWindow = window(request);
            if (deliveryDate is null && deliveryWindow is null && !required)
            {
                return;
            }

            if (deliveryDate is null)
            {
                context.AddFailure("DeliveryDate", "יש לבחור תאריך הובלה.");
            }
            else if (deliveryDate < IsraelTime.Today())
            {
                context.AddFailure("DeliveryDate", "תאריך ההובלה כבר עבר.");
            }

            if (options.DeliveryWindows.Count == 0)
            {
                context.AddFailure("DeliveryWindow", "עוד לא הוגדרו חלונות שעות להובלה בהגדרות החנות.");
            }
            else if (deliveryWindow is null || !options.DeliveryWindows.Contains(deliveryWindow))
            {
                context.AddFailure("DeliveryWindow", "יש לבחור חלון שעות מהרשימה.");
            }
        });
    }
}
