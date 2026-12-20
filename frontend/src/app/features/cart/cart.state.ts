import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router } from '@angular/router';
import {
  catchError,
  concatMap,
  debounceTime,
  defer,
  EMPTY,
  filter,
  finalize,
  groupBy,
  map,
  mergeMap,
  Observable,
  ReplaySubject,
  Subject,
  tap,
} from 'rxjs';
import { ApiError } from '../../core/api-error';
import { AddCartItemRequest, Cart, CartSummary } from '../../models/cart.model';
import { CartApiService } from '../../services/cart-api.service';

export type CartStatus = 'idle' | 'loading' | 'ready' | 'error';

/** Waiting time after the last "+" or "−" on a line before the change is sent (one request for quick clicks). */
export const QUANTITY_DEBOUNCE_MS = 400;
export const MAX_LINE_QUANTITY = 99;

/** How a refused change is reported: the cart's own message and a reload, or left to the caller. */
interface SendOptions {
  announce: boolean;
}

/**
 * The cart for the whole site (T-31, F14, F15, D52): the header badge, the side window and the cart page all read
 * it. Loaded in the browser only (D46). Every change answers with the whole cart priced again on the server, so the
 * totals shown are always the server's. All requests run one after another in a single queue, so the cart shown is
 * always the answer to the last change (never an older answer that arrived late). A quantity change shows at once
 * and is sent 400 ms after the last click on that line; a refusal (not enough stock) shows the server's message and
 * reloads the cart.
 */
@Injectable({ providedIn: 'root' })
export class CartState {
  private readonly api = inject(CartApiService);
  private readonly current = signal<Cart | null>(null);
  private readonly quantities = new Subject<{ lineId: number; quantity: number }>();
  /** Requests to the server, run one at a time in order. */
  private readonly queue = new Subject<() => Observable<unknown>>();
  /** Lines being removed: a quantity change for them that is still waiting is dropped. */
  private readonly removed = new Set<number>();
  /** Changes sent or waiting in the queue (not loads). */
  private readonly inFlight = signal(0);
  /** A load is already waiting in the queue or on its way: another one would add nothing. */
  private refreshQueued = false;

  readonly cart = this.current.asReadonly();
  readonly status = signal<CartStatus>('idle');
  /** Quantities chosen but not yet confirmed by the server, per line id. */
  readonly pending = signal<ReadonlyMap<number, number>>(new Map());
  /** A short message for the customer and screen readers ("הוסר מהסל", a stock refusal). */
  readonly message = signal<string | null>(null);
  readonly drawerOpen = signal(false);
  /** The side window was opened by "הוספה לסל" (its heading says so). */
  readonly justAdded = signal(false);

  readonly summary = computed<CartSummary | null>(() => {
    const cart = this.current();
    return cart ? { itemCount: cart.itemCount, total: cart.total } : null;
  });
  /** A change is not saved yet: the totals may be out of date and "להמשך הזמנה" waits. */
  readonly busy = computed(() => this.pending().size > 0 || this.inFlight() > 0);

  /**
   * מריץ את תור הבקשות לשרת אחת אחרי השנייה; שולח שינויי כמות לכל שורה 400ms אחרי הלחיצה האחרונה; ובכל מעבר
   * עמוד (גם Back) סוגר את חלון הסל ומוחק הודעה ישנה.
   */
  constructor() {
    const destroyRef = inject(DestroyRef);
    this.queue
      .pipe(
        concatMap((task) => defer(task).pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe();

    this.quantities
      .pipe(
        groupBy((change) => change.lineId),
        mergeMap((line) => line.pipe(debounceTime(QUANTITY_DEBOUNCE_MS))),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(({ lineId, quantity }) => this.sendQuantity(lineId, quantity));

    inject(Router)
      .events.pipe(
        filter((event) => event instanceof NavigationStart),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(() => {
        this.closeDrawer();
        this.message.set(null);
      });
  }

  /** טוען את הסל מהשרת (אחרי השינויים שכבר בתור). בכישלון התג בכותרת לא מוצג, ועמוד הסל מציג שגיאה. */
  refresh(): void {
    if (this.refreshQueued) return;
    this.refreshQueued = true;
    if (!this.current() || this.status() === 'error') this.status.set('loading');
    this.queue.next(() =>
      this.api.getCart().pipe(
        tap({
          next: (cart) => this.show(cart),
          error: () => this.status.set(this.current() ? 'ready' : 'error'),
        }),
        finalize(() => (this.refreshQueued = false)),
      ),
    );
  }

  /** מציג סל שכבר הגיע מהשרת, בלי קריאה נוספת. */
  update(cart: Cart): void {
    this.show(cart);
  }

  /** מוסיף מוצר לסל (מעמוד המוצר) ומציג את הסל שחזר; הודעת סירוב מוצגת בעמוד המוצר עצמו. */
  add(request: AddCartItemRequest): Observable<Cart> {
    return this.enqueue(() => this.api.addItem(request), { announce: false });
  }

  /** הכמות שמוצגת לשורה: הכמות שנבחרה ועוד לא אושרה, או הכמות בסל. */
  quantityOf(lineId: number): number {
    return (
      this.pending().get(lineId) ??
      this.current()?.lines.find((l) => l.id === lineId)?.quantity ??
      1
    );
  }

  /** משנה כמות של שורה (1 עד 99): מוצג מיד, ונשלח לשרת אחרי המתנה קצרה. */
  setQuantity(lineId: number, quantity: number): void {
    const clamped = Math.min(Math.max(Math.round(quantity) || 1, 1), MAX_LINE_QUANTITY);
    this.pending.update((map) => new Map(map).set(lineId, clamped));
    this.message.set(null);
    this.quantities.next({ lineId, quantity: clamped });
  }

  /**
   * מסיר שורה מהסל מיד, ומודיע "הוסר מהסל". לחיצה נוספת בזמן שההסרה בדרך לא שולחת שוב. אם ההסרה נכשלה, אפשר שוב
   * לשנות את הכמות של השורה.
   */
  remove(lineId: number): void {
    if (this.removed.has(lineId)) return;
    const name = this.current()?.lines.find((l) => l.id === lineId)?.productName;
    this.removed.add(lineId);
    this.clearPending(lineId);
    this.enqueue(() => this.api.removeItem(lineId)).subscribe({
      next: () => this.message.set(name ? `${name} הוסר מהסל.` : 'הפריט הוסר מהסל.'),
      error: () => this.removed.delete(lineId),
    });
  }

  /** מחיל קוד קופון; מחזיר את הודעת השגיאה (קוד לא תקף, אין חיבור וכו') או null כשהצליח. */
  applyCoupon(code: string): Observable<string | null> {
    return this.enqueue(() => this.api.applyCoupon(code.trim()), { announce: false }).pipe(
      map(() => null),
      catchError((error: unknown) => [
        error instanceof ApiError ? error.title : 'לא הצלחנו להחיל את הקופון. נסו שוב.',
      ]),
    );
  }

  /** מסיר את הקופון. */
  removeCoupon(): void {
    this.enqueue(() => this.api.removeCoupon()).subscribe({ error: () => undefined });
  }

  /** פותח את חלון הסל בצד; justAdded = נפתח אחרי הוספה לסל. טוען את הסל אם עוד אין או שהטעינה נכשלה. */
  openDrawer(justAdded = false): void {
    this.justAdded.set(justAdded);
    this.drawerOpen.set(true);
    if (!this.current() || this.status() === 'error') this.refresh();
  }

  /** סוגר את חלון הסל. */
  closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  /**
   * שולח כמות של שורה, אלא אם בינתיים נבחרה כמות אחרת (היא תישלח אחריה) או שהשורה הוסרה. הכמות הממתינה נמחקת
   * רק אם היא עדיין זו שנשלחה.
   */
  private sendQuantity(lineId: number, quantity: number): void {
    this.enqueue(() =>
      this.removed.has(lineId) || this.pending().get(lineId) !== quantity
        ? EMPTY
        : this.api.updateQuantity(lineId, quantity),
    )
      .pipe(finalize(() => this.clearPending(lineId, quantity)))
      .subscribe({ error: () => undefined });
  }

  /**
   * מכניס בקשה לתור ומחזיר את התשובה שלה. הסל שחזר מוצג. בסירוב (מלאי, שורה שכבר לא קיימת) מציג את הודעת השרת
   * וטוען את הסל מחדש, כי תשובת השגיאה לא כוללת סל, אלא אם announce=false (המסך הקורא מציג את ההודעה בעצמו).
   */
  private enqueue(
    request: () => Observable<Cart>,
    options: SendOptions = { announce: true },
  ): Observable<Cart> {
    const result = new ReplaySubject<Cart>(1);
    this.inFlight.update((n) => n + 1);
    this.queue.next(() =>
      defer(request).pipe(
        tap((cart) => this.show(cart)),
        catchError((error: unknown) => {
          if (options.announce && !(error instanceof ApiError && error.status === 422)) {
            this.message.set(
              error instanceof ApiError ? error.title : 'לא הצלחנו לעדכן את הסל. נסו שוב.',
            );
            this.refresh();
          }
          throw error;
        }),
        // Not tap(result): tap would treat the subject's own subscribe() as its "on subscribe" hook.
        tap({ next: (cart) => result.next(cart), error: (error) => result.error(error) }),
        finalize(() => {
          this.inFlight.update((n) => n - 1);
          // A request that was skipped (EMPTY) still has to end for whoever waits on it.
          result.complete();
        }),
      ),
    );
    return result;
  }

  /** מציג סל מהשרת. */
  private show(cart: Cart): void {
    this.current.set(cart);
    this.status.set('ready');
  }

  /** מוחק כמות שממתינה לשורה; כשניתן sent, רק אם היא עדיין הכמות שנשלחה (ולא כמות חדשה יותר). */
  private clearPending(lineId: number, sent?: number): void {
    const waiting = this.pending().get(lineId);
    if (waiting === undefined || (sent !== undefined && waiting !== sent)) return;
    this.pending.update((map) => {
      const next = new Map(map);
      next.delete(lineId);
      return next;
    });
  }
}
