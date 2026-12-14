namespace Store.BL.Exceptions;

/// <summary>
/// קלט לא תקין מהלקוח. זו החריגה היחידה שה-BL זורק בכוונה; תוצאות צפויות (לא נמצא, התנגשות) חוזרות כ-Results.
/// ה-Api ממיר אותה ל-400 עם ProblemDetails ורשימת השגיאות לפי שדה.
/// </summary>
public sealed class ValidationException : Exception
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    /// <summary>יוצר חריגה עם שגיאות לפי שם השדה.</summary>
    public ValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = errors;
    }

    /// <summary>יוצר חריגה עם שגיאה אחת בשדה אחד.</summary>
    public ValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] })
    {
    }
}
