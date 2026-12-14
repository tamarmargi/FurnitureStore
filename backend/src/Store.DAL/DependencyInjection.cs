using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Store.DAL;

public static class DependencyInjection
{
    /// <summary>רושם את שכבת הנתונים: DbContext מול SQL Server. נכשל כבר בעלייה אם חסרה מחרוזת חיבור.</summary>
    public static IServiceCollection AddDal(this IServiceCollection services, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Missing connection string 'ConnectionStrings:Default'.");
        }

        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));

        return services;
    }
}
