import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Router } from '@angular/router';
import { catchError, map, merge, Observable, of, Subject, switchMap, tap } from 'rxjs';
import { ApiError } from '../../../core/api-error';
import { AdminPayment, Paged } from '../../../models/admin-order.model';
import { AdminPaymentsApiService, PaymentListState } from '../../../services/admin-payments-api.service';

/** The tabs of the payments list. */
export const PAYMENT_TABS: readonly { key: PaymentListState; label: string }[] = [
  { key: 'open', label: 'לבדיקה' },
  { key: 'resolved', label: 'טופלו' },
  { key: 'all', label: 'הכול' },
];

/**
 * The list of Nedarim Plus transactions to check (T-45 client, F34, D34, D59). The address holds the tab and page
 * (?state=&page=); closing an alert replaces the row with the server's answer, and a 409 shows the current row.
 */
@Injectable()
export class PaymentsListState {
  private readonly api = inject(AdminPaymentsApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly reloads = new Subject<void>();

  readonly state = signal<PaymentListState>('open');
  readonly page = signal(1);
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly result = signal<Paged<AdminPayment> | null>(null);
  readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

  /** טוען את הרשימה בכל שינוי בכתובת, ומבטל טעינה קודמת. */
  constructor() {
    const fromAddress = this.route.queryParamMap.pipe(
      map(parsePaymentsAddress),
      tap(({ state, page }) => {
        this.state.set(state);
        this.page.set(page);
      }),
    );
    merge(fromAddress, this.reloads)
      .pipe(
        switchMap(() => {
          this.status.set('loading');
          return this.api.list(this.state(), this.page()).pipe(
            map((result) => ({ result })),
            catchError(() => of({ result: null })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(({ result }) => {
        if (result) this.result.set(result);
        this.status.set(result ? 'ready' : 'error');
      });
  }

  /** טוען שוב את העמוד הנוכחי. */
  reload(): void {
    this.reloads.next();
  }

  /** עובר לעמוד אחר. */
  goToPage(page: number): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { state: this.state() === 'open' ? null : this.state(), page: page > 1 ? page : null },
      scroll: 'manual',
    });
  }

  /**
   * סוגר התראה ומחליף את השורה בתשובת השרת. כשהעסקה השתנתה בינתיים (409), מחליף בשורה העדכנית וזורק את השגיאה
   * הלאה כדי שהמסך יציג הודעה.
   */
  resolve(payment: AdminPayment, note: string | null): Observable<AdminPayment> {
    return this.api.resolve(payment.id, payment.rowVersion, note).pipe(
      tap((updated) => this.replace(updated)),
      catchError((error: unknown) => {
        const current = error instanceof ApiError ? (error.body as { current?: AdminPayment } | null)?.current : null;
        if (current) this.replace(current);
        throw error;
      }),
    );
  }

  /** מחליף שורה ברשימה לפי המזהה. */
  private replace(payment: AdminPayment): void {
    this.result.update((r) => r && { ...r, items: r.items.map((p) => (p.id === payment.id ? payment : p)) });
  }
}

/** קורא את הלשונית והעמוד מהכתובת. */
export function parsePaymentsAddress(params: ParamMap): { state: PaymentListState; page: number } {
  const state = PAYMENT_TABS.find((t) => t.key === params.get('state'))?.key ?? 'open';
  const page = Number(params.get('page'));
  return { state, page: Number.isInteger(page) && page > 1 ? page : 1 };
}
