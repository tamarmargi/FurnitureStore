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
}

/// <summary>מימוש מעל AppDbContext, דרך ה-Execution Strategy כדי שיעבוד יחד עם ניסיונות חוזרים בתקלה זמנית.</summary>
public sealed class TransactionRunner(AppDbContext db) : ITransactionRunner
{
    /// <summary>פותח טרנזקציה, מריץ את העבודה ומאשר. בתוך ה-Strategy, כך שתקלה זמנית מריצה את הכול מחדש.</summary>
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var result = await work(ct);
            await transaction.CommitAsync(ct);
            return result;
        });
    }
}
