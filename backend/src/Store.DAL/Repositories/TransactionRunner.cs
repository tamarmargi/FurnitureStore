using System.Data;
using Microsoft.EntityFrameworkCore;

namespace Store.DAL.Repositories;

/// <summary>מריץ כמה פעולות על המסד בטרנזקציה אחת: או שכולן נשמרות, או אף אחת.</summary>
public interface ITransactionRunner
{
    /// <summary>
    /// מריץ את העבודה בטרנזקציה ומאשר אותה בסוף. חריגה מבטלת הכול. בתקלה זמנית במסד העבודה רצה שוב מההתחלה,
    /// ולכן היא צריכה ליצור את הישויות שלה בתוכה ולא לקבל אותן מבחוץ.
    /// </summary>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct);

    /// <summary>
    /// כמו RunAsync, ברמת בידוד אחרת. Serializable: מה שנקרא בטרנזקציה לא משתנה עד סופה; התנגשות מסתיימת ב-Deadlock,
    /// שהוא תקלה זמנית, והעבודה רצה שוב על הנתונים העדכניים.
    /// </summary>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, IsolationLevel isolation, CancellationToken ct);

    /// <summary>
    /// שוכח את כל מה שנטען ב-DbContext. נקרא בתחילת עבודה שרצה דרך RunAsync, כשהיא לא עוברת דרך Repository עם
    /// ClearTracking משלו (למשל UserManager של Identity), כדי שניסיון חוזר לא יקבל ישויות שהשתנו בניסיון שנכשל.
    /// </summary>
    void ClearTracking();
}

/// <summary>מימוש מעל AppDbContext, דרך ה-Execution Strategy כדי שיעבוד יחד עם ניסיונות חוזרים בתקלה זמנית.</summary>
public sealed class TransactionRunner(AppDbContext db) : ITransactionRunner
{
    /// <summary>פותח טרנזקציה, מריץ את העבודה ומאשר. בתוך ה-Strategy, כך שתקלה זמנית מריצה את הכול מחדש.</summary>
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) =>
        RunAsync(work, IsolationLevel.ReadCommitted, ct);

    /// <summary>מנקה את ה-ChangeTracker.</summary>
    public void ClearTracking() => db.ChangeTracker.Clear();

    /// <summary>פותח טרנזקציה ברמת הבידוד שהתבקשה, מריץ ומאשר, בתוך ה-Execution Strategy.</summary>
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, IsolationLevel isolation, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, ct);
            var result = await work(ct);
            await transaction.CommitAsync(ct);
            return result;
        });
    }
}
