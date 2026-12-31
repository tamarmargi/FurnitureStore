using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Leads;
using Store.BL.Results;
using Store.BL.Services.Email;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.External.Turnstile;
using Store.DAL.Repositories;

namespace Store.BL.Services.Leads;

/// <summary>קבלת פניות מהאתר (F10, F11, F23, F39).</summary>
public interface ILeadCommandService
{
    /// <summary>
    /// בודק את Turnstile, שומר את הפנייה ומכניס מייל לחנות לתור, באותה שמירה. פנייה שנכשלה בבדיקה לא נחסמת אלא
    /// מסומנת כספאם (F39). קלט לא תקין זורק ValidationException.
    /// </summary>
    Task<CreateLeadResult> CreateAsync(CreateLeadRequest request, string? remoteIp, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository של הפניות ובדיקת Turnstile.</summary>
public sealed class LeadCommandService(
    ILeadRepository leads,
    ITurnstileVerifier turnstile,
    IValidator<CreateLeadRequest> validator,
    IDashboardCache dashboardCache,
    IOptions<StoreOptions> storeOptions,
    ILogger<LeadCommandService> logger) : ILeadCommandService
{
    public const string WebsiteActor = "website";

    /// <summary>
    /// המוצר חייב להיות מוצג באתר, והצעת מחיר רק למוצר "מחיר לפי הצעה" (F11). Failed ב-Turnstile = ספאם; Unavailable ו-NotConfigured לא מסמנים ספאם, כדי לא לאבד
    /// פנייה אמיתית. המייל לחנות נשלח לכל פנייה, גם חשודה, עם סימון (D33). בלוג רק המזהה, הסוג וסימון הספאם.
    /// </summary>
    public async Task<CreateLeadResult> CreateAsync(CreateLeadRequest request, string? remoteIp, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);

        LeadProductRow? product = null;
        if (request.ProductId is { } productId)
        {
            product = await leads.GetPublishedProductAsync(productId, ct);
            if (product is null)
            {
                return new CreateLeadResult.ProductNotFound();
            }

            if (request.Type == LeadTypes.Quote && product.SaleType != SaleType.Quote)
            {
                return new CreateLeadResult.QuoteNotOffered();
            }
        }

        var outcome = await turnstile.VerifyAsync(request.TurnstileToken, remoteIp, ct);
        var now = DateTime.UtcNow;
        var options = LeadSnapshot.Clean(request.Options);
        var lead = new Lead
        {
            Type = request.Type switch
            {
                LeadTypes.Question => LeadType.Question,
                LeadTypes.Quote => LeadType.Quote,
                _ => LeadType.Contact,
            },
            ProductId = product?.Id,
            OptionsSnapshot = LeadSnapshot.Serialize(options),
            Name = request.Name.Trim(),
            // The phone is optional (D71): empty when not given (the column is not null).
            Phone = PhoneNumbers.Normalize(request.Phone) ?? "",
            Email = Blank(request.Email),
            Message = Blank(request.Message),
            City = Blank(request.City),
            DesiredDimensions = Blank(request.DesiredDimensions),
            ConsentAt = now,
            Status = LeadStatus.New,
            IsSpam = outcome == TurnstileOutcome.Failed,
            StatusHistory = [new LeadStatusHistory { NewStatus = LeadStatus.New, ChangedAt = now, ChangedBy = WebsiteActor }],
        };
        leads.Add(lead);

        var store = storeOptions.Value;
        if (!string.IsNullOrWhiteSpace(store.NotificationEmail))
        {
            leads.QueueEmail(store.NotificationEmail, EmailTemplateNames.StoreNewLead,
                JsonSerializer.Serialize(LeadEmails.StoreNotification(lead, product, options, store.PublicBaseUrl)));
        }

        await leads.SaveChangesAsync(ct);
        dashboardCache.Invalidate();

        logger.LogInformation("Lead {LeadId} ({Type}) received, spam={IsSpam}, turnstile={Outcome}",
            lead.Id, lead.Type, lead.IsSpam, outcome);
        return new CreateLeadResult.Accepted();
    }

    /// <summary>טקסט רשות: null כשהוא ריק, אחרת בלי רווחים בקצוות.</summary>
    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
