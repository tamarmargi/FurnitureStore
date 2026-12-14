using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Store.BL;

public static class DependencyInjection
{
    /// <summary>רושם את שכבת הלוגיקה: כל ה-Validators מהפרויקט, ובהמשך שירותים ו-Cache.</summary>
    public static IServiceCollection AddBl(this IServiceCollection services)
    {
        // הודעות ברירת המחדל של FluentValidation בעברית, למקרה שלכלל אין הודעה משלו.
        ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("he");
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        return services;
    }
}
