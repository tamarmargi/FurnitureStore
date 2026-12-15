using Store.BL.Dtos.Orders;

namespace Store.BL.Results;

/// <summary>תוצאת עדכון של הזמנה בניהול (סטטוס, הערות או מועד הובלה). רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record UpdateOrderResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private UpdateOrderResult() { }

    /// <summary>ההזמנה עודכנה. Order = המצב החדש, עם ה-RowVersion החדש.</summary>
    public sealed record Success(AdminOrderDetailsDto Order) : UpdateOrderResult;

    /// <summary>אין הזמנה כזו.</summary>
    public sealed record NotFound : UpdateOrderResult;

    /// <summary>ההזמנה השתנתה מאז שנטענה (RowVersion אחר). Current = המצב העדכני.</summary>
    public sealed record Conflict(AdminOrderDetailsDto Current) : UpdateOrderResult;

    /// <summary>
    /// ההזמנה עצמה לא השתנתה, אבל המלאי של אחד המוצרים בה השתנה במקביל שוב ושוב (למשל תשלומים או עריכת המוצר).
    /// אפשר לנסות שוב עם אותו RowVersion.
    /// </summary>
    public sealed record Busy : UpdateOrderResult;

    /// <summary>המעבר או השינוי אינם מותרים מהסטטוס הנוכחי. Message = הסבר למנהלת.</summary>
    public sealed record InvalidTransition(string Message) : UpdateOrderResult;
}
