import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Params, Router } from '@angular/router';
import { catchError, distinctUntilChanged, map, merge, of, Subject, switchMap, tap } from 'rxjs';
import { Paged } from '../../../models/admin-common.model';
import { AdminCoupon } from '../../../models/admin-coupon.model';
import { AdminCouponsApiService } from '../../../services/admin-coupons-api.service';

/** Coupons on one page of the list. */
export const COUPONS_PAGE_SIZE = 25;

/** What the address holds: the start of the code, the state tab and the page. */
export interface CouponFilters {
  q: string | null;
  state: 'active' | 'inactive' | null;
  page: number;
}

/** קורא את הסינון מהכתובת ומתעלם מערכים לא תקינים. */
export function parseCouponAddress(params: ParamMap): CouponFilters {
  const q = params.get('q')?.replace(/\s+/g, '').toUpperCase().slice(0, 30) || null;
  const state = params.get('state');
  const page = Number(params.get('page'));
  return {
    q,
    state: state === 'active' || state === 'inactive' ? state : null,
    page: Number.isInteger(page) && page > 1 ? page : 1,
  };
}

/** הכתובת של הסינון: רק מה שאינו ברירת מחדל. */
export function toCouponAddress(filters: CouponFilters): Params {
  const params: Params = {};
  if (filters.q) params['q'] = filters.q;
  if (filters.state) params['state'] = filters.state;
  if (filters.page > 1) params['page'] = filters.page;
  return params;
}

/**
 * The coupon list (T-47 client, F32, D41, D65). The address is the source of truth (?q=&state=&page=), so a link or
 * Back restores the list and the side panel (/admin/coupons/{id}) keeps it underneath; a new address cancels the
 * request in flight. Searching and paging run on the server; the panel reloads the list after every change.
 */
@Injectable()
export class CouponsListState {
  private readonly api = inject(AdminCouponsApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly reloads = new Subject<void>();

  readonly filters = signal<CouponFilters>({ q: null, state: null, page: 1 });
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly result = signal<Paged<AdminCoupon> | null>(null);
  readonly items = computed(() => this.result()?.items ?? []);
  readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

  /** טוען את הרשימה בכל שינוי בסינון שבכתובת (ובבקשה לרענון), מבטל טעינה קודמת, ומעמוד ריק עובר לאחרון. */
  constructor() {
    const fromAddress = this.route.queryParamMap.pipe(
      map(parseCouponAddress),
      // The panel's own ?copy= changes the address too: the same filters do not reload the list.
      distinctUntilChanged((a, b) => a.q === b.q && a.state === b.state && a.page === b.page),
      tap((filters) => this.filters.set(filters)),
    );
    merge(fromAddress, this.reloads)
      .pipe(
        switchMap(() => {
          this.status.set('loading');
          return this.api.list({ ...this.filters(), pageSize: COUPONS_PAGE_SIZE }).pipe(
            map((result) => ({ result })),
            catchError(() => of({ result: null })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(({ result }) => {
        if (result) this.result.set(result);
        this.status.set(result ? 'ready' : 'error');
        // A page past the end (its last coupon was deleted, or an old link): go to the last page there is.
        if (result && !result.items.length && result.total > 0 && this.filters().page > 1) {
          void this.update({ page: Math.ceil(result.total / result.pageSize) });
        }
      });
  }

  /** טוען שוב את העמוד הנוכחי. */
  reload(): void {
    this.reloads.next();
  }

  /** משנה סינון בכתובת (וחוזר לעמוד 1, חוץ ממעבר עמוד). */
  update(changes: Partial<CouponFilters>): Promise<boolean> {
    const next: CouponFilters = { ...this.filters(), page: 1, ...changes };
    return this.router.navigate([], { relativeTo: this.route, queryParams: toCouponAddress(next), scroll: 'manual' });
  }
}
