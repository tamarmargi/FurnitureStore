import { TestBed } from '@angular/core/testing';
import { Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../core/api-error';
import { AdminBanner, SaveBannerRequest } from '../../../models/admin-content.model';
import { AdminContentApiService } from '../../../services/admin-content-api.service';
import { BannersListState } from './banners-list.state';

/** באנר לבדיקה. */
function banner(id: number, overrides: Partial<AdminBanner> = {}): AdminBanner {
  return {
    id,
    title: `באנר ${id}`,
    text: null,
    buttonText: null,
    linkUrl: null,
    desktopImageUrl: `/media/banners/${id}-d.webp`,
    mobileImageUrl: `/media/banners/${id}-m.webp`,
    startsOn: null,
    endsOn: null,
    sortOrder: (id - 1) * 10,
    isActive: true,
    isLive: true,
    updatedAt: '2026-12-01T10:00:00Z',
    rowVersion: `v${id}`,
    ...overrides,
  };
}

describe('BannersListState', () => {
  let state: BannersListState;
  let sent: { id: number; request: SaveBannerRequest }[];
  let lists: number;
  let list: () => Observable<AdminBanner[]>;
  let update: (id: number) => Observable<AdminBanner>;

  beforeEach(() => {
    sent = [];
    lists = 0;
    list = () => of([banner(1), banner(2), banner(3)]);
    update = (id) => of(banner(id, { rowVersion: `saved${id}` }));
    TestBed.configureTestingModule({
      providers: [
        BannersListState,
        {
          provide: AdminContentApiService,
          useValue: {
            listBanners: () => {
              lists++;
              return list();
            },
            updateBanner: (id: number, request: SaveBannerRequest) => {
              sent.push({ id, request });
              return update(id);
            },
          },
        },
      ],
    });
    state = TestBed.inject(BannersListState);
  });

  it('saves every banner whose place changed, with its own rowVersion, then reloads', () => {
    state.move(2, 0);

    expect(sent.map((s) => [s.id, s.request.sortOrder, s.request.rowVersion])).toEqual([
      [3, 0, 'v3'],
      [1, 10, 'v1'],
      [2, 20, 'v2'],
    ]);
    expect(sent[0].request.desktopImageUrl).toBe('/media/banners/3-d.webp');
    expect(lists).toBe(2);
    expect(state.reordering()).toBe(false);
  });

  it('does not send a banner whose number stays the same', () => {
    state.move(1, 0);
    expect(sent.map((s) => [s.id, s.request.sortOrder])).toEqual([
      [2, 0],
      [1, 10],
    ]);
  });

  it('takes the new rowVersions at once and keeps the order locked until the list is reloaded', () => {
    const reloaded = new Subject<AdminBanner[]>();
    list = () => reloaded;
    state.move(1, 0);

    expect(state.items()!.map((b) => b.rowVersion)).toEqual(['saved2', 'saved1', 'v3']);
    expect(state.reordering()).toBe(true);
    state.move(2, 1);
    expect(sent.length).toBe(2);

    reloaded.next([banner(2, { rowVersion: 'r2' }), banner(1, { rowVersion: 'r1' }), banner(3)]);
    expect(state.reordering()).toBe(false);
    expect(state.items()!.map((b) => b.rowVersion)).toEqual(['r2', 'r1', 'v3']);
  });

  it('stops at a conflict, says so and shows the saved order', () => {
    update = (id) => (id === 1 ? throwError(() => new ApiError(409, 'x', null, {}, null, { current: banner(1) })) : of(banner(id)));
    list = () => of([banner(3, { sortOrder: 0 }), banner(1, { sortOrder: 10 }), banner(2, { sortOrder: 20 })]);
    state.move(2, 0);

    expect(sent.map((s) => s.id)).toEqual([3, 1]);
    expect(state.error()).toContain('השתנה בינתיים');
    expect(state.items()!.map((b) => b.id)).toEqual([3, 1, 2]);
    expect(state.reordering()).toBe(false);
  });

  it('keeps only the latest load when loads overlap', () => {
    const first = new Subject<AdminBanner[]>();
    const second = new Subject<AdminBanner[]>();
    const loads = [first, second];
    list = () => loads.shift()!;
    state.reload();
    state.reload();
    second.next([banner(2)]);
    first.next([banner(1)]);

    expect(state.items()!.map((b) => b.id)).toEqual([2]);
  });

  it('puts a new banner after the last one, and has no place for it until the list has loaded', () => {
    expect(state.nextSortOrder()).toBe(30);
    state.items.set([]);
    expect(state.nextSortOrder()).toBe(0);
    state.items.set(null);
    expect(state.nextSortOrder()).toBeNull();
  });
});
