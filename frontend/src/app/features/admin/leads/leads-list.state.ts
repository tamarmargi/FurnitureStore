import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Params, Router } from '@angular/router';
import { catchError, distinctUntilChanged, map, merge, of, Subject, switchMap, tap } from 'rxjs';
import { Paged } from '../../../models/admin-common.model';
import { AdminLeadListItem, AdminLeadQuery } from '../../../models/admin-lead.model';
import { AdminLeadsApiService } from '../../../services/admin-leads-api.service';
import { LEAD_TABS, LeadTab, LeadTypeFilter } from './lead-labels';

/** Leads on one page of the list. */
export const LEADS_PAGE_SIZE = 25;

/** What the address holds: the status tab, the type, without suspected spam (from the dashboard), the search and the page. */
export interface LeadFilters {
  tab: LeadTab;
  type: LeadTypeFilter | null;
  noSpam: boolean;
  q: string | null;
  page: number;
}

const TYPES: readonly LeadTypeFilter[] = ['question', 'quote', 'contact'];

/** קורא את הסינון מהכתובת ומתעלם מערכים לא תקינים (לשונית ברירת המחדל: חדשות). */
export function parseLeadAddress(params: ParamMap): LeadFilters {
  const tab = LEAD_TABS.find((t) => t.key === params.get('tab'))?.key ?? LEAD_TABS[0].key;
  const type = params.get('type');
  const page = Number(params.get('page'));
  return {
    tab,
    type: TYPES.includes(type as LeadTypeFilter) ? (type as LeadTypeFilter) : null,
    noSpam: params.get('spam') === 'false',
    q: params.get('q')?.trim().slice(0, 50) || null,
    page: Number.isInteger(page) && page > 1 ? page : 1,
  };
}

/** הכתובת של הסינון: רק מה שאינו ברירת מחדל. */
export function toLeadAddress(filters: LeadFilters): Params {
  const params: Params = {};
  if (filters.tab !== LEAD_TABS[0].key) params['tab'] = filters.tab;
  if (filters.type) params['type'] = filters.type;
  if (filters.noSpam) params['spam'] = 'false';
  if (filters.q) params['q'] = filters.q;
  if (filters.page > 1) params['page'] = filters.page;
  return params;
}

/** הבקשה ל-API: "הכול" = בלי סטטוס. */
export function toLeadQuery(filters: LeadFilters): AdminLeadQuery {
  return {
    status: filters.tab === 'all' ? null : filters.tab,
    type: filters.type,
    spam: filters.noSpam ? false : null,
    q: filters.q,
    page: filters.page,
    pageSize: LEADS_PAGE_SIZE,
  };
}

/** האם שני סינונים זהים. */
function sameFilters(a: LeadFilters, b: LeadFilters): boolean {
  return a.tab === b.tab && a.type === b.type && a.noSpam === b.noSpam && a.q === b.q && a.page === b.page;
}

/**
 * The lead list (T-24 admin client, F31, D66). The address is the source of truth (?tab=&type=&spam=&q=&page=), so a link
 * (the store email links here) or Back restores the list, and the side panel (/admin/leads/{id}) keeps it underneath;
 * a new address cancels the request in flight. Filtering and paging run on the server; the panel reloads the list
 * after every change, and a page past the end moves to the last page.
 */
@Injectable()
export class LeadsListState {
  private readonly api = inject(AdminLeadsApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly reloads = new Subject<void>();

  readonly filters = signal<LeadFilters>({ tab: LEAD_TABS[0].key, type: null, noSpam: false, q: null, page: 1 });
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly result = signal<Paged<AdminLeadListItem> | null>(null);
  readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

  /** טוען את הרשימה בכל שינוי בסינון שבכתובת (ובבקשה לרענון), מבטל טעינה קודמת, ומעמוד ריק עובר לאחרון. */
  constructor() {
    const fromAddress = this.route.queryParamMap.pipe(
      map(parseLeadAddress),
      distinctUntilChanged(sameFilters),
      tap((filters) => this.filters.set(filters)),
    );
    merge(fromAddress, this.reloads)
      .pipe(
        switchMap(() => {
          this.status.set('loading');
          return this.api.list(toLeadQuery(this.filters())).pipe(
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

  /** טוען שוב את העמוד הנוכחי. */
  reload(): void {
    this.reloads.next();
  }

  /** משנה סינון בכתובת (וחוזר לעמוד 1, חוץ ממעבר עמוד). */
  update(changes: Partial<LeadFilters>): Promise<boolean> {
    const next: LeadFilters = { ...this.filters(), page: 1, ...changes };
    return this.router.navigate([], { relativeTo: this.route, queryParams: toLeadAddress(next), scroll: 'manual' });
  }
}
