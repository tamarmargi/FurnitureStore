import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminBanner, SaveBannerRequest } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { AdminImagesApiService } from '../../../../../services/admin-images-api.service';
import { BannersListState } from '../../banners-list.state';
import { BannerPanel, checkBanner, emptyBanner, toSaveBanner } from './banner-panel';

/** באנר לבדיקה. */
function banner(overrides: Partial<AdminBanner> = {}): AdminBanner {
  return {
    id: 5,
    title: 'מבצע חורף',
    text: null,
    buttonText: 'לקטלוג',
    linkUrl: '/sale',
    desktopImageUrl: '/media/banners/d.webp',
    mobileImageUrl: '/media/banners/m.webp',
    startsOn: '2026-12-01',
    endsOn: null,
    sortOrder: 20,
    isActive: true,
    isLive: true,
    updatedAt: '2026-12-01T10:00:00Z',
    rowVersion: 'b1',
    ...overrides,
  };
}

describe('banner form helpers', () => {
  const full = { ...emptyBanner(), desktopImageUrl: '/d.webp', mobileImageUrl: '/m.webp' };

  it('needs both pictures, safe links, a link for a button and dates in order', () => {
    expect(checkBanner(full)).toBeNull();
    expect(checkBanner({ ...full, mobileImageUrl: '' })).toBe('חסרה תמונה למובייל.');
    expect(checkBanner({ ...full, desktopImageUrl: 'http://x.com/a.jpg' })).toContain('https://');
    expect(checkBanner({ ...full, buttonText: 'לחצו' })).toBe('כפתור צריך קישור.');
    expect(checkBanner({ ...full, startsOn: '2026-12-10', endsOn: '2026-12-01' })).toBe('תאריך הסיום לפני תאריך ההתחלה.');
  });

  it('sends empty fields as null and keeps the order it was given', () => {
    expect(toSaveBanner({ ...full, title: '  ' }, 30, null)).toEqual({
      title: null,
      text: null,
      buttonText: null,
      linkUrl: null,
      desktopImageUrl: '/d.webp',
      mobileImageUrl: '/m.webp',
      startsOn: null,
      endsOn: null,
      sortOrder: 30,
      isActive: true,
      rowVersion: null,
    });
  });
});

describe('BannerPanel', () => {
  let fixture: ComponentFixture<BannerPanel>;
  let params: BehaviorSubject<ParamMap>;
  let sent: SaveBannerRequest[];
  let deletes: string[];
  let reloads: number;
  let navigations: unknown[][];
  let confirmed: boolean;
  let update: (r: SaveBannerRequest) => Observable<AdminBanner>;
  let upload: () => Observable<{ url: string }[]>;
  let nextSortOrder: number | null;
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text))!;
  const original = HTMLDialogElement.prototype.showModal;

  /** פותח את החלון לכתובת הנתונה. */
  async function open(id: string): Promise<void> {
    params.next(convertToParamMap({ id }));
    fixture = TestBed.createComponent(BannerPanel);
    await fixture.whenStable();
  }

  /** מקליד בשדה לפי התווית שלו. */
  async function type(label: string, value: string): Promise<void> {
    const field = [...el().querySelectorAll('label')].find((l) => l.textContent?.includes(label))!;
    const input = field.querySelector<HTMLInputElement>('input, textarea')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  beforeEach(() => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    params = new BehaviorSubject(convertToParamMap({ id: '5' }));
    sent = [];
    deletes = [];
    reloads = 0;
    navigations = [];
    confirmed = true;
    update = (r) => of(banner({ title: r.title, rowVersion: 'b2' }));
    upload = () => of([{ url: '/media/banners/up.webp' }]);
    nextSortOrder = 40;
    vi.spyOn(window, 'confirm').mockImplementation(() => confirmed);
    TestBed.configureTestingModule({
      imports: [BannerPanel],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params } },
        {
          provide: AdminContentApiService,
          useValue: {
            getBanner: () => of(banner()),
            updateBanner: (_id: number, r: SaveBannerRequest) => {
              sent.push(r);
              return update(r);
            },
            createBanner: (r: SaveBannerRequest) => {
              sent.push(r);
              return of(banner({ id: 8, title: r.title, rowVersion: 'n1' }));
            },
            deleteBanner: (_id: number, rowVersion: string) => {
              deletes.push(rowVersion);
              return of(undefined);
            },
          },
        },
        { provide: AdminImagesApiService, useValue: { upload: () => upload() } },
        { provide: BannersListState, useValue: { reload: () => reloads++, nextSortOrder: () => nextSortOrder } },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands) => {
      navigations.push(commands as unknown[]);
      return Promise.resolve(true);
    });
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original;
    vi.restoreAllMocks();
  });

  it('saves an edited banner with its own order and rowVersion', async () => {
    await open('5');
    expect(button('שמירה').disabled).toBe(true);
    await type('כותרת', 'מבצע חורף 2');
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent[0]).toMatchObject({ title: 'מבצע חורף 2', sortOrder: 20, rowVersion: 'b1', startsOn: '2026-12-01', endsOn: null });
    expect(reloads).toBe(1);
  });

  it('creates a new banner last in the list, with an uploaded picture, and moves to its address', async () => {
    await open('new');
    await type('תמונה למחשב', '/media/banners/d.webp');
    const upload = el().querySelector<HTMLInputElement>('input[aria-label="העלאת תמונה למובייל"]')!;
    Object.defineProperty(upload, 'files', { value: [new File(['x'], 'm.webp', { type: 'image/webp' })] });
    upload.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    button('יצירה').click();
    await fixture.whenStable();

    expect(sent[0]).toMatchObject({ desktopImageUrl: '/media/banners/d.webp', mobileImageUrl: '/media/banners/up.webp', sortOrder: 40, rowVersion: null });
    expect(navigations).toContainEqual(['..', 8]);
  });

  /** בוחר קובץ בשדה ההעלאה עם התווית הנתונה. */
  async function choose(label: string): Promise<void> {
    const input = el().querySelector<HTMLInputElement>(`input[aria-label="העלאת ${label}"]`)!;
    Object.defineProperty(input, 'files', { value: [new File(['x'], 'a.webp', { type: 'image/webp' })], configurable: true });
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
  }

  it('keeps her changes on a conflict and loads the current banner only when she asks', async () => {
    update = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: banner({ title: 'של מישהי אחרת', rowVersion: 'b9' }) }));
    await open('5');
    await type('כותרת', 'שלי');
    button('שמירה').click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')).not.toBeNull();
    expect(button('שמירה').disabled).toBe(true);
    expect(TestBed.inject(Router).navigate).not.toHaveBeenCalled();
    button('טעינת הגרסה העדכנית').click();
    await fixture.whenStable();
    expect(el().querySelector<HTMLInputElement>('input[type="text"]')!.value).toBe('של מישהי אחרת');
  });

  it('cannot be closed while saving', async () => {
    const saving = new Subject<AdminBanner>();
    update = () => saving;
    await open('5');
    await type('כותרת', 'חדש');
    button('שמירה').click();
    await fixture.whenStable();

    expect(el().querySelector<HTMLButtonElement>('.close')!.disabled).toBe(true);
    (fixture.componentInstance as unknown as { close(): void }).close();
    expect(navigations).toEqual([]);
    saving.next(banner({ title: 'חדש', rowVersion: 'b2' }));
    saving.complete();
  });

  it('holds the save until both pictures have uploaded, and asks before closing meanwhile', async () => {
    const desktop = new Subject<{ url: string }[]>();
    const mobile = new Subject<{ url: string }[]>();
    const uploads = [desktop, mobile];
    upload = () => uploads.shift()!;
    await open('5');
    await choose('תמונה למחשב');
    await choose('תמונה למובייל');
    const panel = fixture.componentInstance as unknown as { canLeave(): Promise<boolean> };

    expect(button('מעלה תמונה').disabled).toBe(true);
    confirmed = false;
    expect(await panel.canLeave()).toBe(false);
    desktop.next([{ url: '/media/banners/new-d.webp' }]);
    desktop.complete();
    await fixture.whenStable();
    expect(button('מעלה תמונה').disabled).toBe(true);
    mobile.next([{ url: '/media/banners/new-m.webp' }]);
    mobile.complete();
    await fixture.whenStable();
    expect(button('שמירה').disabled).toBe(false);
    expect(await panel.canLeave()).toBe(false);
    confirmed = true;
    expect(await panel.canLeave()).toBe(true);
  });

  it('waits for the list before creating, so a new banner goes last', async () => {
    nextSortOrder = null;
    await open('new');
    await type('תמונה למחשב', '/d.webp');
    await type('תמונה למובייל', '/m.webp');
    expect(button('יצירה').disabled).toBe(true);
  });

  it('deletes only after she confirms', async () => {
    await open('5');
    confirmed = false;
    button('מחיקת הבאנר').click();
    await fixture.whenStable();
    expect(deletes).toEqual([]);

    confirmed = true;
    button('מחיקת הבאנר').click();
    await fixture.whenStable();
    expect(deletes).toEqual(['b1']);
    expect(navigations).toContainEqual(['..']);
  });
});
