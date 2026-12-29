import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  computed,
  Component,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  PLATFORM_ID,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { debounceTime } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { AuthService } from '../../../../core/auth.service';
import { LayoutState } from '../../../../core/layout/layout.state';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { Cart } from '../../../../models/cart.model';
import { AccountProfile, Checkout, CreateOrderRequest, PaymentRequest } from '../../../../models/order.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { OrdersApiService } from '../../../../services/orders-api.service';
import { emailLike, formFieldOf, israeliPhone, notBlank } from '../../../../shared/validators';
import { CartState } from '../../../cart/cart.state';
import {
  cartKeyOf,
  CheckoutDraft,
  clearCheckoutDraft,
  clearPendingCheckout,
  loadCheckoutDraft,
  loadPendingCheckout,
  saveCheckoutDraft,
  savePendingCheckout,
  splitFullName,
} from '../../checkout-draft';
import { CheckoutSummary } from '../checkout-summary/checkout-summary';
import { PaymentStep } from '../payment-step/payment-step';

/** Field lengths, the same as the server's (CreateOrderRequestValidator). */
export const CHECKOUT_LIMITS = {
  name: 100,
  email: 256,
  city: 100,
  street: 200,
  floor: 20,
  notes: 500,
} as const;

type FieldName = keyof CreateOrderRequest;

/** The address fields: filled from the account only together, never mixed with an address the customer typed. */
const ADDRESS_FIELDS = ['city', 'street', 'floor', 'deliveryNotes'] as const;

/** The same texts as the server's (CreateOrderRequestValidator, AccountRules.ValidEmail). */
const MESSAGES: Record<FieldName, Record<string, string>> = {
  firstName: { required: 'יש להזין שם פרטי.', maxlength: 'השדה שם פרטי ארוך מדי.' },
  lastName: { required: 'יש להזין שם משפחה.', maxlength: 'השדה שם משפחה ארוך מדי.' },
  phone: { required: 'יש להזין טלפון נייד.', phone: 'יש להזין מספר טלפון תקין.' },
  email: {
    required: 'יש להזין כתובת מייל.',
    email: 'כתובת המייל אינה תקינה.',
    maxlength: 'כתובת המייל ארוכה מדי.',
  },
  city: { required: 'יש להזין עיר.', maxlength: 'השדה עיר ארוך מדי.' },
  street: { required: 'יש להזין רחוב ומספר.', maxlength: 'השדה רחוב ומספר ארוך מדי.' },
  floor: { maxlength: 'הקומה ארוכה מדי.' },
  hasElevator: {},
  deliveryNotes: { maxlength: `ההערות למוביל ארוכות מדי (עד ${CHECKOUT_LIMITS.notes} תווים).` },
  acceptTerms: { required: 'יש לאשר את התקנון ומדיניות הביטולים.' },
};

/**
 * The checkout, /checkout (T-32 client, F16, D27, D55): step 2 "פרטים והובלה" — the customer's details and the
 * delivery address next to the order summary — then step 3 "תשלום" with the order number and the locked total. The
 * server prices the cart and locks the total; the browser never sends an amount. A signed-in customer's details fill
 * the empty fields, and the saved address only when no address was typed (D44); what the customer typed is kept for
 * this tab only, and the order waiting for payment survives a reload. When the cart changes after the order was made,
 * the page goes back to step 2. The Nedarim Plus payment window joins step 3 in T-33. Personal: browser only.
 */
@Component({
  selector: 'app-checkout-page',
  imports: [ReactiveFormsModule, RouterLink, PaymentStep, CheckoutSummary],
  templateUrl: './checkout-page.html',
  styleUrl: './checkout-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CheckoutPage {
  private readonly api = inject(OrdersApiService);
  private readonly accountApi = inject(AccountApiService);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly storage: Storage | null = isPlatformBrowser(inject(PLATFORM_ID))
    ? (inject(DOCUMENT).defaultView?.sessionStorage ?? null)
    : null;
  private profileFilled = false;
  /** The cart's lines when the waiting order was made: a change means the order no longer matches it. */
  private orderCartKey = '';

  protected readonly cart = inject(CartState);
  protected readonly links = SITE_LINKS;
  private readonly layout = inject(LayoutState);
  /** The terms and returns pages, linked only when they have content (D73). */
  protected readonly termsLink = computed(() => this.layout.pageLink('terms'));
  protected readonly returnsLink = computed(() => this.layout.pageLink('shipping-returns'));
  protected readonly limits = CHECKOUT_LIMITS;

  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly serverErrors = signal<Partial<Record<FieldName, string>>>({});
  protected readonly formError = signal<string | null>(null);
  /** The order made, waiting for payment: step 3. */
  protected readonly checkout = signal<Checkout | null>(null);
  /** The server locked a different total than the one shown (a price changed just before sending). */
  protected readonly priceChanged = signal(false);
  /** The server merged items from the account into the cart (409): sending waits until the customer checked it. */
  protected readonly cartChanged = signal(false);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    firstName: ['', [notBlank, Validators.maxLength(CHECKOUT_LIMITS.name)]],
    lastName: ['', [notBlank, Validators.maxLength(CHECKOUT_LIMITS.name)]],
    phone: ['', [notBlank, israeliPhone]],
    email: ['', [notBlank, emailLike, Validators.maxLength(CHECKOUT_LIMITS.email)]],
    city: ['', [notBlank, Validators.maxLength(CHECKOUT_LIMITS.city)]],
    street: ['', [notBlank, Validators.maxLength(CHECKOUT_LIMITS.street)]],
    floor: ['', [Validators.maxLength(CHECKOUT_LIMITS.floor)]],
    hasElevator: [false],
    deliveryNotes: ['', [Validators.maxLength(CHECKOUT_LIMITS.notes)]],
    acceptTerms: [false, [Validators.requiredTrue]],
  });

  /**
   * משחזר את ההזמנה שממתינה לתשלום או את מה שהוקלד בלשונית הזו, ושומר כל הקלדה. בדפדפן טוען את הסל מחדש (מחירים
   * ומלאי עדכניים) ובודק שההזמנה עוד ממתינה. כשהלקוח מחובר ממלא שדות ריקים מהחשבון, וכשהסל משתנה אחרי שההזמנה
   * נוצרה חוזר לשלב הפרטים.
   */
  constructor() {
    const pending = loadPendingCheckout(this.storage);
    if (pending) {
      this.checkout.set(pending.checkout);
      this.orderCartKey = pending.cartKey;
    }
    // The draft before the account details, so those only fill what the customer has not typed.
    const draft = loadCheckoutDraft(this.storage);
    if (draft) this.restoreDraft(draft);

    afterNextRender(() => {
      this.cart.refresh();
      if (pending) this.checkPendingOrder(pending.checkout.publicToken);
    });
    this.form.valueChanges
      .pipe(debounceTime(300), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => {
        if (this.checkout()) return;
        const { acceptTerms: _terms, ...typed } = this.form.getRawValue();
        saveCheckoutDraft(this.storage, typed);
      });
    effect(() => {
      if (this.auth.isSignedIn()) untracked(() => this.fillFromProfile());
    });
    effect(() => {
      const cart = this.cart.cart();
      if (!cart || this.cart.status() !== 'ready') return;
      untracked(() => {
        if (this.checkout() && cartKeyOf(cart) !== this.orderCartKey) this.cartChangedAfterOrder();
      });
    });
  }

  /** הודעת השגיאה של שדה: של השרת אם יש, אחרת של הבדיקה כאן (אחרי ניסיון שליחה או יציאה מהשדה). */
  protected errorOf(field: FieldName): string | null {
    const server = this.serverErrors()[field];
    if (server) return server;
    const control = this.form.controls[field];
    if (!control.errors || !(control.touched || this.submitted())) return null;
    const key = Object.keys(control.errors)[0];
    return MESSAGES[field][key] ?? MESSAGES[field]['required'] ?? 'השדה אינו תקין.';
  }

  /** מוחק את הודעת השרת על שדה כשהלקוח משנה אותו. */
  protected edited(field: FieldName): void {
    if (!this.serverErrors()[field]) return;
    this.serverErrors.update((errors) => ({ ...errors, [field]: undefined }));
  }

  /** הלקוח בדק את הסל שהתעדכן עם פריטים מהחשבון, ואפשר לשלוח שוב. */
  protected confirmCart(): void {
    this.cartChanged.set(false);
    this.formError.set(null);
  }

  /** חוזר מהתשלום לשלב הפרטים; שליחה חוזרת תבטל את ההזמנה הממתינה ותיצור חדשה (D27). */
  protected backToDetails(): void {
    this.leaveOrder();
    this.focus('h1');
  }

  /** חלון התשלום נפתח אחרי ניסיון חוזר: נשמר בהזמנה הממתינה, כדי שרענון יציג אותו שוב. */
  protected paymentOpened(payment: PaymentRequest): void {
    const checkout = this.checkout();
    if (!checkout) return;
    const updated = { ...checkout, payment };
    this.checkout.set(updated);
    savePendingCheckout(this.storage, { checkout: updated, cartKey: this.orderCartKey });
  }

  /**
   * חלון התשלום דיווח על תשלום מוצלח: שוכחים את ההזמנה הממתינה ועוברים לעמוד ההזמנה, שמחכה לאישור מהשרת
   * ("בעיבוד" ואז "תודה").
   */
  protected paymentDone(): void {
    const token = this.checkout()?.publicToken;
    if (!token) return;
    clearPendingCheckout(this.storage);
    void this.router.navigate(['/order', token]);
  }

  /** בודק את הטופס ושולח; אחרת מעביר את הפוקוס לשדה הראשון עם שגיאה. */
  protected submit(): void {
    if (this.sending() || this.cart.busy() || this.cartChanged()) return;
    this.submitted.set(true);
    if (this.form.invalid) {
      this.focus('[aria-invalid="true"]');
      return;
    }
    this.send();
  }

  /** יוצר את ההזמנה. בהצלחה עובר לשלב התשלום; בסירוב מציג את הודעות השרת, ומעדכן את הסל כשהשרת החזיר אותו. */
  private send(): void {
    const v = this.form.getRawValue();
    const request: CreateOrderRequest = {
      firstName: v.firstName.trim(),
      lastName: v.lastName.trim(),
      phone: v.phone.trim(),
      email: v.email.trim(),
      city: v.city.trim(),
      street: v.street.trim(),
      floor: v.floor.trim() || null,
      hasElevator: v.hasElevator,
      deliveryNotes: v.deliveryNotes.trim() || null,
      acceptTerms: v.acceptTerms,
    };
    const shown = this.cart.cart();
    this.sending.set(true);
    this.formError.set(null);
    this.serverErrors.set({});
    this.api.create(request).subscribe({
      next: (checkout) => {
        this.sending.set(false);
        this.orderCartKey = cartKeyOf(shown);
        this.priceChanged.set(!!shown && checkout.total !== shown.total);
        if (this.priceChanged()) this.cart.refresh();
        this.checkout.set(checkout);
        savePendingCheckout(this.storage, { checkout, cartKey: this.orderCartKey });
        clearCheckoutDraft(this.storage);
        this.focus('#payment-title');
      },
      error: (error: unknown) => {
        this.sending.set(false);
        this.showServerError(error);
      },
    });
  }

  /** מציג את סירוב השרת: הודעה לכל שדה, והודעה כללית (למשל סל שהשתנה, עם הסל המעודכן). */
  private showServerError(error: unknown): void {
    if (!(error instanceof ApiError)) {
      this.formError.set('לא הצלחנו ליצור את ההזמנה. נסו שוב.');
      return;
    }
    const byField: Partial<Record<FieldName, string>> = {};
    for (const [key, messages] of Object.entries(error.errors)) {
      const field = formFieldOf(key) as FieldName;
      if (field in this.form.controls && messages[0]) byField[field] = messages[0];
    }
    this.serverErrors.set(byField);
    if (error.status === 409) {
      const cart = (error.body as { cart?: Cart } | null)?.cart;
      if (cart) {
        this.cart.update(cart);
        // Items were added from the account: the customer looks before sending again.
        if (cart.canCheckout) this.cartChanged.set(true);
      } else {
        this.cart.refresh();
      }
    }
    this.formError.set(Object.keys(byField).length ? 'יש לתקן את השדות המסומנים.' : error.title);
    this.focus(Object.keys(byField).length ? '[aria-invalid="true"]' : '.form-error');
  }

  /** בודק שההזמנה ששוחזרה עוד ממתינה לתשלום; שולמה, בוטלה או לא קיימת — חוזרים לשלב הפרטים. */
  private checkPendingOrder(token: string): void {
    this.api.getStatus(token).subscribe({
      next: (status) => {
        if (status.phase !== 'Processing') this.leaveOrder();
      },
      error: (error: unknown) => {
        if (error instanceof ApiError && error.status === 404) this.leaveOrder();
      },
    });
  }

  /** הסל השתנה אחרי שההזמנה נוצרה: היא כבר לא מתאימה לו, אז חוזרים לפרטים ומבקשים לשלוח שוב. */
  private cartChangedAfterOrder(): void {
    this.leaveOrder();
    this.formError.set('הסל השתנה אחרי שההזמנה נשמרה. בדקו את הסל ושלחו שוב.');
  }

  /** שוכח את ההזמנה הממתינה ומציג שוב את טופס הפרטים. */
  private leaveOrder(): void {
    clearPendingCheckout(this.storage);
    this.checkout.set(null);
    this.priceChanged.set(false);
  }

  /** משחזר את מה שהלקוח הקליד בלשונית הזו (כולל הבחירה במעלית), בלי לשמור שוב. */
  private restoreDraft(draft: Partial<CheckoutDraft>): void {
    for (const [key, value] of Object.entries(draft) as [keyof CheckoutDraft, unknown][]) {
      const control = this.form.controls[key] as FormControl<unknown> | undefined;
      if (control && (typeof value === 'string' || typeof value === 'boolean')) {
        control.setValue(value, { emitEvent: false });
        if (key === 'hasElevator') control.markAsDirty();
      }
    }
  }

  /**
   * ממלא מהחשבון, פעם אחת: שם, טלפון ומייל בשדות שעוד ריקים, והכתובת השמורה כיחידה אחת — רק כשלא הוקלדה כתובת. בלי
   * לשמור בטיוטה, שבה נשמר רק מה שהלקוח עצמו הקליד.
   */
  private fillFromProfile(): void {
    if (this.profileFilled) return;
    this.profileFilled = true;
    this.accountApi.profile().subscribe({
      next: (profile) => this.applyProfile(profile),
      // Without the profile the customer simply types the details.
      error: () => undefined,
    });
  }

  /** מכניס את פרטי החשבון לטופס לפי הכללים של fillFromProfile. */
  private applyProfile(profile: AccountProfile): void {
    const c = this.form.controls;
    const { firstName, lastName } = splitFullName(profile.fullName);
    const fillIfEmpty = (control: FormControl<string>, value: string | null | undefined) => {
      if (value && !control.value.trim()) control.setValue(value, { emitEvent: false });
    };
    fillIfEmpty(c.firstName, firstName);
    fillIfEmpty(c.lastName, lastName);
    fillIfEmpty(c.phone, profile.phone);
    fillIfEmpty(c.email, profile.email);
    const address = profile.address;
    const typedAddress =
      ADDRESS_FIELDS.some((f) => c[f].value.trim()) || c.hasElevator.dirty;
    if (address && !typedAddress) {
      c.city.setValue(address.city, { emitEvent: false });
      c.street.setValue(address.street, { emitEvent: false });
      c.floor.setValue(address.floor ?? '', { emitEvent: false });
      c.deliveryNotes.setValue(address.notes ?? '', { emitEvent: false });
      c.hasElevator.setValue(address.hasElevator, { emitEvent: false });
    }
  }

  /** מעביר את הפוקוס לאלמנט הראשון שמתאים, אחרי שהמסך התעדכן. */
  private focus(selector: string): void {
    afterNextRender(
      () => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(),
      { injector: this.injector },
    );
  }
}
