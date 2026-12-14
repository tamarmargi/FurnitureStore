using Microsoft.Extensions.DependencyInjection;

namespace Store.BL;

public static class DependencyInjection
{
    /// <summary>רושם את שכבת הלוגיקה: שירותים, Validators ו-Cache. השירותים יתווספו במשימות הבאות.</summary>
    public static IServiceCollection AddBl(this IServiceCollection services)
    {
        return services;
    }
}
