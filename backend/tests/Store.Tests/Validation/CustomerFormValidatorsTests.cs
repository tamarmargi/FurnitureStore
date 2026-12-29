using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Catalog;
using Store.BL.Dtos.Leads;
using Store.BL.Dtos.Orders;
using Store.BL.Validation;

namespace Store.Tests.Validation;

/// <summary>בדיקות ה-Validators של הטפסים באתר (T-60): הקופה, הסל, טפסי הפניות וההשלמה בחיפוש.</summary>
public sealed class CustomerFormValidatorsTests
{
    private readonly CreateOrderRequestValidator _order = new();
    private readonly AddCartItemRequestValidator _addToCart = new();
    private readonly UpdateCartItemRequestValidator _updateCart = new();
    private readonly CreateLeadRequestValidator _lead = new();
    private readonly SuggestQueryValidator _suggest = new();

    /// <summary>טופס קופה תקין, עם השדות שאינם חובה ריקים.</summary>
    private static CreateOrderRequest Order() => new()
    {
        FirstName = "רחל",
        LastName = "כהן",
        Phone = "050-1234567",
        Email = "rachel@example.test",
        City = "בני ברק",
        Street = "רבי עקיבא 10",
        AcceptTerms = true,
    };

    /// <summary>טופס הקופה התקין עובר, גם בלי קומה והערות.</summary>
    [Fact]
    public void Order_ValidForm_Passes()
    {
        Assert.True(_order.Validate(Order()).IsValid);
    }

    /// <summary>כל שדה חובה ריק או ארוך מדי, טלפון לא ישראלי, מייל שגוי, קומה והערות ארוכות ותקנון שלא אושר נכשלים בשם השדה שלו.</summary>
    [Theory]
    [InlineData("FirstName", "empty")]
    [InlineData("FirstName", "long")]
    [InlineData("LastName", "empty")]
    [InlineData("LastName", "long")]
    [InlineData("City", "empty")]
    [InlineData("City", "long")]
    [InlineData("Street", "empty")]
    [InlineData("Street", "long")]
    [InlineData("Phone", "empty")]
    [InlineData("Phone", "invalid")]
    [InlineData("Email", "empty")]
    [InlineData("Email", "invalid")]
    [InlineData("Floor", "long")]
    [InlineData("DeliveryNotes", "long")]
    [InlineData("AcceptTerms", "false")]
    public void Order_InvalidField_FailsOnThatField(string field, string problem)
    {
        var request = Order();
        switch (field, problem)
        {
            case ("FirstName", "empty"): request.FirstName = "   "; break;
            case ("FirstName", _): request.FirstName = new string('א', 101); break;
            case ("LastName", "empty"): request.LastName = ""; break;
            case ("LastName", _): request.LastName = new string('א', 101); break;
            case ("City", "empty"): request.City = " "; break;
            case ("City", _): request.City = new string('א', 101); break;
            case ("Street", "empty"): request.Street = " "; break;
            case ("Street", _): request.Street = new string('א', 201); break;
            case ("Phone", "empty"): request.Phone = ""; break;
            case ("Phone", _): request.Phone = "12345"; break;
            case ("Email", "empty"): request.Email = ""; break;
            case ("Email", _): request.Email = "not-an-email"; break;
            case ("Floor", _): request.Floor = new string('1', 21); break;
            case ("DeliveryNotes", _): request.DeliveryNotes = new string('א', 501); break;
            case ("AcceptTerms", _): request.AcceptTerms = false; break;
        }

        var result = _order.Validate(request);

        Assert.False(result.IsValid);
        Assert.All(result.Errors, e => Assert.Equal(field, e.PropertyName));
    }

    /// <summary>כמות בסל: 1 ו-99 עוברים, 0, מספר שלילי ו-100 נכשלים, בהוספה ובשינוי כמות.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(99, true)]
    [InlineData(0, false)]
    [InlineData(-3, false)]
    [InlineData(100, false)]
    public void Cart_Quantity(int quantity, bool valid)
    {
        Assert.Equal(valid, _addToCart.Validate(new AddCartItemRequest { VariantId = 7, Quantity = quantity }).IsValid);
        Assert.Equal(valid, _updateCart.Validate(new UpdateCartItemRequest { Quantity = quantity }).IsValid);
    }

    /// <summary>הוספה לסל בלי וריאציה, או עם יותר מ-20 תוספות או אפשרויות, נכשלת; בדיוק 20 עובר.</summary>
    [Fact]
    public void Cart_VariantAndSelectionLimits()
    {
        var twenty = Enumerable.Range(1, 20).ToList();
        var many = Enumerable.Range(1, 21).ToList();

        Assert.True(_addToCart.Validate(new AddCartItemRequest { VariantId = 7, AddonIds = twenty, PriceOptionIds = twenty }).IsValid);
        Assert.Contains(_addToCart.Validate(new AddCartItemRequest { VariantId = 0 }).Errors, e => e.PropertyName == "VariantId");
        Assert.Contains(_addToCart.Validate(new AddCartItemRequest { VariantId = 7, AddonIds = many }).Errors,
            e => e.PropertyName == "AddonIds");
        Assert.Contains(_addToCart.Validate(new AddCartItemRequest { VariantId = 7, PriceOptionIds = many }).Errors,
            e => e.PropertyName == "PriceOptionIds");
    }

    /// <summary>רשימה שנשלחה כ-null ב-JSON נכשלת בשם השדה (400), ולא זורקת חריגה (500).</summary>
    [Fact]
    public void Cart_NullLists_FailWithoutException()
    {
        var result = _addToCart.Validate(new AddCartItemRequest { VariantId = 7, AddonIds = null!, PriceOptionIds = null! });

        Assert.Equal(["AddonIds", "PriceOptionIds"], result.Errors.Select(e => e.PropertyName).Order());
    }

    /// <summary>פנייה בסיסית תקינה מכל סוג: שאלה על מוצר, הצעת מחיר עם עיר, וצור קשר בלי מוצר.</summary>
    private static CreateLeadRequest Lead(string type) => new()
    {
        Type = type,
        ProductId = type == LeadTypes.Contact ? null : 12,
        Name = "שרה לוי",
        Email = "sara@example.test",
        Message = type == LeadTypes.Quote ? null : "האם יש במלאי?",
        City = type == LeadTypes.Quote ? "ירושלים" : null,
        Consent = true,
    };

    /// <summary>כל אחד משלושת סוגי הפניות עובר כשהוא מלא כנדרש, גם בלי טלפון.</summary>
    [Theory]
    [InlineData(LeadTypes.Question)]
    [InlineData(LeadTypes.Quote)]
    [InlineData(LeadTypes.Contact)]
    public void Lead_ValidByType_Passes(string type)
    {
        Assert.True(_lead.Validate(Lead(type)).IsValid);
    }

    /// <summary>הכללים לפי הסוג: שאלה בלי טקסט או בלי מוצר, הצעת מחיר בלי עיר או בלי מוצר, צור קשר עם מוצר או בלי הודעה, וסוג לא מוכר נכשלים.</summary>
    [Fact]
    public void Lead_RulesByType()
    {
        Assert.Contains(_lead.Validate(Lead(LeadTypes.Question) with { Message = " " }).Errors, e => e.PropertyName == "Message");
        Assert.Contains(_lead.Validate(Lead(LeadTypes.Question) with { ProductId = null }).Errors, e => e.PropertyName == "ProductId");
        Assert.Contains(_lead.Validate(Lead(LeadTypes.Quote) with { City = "" }).Errors, e => e.PropertyName == "City");
        Assert.Contains(_lead.Validate(Lead(LeadTypes.Quote) with { ProductId = null }).Errors, e => e.PropertyName == "ProductId");
        Assert.Contains(_lead.Validate(Lead(LeadTypes.Contact) with { ProductId = 12 }).Errors, e => e.PropertyName == "ProductId");
        Assert.Contains(_lead.Validate(Lead(LeadTypes.Contact) with { Message = null }).Errors, e => e.PropertyName == "Message");
        Assert.Contains(_lead.Validate(Lead(LeadTypes.Contact) with { Type = "complaint" }).Errors, e => e.PropertyName == "Type");
    }

    /// <summary>שדות משותפים: שם, מייל ואישור יצירת קשר חובה; טלפון ריק מותר, וטלפון שגוי נכשל.</summary>
    [Fact]
    public void Lead_CommonFields()
    {
        var lead = Lead(LeadTypes.Contact);

        Assert.True(_lead.Validate(lead with { Phone = "03-1234567" }).IsValid);
        Assert.Contains(_lead.Validate(lead with { Phone = "123" }).Errors, e => e.PropertyName == "Phone");
        Assert.Contains(_lead.Validate(lead with { Name = "" }).Errors, e => e.PropertyName == "Name");
        Assert.Contains(_lead.Validate(lead with { Email = null }).Errors, e => e.PropertyName == "Email");
        Assert.Contains(_lead.Validate(lead with { Email = "sara" }).Errors, e => e.PropertyName == "Email");
        Assert.Contains(_lead.Validate(lead with { Consent = false }).Errors, e => e.PropertyName == "Consent");
        Assert.Contains(_lead.Validate(lead with { Message = new string('א', CreateLeadRequestValidator.MaxMessageLength + 1) }).Errors,
            e => e.PropertyName == "Message");
    }

    /// <summary>
    /// הבחירות מעמוד המוצר: עד 10, כל אחת עד 100 תווים, בלי שם ריק או כפול, באורך כולל שנכנס לעמודה, ורק בפנייה על מוצר.
    /// כל מקרה נבדק לפי ההודעה שלו, כדי שכלל אחר לא יכסה עליו.
    /// </summary>
    [Fact]
    public void Lead_Options()
    {
        var question = Lead(LeadTypes.Question);
        Dictionary<string, string> Options(int count, int length = 4) =>
            Enumerable.Range(1, count).ToDictionary(i => $"{i:D2}".PadRight(length, 'א'), _ => new string('ב', length));
        void Fails(CreateLeadRequest request, string message) =>
            Assert.Contains(_lead.Validate(request).Errors, e => e.PropertyName == "Options" && e.ErrorMessage == message);

        Assert.True(_lead.Validate(question with { Options = Options(CreateLeadRequestValidator.MaxOptions) }).IsValid);
        Fails(question with { Options = Options(CreateLeadRequestValidator.MaxOptions + 1) }, "עד 10 בחירות.");
        Fails(question with { Options = new() { ["צבע"] = new string('א', 101) } }, "כל בחירה עד 100 תווים.");
        Fails(question with { Options = new() { [" "] = "אפור" } }, "שם בחירה ריק או כפול.");
        Fails(question with { Options = new() { ["צבע"] = "אפור", ["צבע "] = "לבן" } }, "שם בחירה ריק או כפול.");
        Fails(question with { Options = Options(CreateLeadRequestValidator.MaxOptions, CreateLeadRequestValidator.MaxOptionLength) },
            "הבחירות ארוכות מדי.");
        Fails(Lead(LeadTypes.Contact) with { Options = new() { ["צבע"] = "אפור" } }, "בחירות נשלחות רק עם מוצר.");
    }

    /// <summary>השלמה בחיפוש: לפחות 2 תווים אחרי חיתוך רווחים, עד 100, ולפחות אות או ספרה.</summary>
    [Theory]
    [InlineData("ספ", true)]
    [InlineData("160", true)]
    [InlineData("ס", false)]
    [InlineData("  ס  ", false)]
    [InlineData(null, false)]
    [InlineData("--", false)]
    public void Suggest_Text(string? text, bool valid)
    {
        Assert.Equal(valid, _suggest.Validate(new SuggestQuery { Q = text }).IsValid);
    }

    /// <summary>טקסט השלמה של 100 תווים עובר, ו-101 נכשל.</summary>
    [Fact]
    public void Suggest_MaxLength()
    {
        Assert.True(_suggest.Validate(new SuggestQuery { Q = new string('א', 100) }).IsValid);
        Assert.False(_suggest.Validate(new SuggestQuery { Q = new string('א', 101) }).IsValid);
    }
}
