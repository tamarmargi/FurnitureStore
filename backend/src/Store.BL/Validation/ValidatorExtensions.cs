using FluentValidation;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.BL.Validation;

public static class ValidatorExtensions
{
    /// <summary>מריץ את ה-Validator וזורק ValidationException עם השגיאות לפי שדה אם הקלט לא תקין.</summary>
    public static async Task EnsureValidAsync<T>(this IValidator<T> validator, T instance, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(instance, ct);
        if (result.IsValid)
        {
            return;
        }

        var errors = result.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

        throw new ValidationException(errors);
    }
}
