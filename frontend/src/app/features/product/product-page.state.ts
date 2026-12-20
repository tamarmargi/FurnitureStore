import { isPlatformServer } from '@angular/common';
import {
  computed,
  DestroyRef,
  inject,
  Injectable,
  PLATFORM_ID,
  RESPONSE_INIT,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, EMPTY, map, of, Subscription, switchMap } from 'rxjs';
import { ApiError } from '../../core/api-error';
import { TransferCache } from '../../core/transfer-cached';
import { ProductDetails, ProductNotFoundBody } from '../../models/product-details.model';
import { ProductCard } from '../../models/product.model';
import { ProductsApiService } from '../../services/products-api.service';
import { CartState } from '../cart/cart.state';
import {
  cheapestVariant,
  defaultPriceOptions,
  findVariant,
  leadOptionsOf,
  Selection,
  selectionOf,
  selectOption,
  unitPrice,
} from './variant-selection';

export type ProductStatus = 'loading' | 'ready' | 'notFound' | 'error';
export type AddStatus = 'idle' | 'adding' | 'added' | 'error';

/** Made-to-order lines can be up to 99 (D26); stock lines are checked by the server (409). */
export const MAX_QUANTITY = 99;

/**
 * The product page (T-23, R3): loads the product by its address, keeps the customer's choices (variant, price
 * options, add-ons, quantity) and adds the line to the cart. The cheapest variant that can be bought is chosen at
 * first (D51). Prices shown are the server's numbers added up; the cart and checkout price everything again on the
 * server. An old address (renamed product) moves to the current one with 301.
 */
@Injectable()
export class ProductPageState {
  private readonly api = inject(ProductsApiService);
  private readonly cart = inject(CartState);
  private readonly transfer = inject(TransferCache);
  private readonly router = inject(Router);
  private readonly response = inject(RESPONSE_INIT, { optional: true });
  private readonly isServer = isPlatformServer(inject(PLATFORM_ID));
  private addSub: Subscription | null = null;

  readonly status = signal<ProductStatus>('loading');
  readonly product = signal<ProductDetails | null>(null);
  readonly similar = signal<ProductCard[]>([]);

  readonly selection = signal<Selection>({});
  readonly priceOptions = signal<Selection>({});
  readonly addonIds = signal<number[]>([]);
  readonly quantity = signal(1);
  readonly addStatus = signal<AddStatus>('idle');
  readonly addError = signal<string | null>(null);

  readonly variant = computed(() => {
    const p = this.product();
    if (!p) return null;
    if (!p.variantAttributes.length) return p.variants[0] ?? null;
    return findVariant(p.variants, p.variantAttributes, this.selection());
  });

  readonly price = computed(() => {
    const p = this.product();
    return p
      ? unitPrice(this.variant(), p.priceOptions, this.priceOptions(), p.addons, this.addonIds())
      : null;
  });

  /** The price before the sale, with the same options and add-ons, when the chosen variant is on sale. */
  readonly regularPrice = computed(() => {
    const variant = this.variant();
    const price = this.price();
    return variant?.savings && price !== null ? price + variant.savings : null;
  });

  readonly canBuy = computed(() => {
    const p = this.product();
    const v = this.variant();
    return !!p && !p.isPriceOnRequest && !!v?.isAvailable && v.price !== null;
  });

  readonly leadTime = computed(() => {
    const p = this.product();
    const v = this.variant();
    const min = v?.leadTimeMinDays ?? p?.leadTimeMinDays ?? null;
    const max = v?.leadTimeMaxDays ?? p?.leadTimeMaxDays ?? null;
    return min === null && max === null ? null : { min, max };
  });

  /** The current choices, sent with a question or a quote request so the store knows what it is about (T-25). */
  readonly leadOptions = computed(() => {
    const p = this.product();
    return p
      ? leadOptionsOf(
          p.variantAttributes,
          this.selection(),
          p.priceOptions,
          this.priceOptions(),
          p.addons,
          this.addonIds(),
        )
      : {};
  });

  /** The colour chosen (the first variant attribute with images of its own), so the gallery can show its photo. */
  readonly imageOptionId = computed(() => {
    const p = this.product();
    if (!p) return null;
    const withImages = new Set(p.images.map((i) => i.optionId).filter((id) => id !== null));
    return Object.values(this.selection()).find((id) => withImages.has(id)) ?? null;
  });

  /** טוען את המוצר בכל פעם שה-Slug בכתובת משתנה, ומבטל טעינה קודמת שעוד רצה. */
  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(
        map((params) => params.get('slug') ?? ''),
        switchMap((slug) => {
          // Arriving at the current address after a redirect: the product is already here.
          if (slug === this.product()?.slug) return EMPTY;
          this.status.set('loading');
          return this.transfer.wrap(`product:${slug}`, this.api.getProduct(slug)).pipe(
            map((product) => ({ slug, product, error: null as unknown })),
            catchError((error: unknown) => of({ slug, product: null, error })),
          );
        }),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(({ slug, product, error }) =>
        product ? this.show(slug, product) : this.fail(error),
      );
    inject(DestroyRef).onDestroy(() => this.addSub?.unsubscribe());
  }

  /** בוחר ערך במאפיין וריאציה (צבע, מידה); כשהצירוף לא זמין עובר לצירוף זמין קרוב. */
  choose(attributeId: number, optionId: number): void {
    const p = this.product();
    if (!p) return;
    this.selection.set(
      selectOption(p.variants, p.variantAttributes, this.selection(), attributeId, optionId),
    );
    this.resetAdded();
  }

  /** בוחר ערך באפשרות מחיר (למשל ידיות). */
  choosePriceOption(attributeId: number, optionId: number): void {
    this.priceOptions.update((current) => ({ ...current, [attributeId]: optionId }));
    this.resetAdded();
  }

  /** מסמן או מבטל תוספת (למשל פינוי רהיט ישן). */
  toggleAddon(addonId: number): void {
    this.addonIds.update((ids) =>
      ids.includes(addonId) ? ids.filter((id) => id !== addonId) : [...ids, addonId],
    );
    this.resetAdded();
  }

  /** קובע כמות בין 1 ל-99. */
  setQuantity(quantity: number): void {
    this.quantity.set(Math.min(Math.max(Math.round(quantity) || 1, 1), MAX_QUANTITY));
  }

  /** מוסיף את הבחירה לסל: השרת מחשב את המחיר, ומונה הסל בכותרת מתעדכן מהתשובה. */
  addToCart(): void {
    const variant = this.variant();
    const p = this.product();
    if (!variant || !p || !this.canBuy() || this.addStatus() === 'adding') return;
    this.addStatus.set('adding');
    this.addError.set(null);
    this.addSub = this.cart
      .add({
        variantId: variant.id,
        quantity: this.quantity(),
        priceOptionIds: Object.values(this.priceOptions()),
        addonIds: this.addonIds(),
      })
      .subscribe({
        next: () => {
          this.addStatus.set('added');
          // The side window shows what was added, with "לסל" and "להמשך הזמנה" (D52).
          this.cart.openDrawer(true);
        },
        error: (error: unknown) => {
          this.addStatus.set('error');
          this.addError.set(
            error instanceof ApiError ? error.title : 'לא הצלחנו להוסיף לסל. נסו שוב.',
          );
        },
      });
  }

  /** מציג מוצר שנטען, ומעביר לכתובת הנוכחית כשהגיעו מ-Slug ישן (301). */
  private show(requestedSlug: string, product: ProductDetails): void {
    if (product.slug !== requestedSlug) {
      this.redirect(`/product/${encodeURIComponent(product.slug)}`);
    }
    this.product.set(product);
    const first = cheapestVariant(product.variants);
    this.selection.set(first ? selectionOf(first, product.variantAttributes) : {});
    this.priceOptions.set(defaultPriceOptions(product.priceOptions));
    this.addonIds.set([]);
    this.quantity.set(1);
    this.resetAdded();
    this.status.set('ready');
  }

  /**
   * מוצר שנמחק עובר בהפניה לקטגוריה שלו; מוצר שלא נמצא (404) מוצג עם מוצרים דומים; כל שגיאה אחרת היא שגיאה זמנית,
   * ובשרת היא עונה 503 כדי שמנועי חיפוש לא ישמרו את דף השגיאה במקום המוצר.
   */
  private fail(error: unknown): void {
    this.product.set(null);
    if (error instanceof ApiError && error.status === 404) {
      const body = error.body as ProductNotFoundBody | null;
      if (body?.movedTo?.startsWith('/') && !body.movedTo.startsWith('//')) {
        this.redirect(body.movedTo);
        return;
      }
      this.similar.set(body?.similarProducts ?? []);
      this.status.set('notFound');
    } else {
      if (this.response) this.response.status = 503;
      this.status.set('error');
    }
  }

  /**
   * עובר לכתובת אחרת באתר. בשרת מסמן 301, ו-Angular SSR עונה הפניה קבועה כשהכתובת משתנה בזמן הרינדור (בלי גוף,
   * והכותרות האחרות נשמרות); בדפדפן מחליף את הכתובת בלי רשומה חדשה בהיסטוריה.
   */
  private redirect(url: string): void {
    if (this.isServer && this.response) this.response.status = 301;
    this.router.navigateByUrl(url, { replaceUrl: true });
  }

  /** מסתיר את הודעת "נוסף לסל" כשהלקוח משנה בחירה. */
  private resetAdded(): void {
    if (this.addStatus() !== 'adding') {
      this.addStatus.set('idle');
      this.addError.set(null);
    }
  }
}
