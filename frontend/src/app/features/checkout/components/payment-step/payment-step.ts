import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { ApiError } from '../../../../core/api-error';
import { Checkout, PaymentRequest } from '../../../../models/order.model';
import { OrdersApiService } from '../../../../services/orders-api.service';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';

/** The Nedarim Plus payment window (D82). Only this origin is loaded in the frame and trusted in its messages. */
export const NEDARIM_ORIGIN = 'https://www.matara.pro';
const FRAME_PATH = `${NEDARIM_ORIGIN}/nedarimplus/`;

type FrameState = 'loading' | 'ready' | 'confirming';

/**
 * Checkout step 3 "תשלום" (D55, D82): the order number and the total the server locked, with up to 12 installments,
 * and the Nedarim Plus payment window for the transaction the server opened (the amount cannot change in the
 * browser). The window sends its height, "חזרה" and the result; a successful result only means "check the order":
 * the order page waits for the server callback before it says "paid". When the server could not open the payment,
 * the customer can try again. Says so when the locked total differs from the one shown.
 */
@Component({
  selector: 'app-payment-step',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './payment-step.html',
  styleUrl: './payment-step.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaymentStep {
  private readonly api = inject(OrdersApiService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly frame = viewChild<ElementRef<HTMLIFrameElement>>('frame');

  readonly checkout = input.required<Checkout>();
  /** The locked total differs from the one shown at step 2 (a price changed just before sending). */
  readonly priceChanged = input(false);
  /** "לשינוי הפרטים" (or "חזרה" in the window): back to step 2; sending again replaces this order (D27). */
  readonly back = output<void>();
  /** The payment window opened after a retry: the page keeps it for a reload. */
  readonly opened = output<PaymentRequest>();
  /** The window reported a successful payment: the page goes to the order page, which waits for the callback. */
  readonly paid = output<void>();

  /** The window opened by a retry, which replaces the one in the checkout. */
  private readonly retried = signal<PaymentRequest | null>(null);
  protected readonly state = signal<FrameState>('loading');
  protected readonly height = signal(480);
  protected readonly retrying = signal(false);
  protected readonly retryError = signal<string | null>(null);
  /** The frame is created in the browser only: the window and its messages do not exist on the server. */
  protected readonly inBrowser = signal(false);

  /** The monthly amount in the most installments, rounded up to a whole shekel (the exact split is set at payment). */
  protected readonly perInstallment = computed(() => {
    const { total, payment } = this.checkout();
    return Math.ceil(total / Math.max(payment.maxInstallments, 1));
  });

  /** The window address, only when it is the Nedarim Plus window; anything else is not loaded. */
  private readonly frameHref = computed(() => {
    const url = (this.retried() ?? this.checkout().payment).frameUrl;
    return url?.startsWith(FRAME_PATH) ? url : null;
  });

  /**
   * The trusted address for the frame. Recomputed only when the address itself changes, so a new checkout object with
   * the same window (after "נסו שוב") does not load the window twice (Nedarim Plus: load the src once).
   */
  protected readonly frameUrl = computed<SafeResourceUrl | null>(() => {
    const url = this.frameHref();
    return url ? this.sanitizer.bypassSecurityTrustResourceUrl(url) : null;
  });

  /** מאזין אחד להודעות של חלון התשלום, נרשם פעם אחת בדפדפן ומוסר כשהשלב נסגר (רישום כפול = טיפול כפול). */
  constructor() {
    const listener = (event: MessageEvent) => this.onMessage(event);
    afterNextRender(() => {
      this.inBrowser.set(true);
      window.addEventListener('message', listener);
    });
    inject(DestroyRef).onDestroy(() => {
      if (typeof window !== 'undefined') window.removeEventListener('message', listener);
    });
  }

  /** מבקש מהשרת לפתוח שוב את חלון התשלום (כשנדרים פלוס לא הייתה זמינה), ומציג את ההודעה כשזה עוד לא אפשרי. */
  protected retry(): void {
    if (this.retrying()) return;
    this.retrying.set(true);
    this.retryError.set(null);
    this.api.openPayment(this.checkout().publicToken).subscribe({
      next: (payment) => {
        this.retrying.set(false);
        this.state.set('loading');
        this.retried.set(payment);
        this.opened.emit(payment);
      },
      error: (error: unknown) => {
        this.retrying.set(false);
        this.retryError.set(error instanceof ApiError ? error.title : 'לא הצלחנו לפתוח את התשלום. נסו שוב.');
      },
    });
  }

  /**
   * הודעה מחלון התשלום, רק מהכתובת של נדרים פלוס ומהחלון שלנו: גובה, "חזרה", ותוצאה. תוצאה מוצלחת עוברת לעמוד
   * ההזמנה; בשגיאה החלון עצמו מציג את ההודעה ומאפשר ניסיון נוסף.
   */
  private onMessage(event: MessageEvent): void {
    if (event.origin !== NEDARIM_ORIGIN || event.source !== this.frame()?.nativeElement.contentWindow) return;
    const data = event.data as { Name?: string; Value?: unknown } | null;
    switch (data?.Name) {
      case 'Ready':
        this.state.set('ready');
        break;
      case 'Height': {
        const value = Number(data.Value);
        if (Number.isFinite(value) && value > 0) {
          this.height.set(Math.min(Math.round(value) + 15, 2000));
          this.state.set('ready');
        }
        break;
      }
      case 'Back':
        this.back.emit();
        break;
      case 'TransactionResponse':
        if ((data.Value as { Status?: string } | null)?.Status === 'OK') {
          this.state.set('confirming');
          this.paid.emit();
        }
        break;
    }
  }
}
