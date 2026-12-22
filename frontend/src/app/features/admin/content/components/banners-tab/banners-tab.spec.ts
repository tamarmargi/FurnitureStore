import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { AdminBanner } from '../../../../../models/admin-content.model';
import { bannerDates, BannersTab, bannerState } from './banners-tab';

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

describe('banner labels', () => {
  it('says whether a banner shows now, is off, has not started or has ended', () => {
    const today = '2026-12-22';
    expect(bannerState(banner(1), today)).toEqual({ label: 'מוצג עכשיו', live: true });
    expect(bannerState(banner(1, { isLive: false, isActive: false }), today).label).toBe('כבוי');
    expect(bannerState(banner(1, { isLive: false, startsOn: '2026-12-25' }), today).label).toBe('יתחיל ב-25.12.2026');
    expect(bannerState(banner(1, { isLive: false, endsOn: '2026-12-21' }), today).label).toBe('הסתיים');
  });

  it('writes the dates', () => {
    expect(bannerDates(banner(1))).toBe('תמיד');
    expect(bannerDates(banner(1, { startsOn: '2026-12-01' }))).toBe('מ-01.12.2026');
    expect(bannerDates(banner(1, { endsOn: '2026-12-31' }))).toBe('עד 31.12.2026');
    expect(bannerDates(banner(1, { startsOn: '2026-12-01', endsOn: '2026-12-31' }))).toBe('01.12.2026 – 31.12.2026');
  });
});

describe('BannersTab', () => {
  let fixture: ComponentFixture<BannersTab>;
  let updates: number[];
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    updates = [];
    TestBed.configureTestingModule({
      imports: [BannersTab],
      providers: [
        provideRouter([]),
        {
          provide: AdminContentApiService,
          useValue: {
            listBanners: () => of([banner(1), banner(2, { title: null, isLive: false, isActive: false })]),
            updateBanner: (id: number) => {
              updates.push(id);
              return of(banner(id));
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(BannersTab);
    await fixture.whenStable();
  });

  it('lists the banners in order with their state, and moves one with the arrows', async () => {
    const rows = [...el().querySelectorAll('.banners li')];
    expect(rows.length).toBe(2);
    expect(rows[1].textContent).toContain('באנר ללא כותרת');
    expect(rows[1].querySelector('.tag')?.textContent).toBe('כבוי');
    expect(rows[0].querySelector<HTMLButtonElement>('[aria-label^="הזזת"]')!.disabled).toBe(true);

    rows[1].querySelector<HTMLButtonElement>('[aria-label$="למעלה"]')!.click();
    await fixture.whenStable();
    expect(updates).toEqual([2, 1]);
  });
});
