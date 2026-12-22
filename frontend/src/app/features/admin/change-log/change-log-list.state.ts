import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Params, Router } from '@angular/router';
import { catchError, distinctUntilChanged, map, merge, of, Subject, switchMap, tap } from 'rxjs';
import { ChangeLogEntry, ChangeLogQuery } from '../../../models/admin-change-log.model';
import { Paged } from '../../../models/admin-common.model';
import { AdminChangeLogApiService } from '../../../services/admin-change-log-api.service';
import { CHANGE_LOG_TYPES } from './change-log-labels';

/** Entries on one page. */
export const CHANGE_LOG_PAGE_SIZE = 50;

/** What the address holds: kind, part of the name, Israel dates, page. */
export interface ChangeLogFilters {
  type: string | null;
  q: string | null;
  from: string | null;
  to: string | null;
  page: number;
}

const DATE = /^\d{4}-\d{2}-\d{2}$/;

/** קורא את הסינון מהכתובת ומתעלם מערכים לא תקינים. */
export function parseChangeLogAddress(params: ParamMap): ChangeLogFilters {
  const type = params.get('type');
  const date = (key: string) => {
    const value = params.get(key);
    return value && DATE.test(value) ? value : null;
  };
  const page = Number(params.get('page'));
  return {
    type: CHANGE_LOG_TYPES.some((t) => t.key === type) ? type : null,
    q: params.get('q')?.trim().slice(0, 100) || null,
    from: date('from'),
    to: date('to'),
    page: Number.isInteger(page) && page > 1 ? page : 1,
  };
}

/** הכתובת של הסינון: רק מה שאינו ברירת מחדל. */
export function toChangeLogAddress(f: ChangeLogFilters): Params {
  const params: Params = {};
  if (f.type) params['type'] = f.type;
  if (f.q) params['q'] = f.q;
  if (f.from) params['from'] = f.from;
  if (f.to) params['to'] = f.to;
  if (f.page > 1) params['page'] = f.page;
  return params;
}

/** הבקשה ל-API. */
export function toChangeLogQuery(f: ChangeLogFilters): ChangeLogQuery {
  return { ...f, pageSize: CHANGE_LOG_PAGE_SIZE };
}

/** האם שני סינונים זהים. */
function same(a: ChangeLogFilters, b: ChangeLogFilters): boolean {
  return a.type === b.type && a.q === b.q && a.from === b.from && a.to === b.to && a.page === b.page;
}

/**
 * The change log list (R7, D70). The address is the source of truth (?type=&q=&from=&to=&page=); a new address cancels
 * the request in flight, and filtering and paging run on the server. A page past the end moves to the last page.
 */
@Injectable()
export class ChangeLogListState {
  private readonly api = inject(AdminChangeLogApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly reloads = new Subject<void>();

  readonly filters = signal<ChangeLogFilters>({ type: null, q: null, from: null, to: null, page: 1 });
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly result = signal<Paged<ChangeLogEntry> | null>(null);
  readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

  /** טוען בכל שינוי בסינון שבכתובת (ובבקשה לרענון), מבטל טעינה קודמת, ומעמוד ריק עובר לאחרון. */
  constructor() {
    const fromAddress = this.route.queryParamMap.pipe(
      map(parseChangeLogAddress),
      distinctUntilChanged(same),
      tap((f) => this.filters.set(f)),
    );
    merge(fromAddress, this.reloads)
      .pipe(
        switchMap(() => {
          this.status.set('loading');
          return this.api.list(toChangeLogQuery(this.filters())).pipe(
            map((result) => ({ result })),
            catchError(() => of({ result: null })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(({ result }) => {
        if (result) this.result.set(result);
        this.status.set(result ? 'ready' : 'error');
        if (result && !result.items.length && result.total > 0 && this.filters().page > 1) {
          void this.update({ page: Math.ceil(result.total / result.pageSize) });
        }
      });
  }

  /** טוען שוב. */
  reload(): void {
    this.reloads.next();
  }

  /** משנה סינון בכתובת (וחוזר לעמוד 1, חוץ ממעבר עמוד). */
  update(changes: Partial<ChangeLogFilters>): Promise<boolean> {
    const next: ChangeLogFilters = { ...this.filters(), page: 1, ...changes };
    return this.router.navigate([], { relativeTo: this.route, queryParams: toChangeLogAddress(next), scroll: 'manual' });
  }
}
