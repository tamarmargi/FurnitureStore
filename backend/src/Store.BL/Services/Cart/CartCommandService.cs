using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Domain;
using Store.BL.Dtos.Cart;
using Store.BL.Results;
using Store.BL.Services.Catalog;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;
using CartEntity = Store.DAL.Entities.Cart;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.BL.Services.Cart;

/// <summary>שינויים בסל: הוספה, שינוי כמות, הסרה, ריקון, איחוד סל האורח בהתחברות, ומחיקת סלי אורח ישנים.</summary>
public interface ICartCommandService
{
    /// <summary>
    /// מוסיף פריט, או מגדיל את הכמות כשאותו מוצר עם אותן בחירות כבר בסל. בחירות לא תקינות זורקות ValidationException.
    /// </summary>
    Task<CartCommandResult> AddItemAsync(CartOwner owner, AddCartItemRequest request, CancellationToken ct);

    /// <summary>משנה את הכמות בשורה, בגבולות המלאי.</summary>
    Task<CartCommandResult> UpdateQuantityAsync(CartOwner owner, int itemId, UpdateCartItemRequest request, CancellationToken ct);

    /// <summary>מסיר שורה מהסל.</summary>
    Task<CartCommandResult> RemoveItemAsync(CartOwner owner, int itemId, CancellationToken ct);

    /// <summary>
    /// מזין קוד קופון בסל (F32, D41) במקום קופון קודם. קוד שלא קיים, לא פעיל או לא בתוקף = CouponRejected (באותה הודעה).
    /// מכסה והתאמה לסל (מינימום, מבצעים, קטגוריה) נבדקות בכל חישוב של הסל, ומוצגות בו.
    /// </summary>
    Task<CartCommandResult> ApplyCouponAsync(CartOwner owner, ApplyCouponRequest request, CancellationToken ct);

    /// <summary>מסיר את הקופון מהסל. בלי קופון או בלי סל: הסל כמו שהוא.</summary>
    Task<CartCommandResult> RemoveCouponAsync(CartOwner owner, CancellationToken ct);

    /// <summary>מרוקן את הסל. מחזיר סל ריק גם כשלא היה סל.</summary>
    Task<CartDto> ClearAsync(CartOwner owner, CancellationToken ct);

    /// <summary>
    /// מעביר את סל האורח למשתמש שהתחבר. אותו מוצר עם אותן בחירות בשני הסלים: נשארת הכמות הגדולה. סל האורח נמחק.
    /// true כשהסל של המשתמש כבר הכיל פריטים לפני האיחוד, כלומר הסל השתנה ממה שהלקוח ראה כאורח.
    /// </summary>
    Task<bool> MergeGuestCartAsync(int userId, Guid guestToken, CancellationToken ct);

    /// <summary>מוחק סלי אורח שלא השתנו 30 יום. מחזיר כמה נמחקו.</summary>
    Task<int> DeleteExpiredGuestCartsAsync(CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository. כל פעולה מחזירה את הסל המעודכן עם מחירים שחושבו מחדש.</summary>
public sealed class CartCommandService(
    ICartRepository carts,
    ICouponRepository coupons,
    ICartQueryService query,
    ICatalogQueryService catalog,
    IValidator<AddCartItemRequest> addValidator,
    IValidator<UpdateCartItemRequest> updateValidator,
    ILogger<CartCommandService> logger) : ICartCommandService
{
    private const int MaxAttempts = 3;

    /// <summary>
    /// הסדר: קלט, מוצר מוצג, בחירות תקינות, מלאי, ורק אז יצירת הסל (כך שבקשה שנכשלה לא יוצרת סל ריק).
    /// המלאי נבדק על סך הכמות של הווריאציה בכל השורות בסל.
    /// </summary>
    public async Task<CartCommandResult> AddItemAsync(CartOwner owner, AddCartItemRequest request, CancellationToken ct)
    {
        await addValidator.EnsureValidAsync(request, ct);
        return await RetryOnConflictAsync(() => TryAddItemAsync(owner, request, ct));
    }

    /// <summary>
    /// ניסיון אחד של הוספה. null = התנגשות עם בקשה מקבילה, והפעולה תרוץ שוב על נתונים טריים. AccountGone כשהחשבון של
    /// העוגייה נמחק במכשיר אחר (D81).
    /// </summary>
    private async Task<CartCommandResult?> TryAddItemAsync(CartOwner owner, AddCartItemRequest request, CancellationToken ct)
    {
        var variant = (await carts.GetVariantsAsync([request.VariantId], ct)).SingleOrDefault();
        var visible = await CartQueryService.VisibleCategoryIdsAsync(catalog, ct);
        if (variant is null || !CartPricing.IsSellable(variant, visible))
        {
            return new CartCommandResult.ProductUnavailable();
        }

        if (CartPricing.FindSelectionError(variant, request.AddonIds, request.PriceOptionIds) is { } error)
        {
            throw new ValidationException(error.Field, error.Message);
        }

        if (!variant.IsPurchasable)
        {
            return new CartCommandResult.OutOfStock();
        }

        var cart = await FindCartAsync(owner, ct);
        if (cart is null)
        {
            // A deleted account's cart is gone too; creating one would fail on the foreign key (D81).
            if (owner.UserId is { } userId && !await carts.UserExistsAsync(userId, ct))
            {
                return new CartCommandResult.AccountGone();
            }

            cart = NewCart(owner);
        }

        var addonIds = request.AddonIds.Order().ToList();
        var priceOptionIds = request.PriceOptionIds.Order().ToList();
        var line = cart.Items.FirstOrDefault(i => i.VariantId == variant.VariantId
                                                  && i.AddonIds.SequenceEqual(addonIds)
                                                  && i.PriceOptionIds.SequenceEqual(priceOptionIds));

        var quantity = (line?.Quantity ?? 0) + request.Quantity;
        if (quantity > CartLimits.MaxQuantity)
        {
            throw new ValidationException(nameof(AddCartItemRequest.Quantity),
                $"אפשר להזמין עד {CartLimits.MaxQuantity} יחידות מכל פריט.");
        }

        if (line is null && cart.Items.Count >= CartLimits.MaxLines)
        {
            throw new ValidationException(nameof(AddCartItemRequest.VariantId),
                $"בסל יש כבר {CartLimits.MaxLines} פריטים שונים, וזה המקסימום.");
        }

        if (!HasStockFor(cart, variant, line, quantity))
        {
            return new CartCommandResult.OutOfStock();
        }

        if (line is null)
        {
            cart.Items.Add(new CartItem
            {
                VariantId = variant.VariantId,
                Quantity = quantity,
                AddonIds = addonIds,
                PriceOptionIds = priceOptionIds,
                CreatedAt = DateTime.UtcNow,
            });
        }
        else
        {
            line.Quantity = quantity;
        }

        return await SaveAsync(cart, ct);
    }

    /// <summary>
    /// כמות חדשה בגבולות המלאי. בשורה שהמוצר שלה כבר לא זמין אפשר רק להסיר, לא לשנות כמות.
    /// </summary>
    public async Task<CartCommandResult> UpdateQuantityAsync(CartOwner owner, int itemId, UpdateCartItemRequest request,
        CancellationToken ct)
    {
        await updateValidator.EnsureValidAsync(request, ct);
        return await RetryOnConflictAsync(() => TryUpdateQuantityAsync(owner, itemId, request, ct));
    }

    /// <summary>ניסיון אחד של שינוי כמות. null = התנגשות.</summary>
    private async Task<CartCommandResult?> TryUpdateQuantityAsync(CartOwner owner, int itemId, UpdateCartItemRequest request,
        CancellationToken ct)
    {
        var cart = await FindCartAsync(owner, ct);
        var line = cart?.Items.FirstOrDefault(i => i.Id == itemId);
        if (cart is null || line is null)
        {
            return new CartCommandResult.ItemNotFound();
        }

        var variant = (await carts.GetVariantsAsync([line.VariantId], ct)).SingleOrDefault();
        var visible = await CartQueryService.VisibleCategoryIdsAsync(catalog, ct);
        if (variant is null || !CartPricing.IsSellable(variant, visible))
        {
            return new CartCommandResult.ProductUnavailable();
        }

        if (!variant.IsPurchasable || !HasStockFor(cart, variant, line, request.Quantity))
        {
            return new CartCommandResult.OutOfStock();
        }

        line.Quantity = request.Quantity;
        return await SaveAsync(cart, ct);
    }

    /// <summary>מסיר את השורה. שורה שלא שייכת לסל של הלקוח = ItemNotFound, בלי לגלות שהיא קיימת בסל אחר.</summary>
    public Task<CartCommandResult> RemoveItemAsync(CartOwner owner, int itemId, CancellationToken ct) =>
        RetryOnConflictAsync(() => TryRemoveItemAsync(owner, itemId, ct));

    /// <summary>ניסיון אחד של הסרה. null = התנגשות.</summary>
    private async Task<CartCommandResult?> TryRemoveItemAsync(CartOwner owner, int itemId, CancellationToken ct)
    {
        var cart = await FindCartAsync(owner, ct);
        var line = cart?.Items.FirstOrDefault(i => i.Id == itemId);
        if (cart is null || line is null)
        {
            return new CartCommandResult.ItemNotFound();
        }

        cart.Items.Remove(line);
        return await SaveAsync(cart, ct);
    }

    /// <summary>
    /// הקוד מנורמל (אותיות גדולות). קופון נשמר רק בסל שיש בו פריטים, כדי לא ליצור סל ריק בשבילו. בלוג רק המזהה, לא הקוד.
    /// </summary>
    public async Task<CartCommandResult> ApplyCouponAsync(CartOwner owner, ApplyCouponRequest request, CancellationToken ct)
    {
        var code = CouponRules.NormalizeCode(request.Code);
        if (code.Length is 0 or > 50)
        {
            throw new Exceptions.ValidationException(nameof(request.Code), "יש להזין קוד קופון.");
        }

        // אותה תשובה לקוד שלא קיים ולקוד מושבת או לא בתוקף, כדי שאי אפשר יהיה לגלות אילו קודים קיימים. מכסה שנוצלה
        // נבדקת בחישוב הסל, שלא סופר את ההזמנות הממתינות של הסל עצמו.
        var coupon = await coupons.FindByCodeAsync(code, ct);
        if (coupon is null || CouponRules.Availability(coupon, DateTime.UtcNow) is { } issue && issue != CouponRules.Exhausted)
        {
            return new CartCommandResult.CouponRejected("קוד הקופון אינו תקף.");
        }

        return await RetryOnConflictAsync(async () =>
        {
            var cart = await FindCartAsync(owner, ct);
            if (cart is null || cart.Items.Count == 0)
            {
                return new CartCommandResult.CouponRejected("הסל ריק. יש להוסיף מוצרים ואז להזין את הקופון.");
            }

            cart.CouponId = coupon.Id;
            var result = await SaveAsync(cart, ct);
            if (result is CartCommandResult.Success)
            {
                logger.LogInformation("Coupon {CouponId} applied to a cart", coupon.Id);
            }

            return result;
        });
    }

    /// <summary>מאפס את הקופון ושומר.</summary>
    public Task<CartCommandResult> RemoveCouponAsync(CartOwner owner, CancellationToken ct) =>
        RetryOnConflictAsync(async () =>
        {
            var cart = await FindCartAsync(owner, ct);
            if (cart is null || cart.CouponId is null)
            {
                return new CartCommandResult.Success(await query.GetAsync(owner, ct), cart?.AnonymousToken);
            }

            cart.CouponId = null;
            return await SaveAsync(cart, ct);
        });

    /// <summary>
    /// מוחק את הסל כולו. בהוספה הבאה נוצר סל חדש. התנגשות (הסל השתנה או נמחק במקביל) = ניסיון נוסף על הסל העדכני.
    /// </summary>
    public async Task<CartDto> ClearAsync(CartOwner owner, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (await FindCartAsync(owner, ct) is not { } cart)
            {
                break;
            }

            carts.Remove(cart);
            if (await carts.TrySaveChangesAsync(ct))
            {
                break;
            }
        }

        return await query.GetAsync(owner, ct);
    }

    /// <summary>
    /// בלי סל למשתמש: סל האורח פשוט עובר אליו. עם סל: כל שורה של האורח מתאחדת עם אותה שורה אצל המשתמש (הכמות הגדולה),
    /// או מתווספת. המלאי לא נבדק כאן; שורה שחורגת ממנו מסומנת בסל, והלקוח מתקן לפני התשלום.
    /// כמה בקשות במקביל אחרי ההתחברות: הראשונה מאחדת, והשאר נכשלות בהתנגשות, טוענות מחדש, ומוצאות שסל האורח כבר
    /// לא קיים. כך אין שורות כפולות.
    /// </summary>
    public async Task<bool> MergeGuestCartAsync(int userId, Guid guestToken, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (await TryMergeGuestCartAsync(userId, guestToken, ct) is { } mergedIntoExisting)
            {
                return mergedIntoExisting;
            }
        }

        logger.LogWarning("Guest cart merge for user {UserId} kept conflicting; the guest cart was left as is", userId);
        return false;
    }

    /// <summary>
    /// ניסיון אחד של איחוד. null = התנגשות; true = שורות האורח אוחדו לסל של המשתמש שכבר היו בו פריטים;
    /// false = אין מה לאחד, סל האורח פשוט עבר למשתמש, או שהחשבון כבר נמחק (D81) וסל האורח נשאר כמו שהוא.
    /// </summary>
    private async Task<bool?> TryMergeGuestCartAsync(int userId, Guid guestToken, CancellationToken ct)
    {
        var guest = await carts.FindByGuestTokenAsync(guestToken, ct);
        if (guest is null)
        {
            return false;
        }

        var userCart = await carts.FindByUserAsync(userId, ct);
        var mergedIntoExisting = userCart is { Items.Count: > 0 } && guest.Items.Count > 0;
        if (userCart is null)
        {
            if (!await carts.UserExistsAsync(userId, ct))
            {
                // The account was deleted on another device (D81): the guest cart stays as it is.
                return false;
            }

            guest.UserId = userId;
            guest.AnonymousToken = null;
            guest.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            var dropped = 0;
            foreach (var item in guest.Items)
            {
                var same = userCart.Items.FirstOrDefault(i => i.VariantId == item.VariantId
                                                              && i.AddonIds.SequenceEqual(item.AddonIds)
                                                              && i.PriceOptionIds.SequenceEqual(item.PriceOptionIds));
                if (same is not null)
                {
                    same.Quantity = Math.Max(same.Quantity, item.Quantity);
                }
                else if (userCart.Items.Count < CartLimits.MaxLines)
                {
                    userCart.Items.Add(new CartItem
                    {
                        VariantId = item.VariantId,
                        Quantity = item.Quantity,
                        AddonIds = item.AddonIds,
                        PriceOptionIds = item.PriceOptionIds,
                        CreatedAt = item.CreatedAt,
                    });
                }
                else
                {
                    dropped++;
                }
            }

            if (dropped > 0)
            {
                logger.LogWarning("Cart of user {UserId} is full; {Count} guest cart lines were not merged", userId, dropped);
            }

            // קופון שהאורח הזין עובר לחשבון, אם בחשבון אין קופון; וההזמנות הממתינות של האורח עוברות לסל החשבון, כדי
            // שהזמנה חדשה תחליף אותן ותחזיר את השימוש בקופון (D41).
            userCart.CouponId ??= guest.CouponId;
            await carts.MovePendingOrdersAsync(guest.Id, userCart.Id, ct);
            userCart.UpdatedAt = DateTime.UtcNow;
            carts.Remove(guest);
        }

        if (!await carts.TrySaveChangesAsync(ct))
        {
            return null;
        }

        logger.LogInformation("Merged guest cart into the cart of user {UserId}", userId);
        return mergedIntoExisting;
    }

    /// <summary>מחיקה אחת במסד של כל סלי האורח שלא השתנו 30 יום.</summary>
    public async Task<int> DeleteExpiredGuestCartsAsync(CancellationToken ct)
    {
        var deleted = await carts.DeleteGuestCartsOlderThanAsync(DateTime.UtcNow - CartLimits.GuestCartLifetime, ct);
        if (deleted > 0)
        {
            logger.LogInformation("Deleted {Count} expired guest carts", deleted);
        }

        return deleted;
    }

    /// <summary>הסל הקיים של הלקוח לעדכון, לפי המשתמש או טוקן האורח. null אם אין.</summary>
    private async Task<CartEntity?> FindCartAsync(CartOwner owner, CancellationToken ct) => owner switch
    {
        { UserId: { } userId } => await carts.FindByUserAsync(userId, ct),
        { GuestToken: { } token } => await carts.FindByGuestTokenAsync(token, ct),
        _ => null,
    };

    /// <summary>סל חדש: למשתמש מחובר, או לאורח עם טוקן אקראי חדש (גם אם העוגייה הכילה טוקן של סל שכבר נמחק).</summary>
    private CartEntity NewCart(CartOwner owner)
    {
        var cart = owner.UserId is { } userId
            ? new CartEntity { UserId = userId }
            : new CartEntity { AnonymousToken = Guid.NewGuid() };
        carts.Add(cart);
        return cart;
    }

    /// <summary>במוצר עם מעקב מלאי: הכמות החדשה בשורה ועוד שאר השורות של אותה וריאציה לא עוברות את המלאי.</summary>
    private static bool HasStockFor(CartEntity cart, CartVariantRow variant, CartItem? line, int quantity)
    {
        if (variant.Stock is not { } stock)
        {
            return true;
        }

        var otherLines = cart.Items.Where(i => i.VariantId == variant.VariantId && !ReferenceEquals(i, line)).Sum(i => i.Quantity);
        return otherLines + quantity <= stock;
    }

    /// <summary>
    /// מריץ ניסיון עד MaxAttempts פעמים, כל עוד הוא מחזיר null (התנגשות עם בקשה מקבילה). כל ניסיון טוען את הסל מחדש,
    /// כך שלחיצה כפולה על "הוסף לסל" מאחדת את הכמות במקום ליצור שורה כפולה או להחזיר 500.
    /// </summary>
    private static async Task<CartCommandResult> RetryOnConflictAsync(Func<Task<CartCommandResult?>> attempt)
    {
        for (var i = 1; i <= MaxAttempts; i++)
        {
            if (await attempt() is { } result)
            {
                return result;
            }
        }

        return new CartCommandResult.Conflict();
    }

    /// <summary>
    /// שומר ומחזיר את הסל המחושב. תאריך השינוי מתעדכן תמיד, ולכן שורת הסל משתנה בכל פעולה וה-RowVersion שלה נבדק:
    /// בקשה מקבילה שקראה את הסל לפני כן נכשלת. null = התנגשות. מהתאריך נספרים 30 הימים של סל אורח.
    /// </summary>
    private async Task<CartCommandResult?> SaveAsync(CartEntity cart, CancellationToken ct)
    {
        cart.UpdatedAt = DateTime.UtcNow;
        if (!await carts.TrySaveChangesAsync(ct))
        {
            return null;
        }

        var owner = new CartOwner(cart.UserId, cart.AnonymousToken);
        return new CartCommandResult.Success(await query.GetAsync(owner, ct), cart.AnonymousToken);
    }
}
