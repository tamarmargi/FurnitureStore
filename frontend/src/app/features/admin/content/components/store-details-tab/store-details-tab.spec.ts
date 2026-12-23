import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { StoreDetails, UpdateStoreDetailsRequest } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { AdminImagesApiService } from '../../../../../services/admin-images-api.service';
import { StoreDetailsTab } from './store-details-tab';

/** פרטי חנות לבדיקה. */
function details(overrides: Partial<StoreDetails> = {}): StoreDetails {
  return {
    address: 'הרצל 1, בני ברק',
    phone: '03-1234567',
    email: 'shop@example.com',
    openingHours: 'א׳–ה׳ 10:00–20:00',
    showroomImages: ['/media/showroom/a.webp', '/media/showroom/b.webp'],
    updatedAt: '2026-12-01T10:00:00Z',
    updatedBy: 'מנהלת',
    rowVersion: 'r1',
    ...overrides,
  };
}

describe('StoreDetailsTab', () => {
  let fixture: ComponentFixture<StoreDetailsTab>;
  let sent: UpdateStoreDetailsRequest[];
  let update: (r: UpdateStoreDetailsRequest) => Observable<StoreDetails>;
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text))!;

  beforeEach(async () => {
    sent = [];
    update = (r) => of(details({ ...r, rowVersion: 'r2' }));
    TestBed.configureTestingModule({
      imports: [StoreDetailsTab],
      providers: [
        {
          provide: AdminContentApiService,
          useValue: {
            getStoreDetails: () => of(details()),
            updateStoreDetails: (r: UpdateStoreDetailsRequest) => {
              sent.push(r);
              return update(r);
            },
          },
        },
        {
          provide: AdminImagesApiService,
          useValue: { upload: (files: File[]) => of(files.map((f) => ({ url: `/media/showroom/${f.name}` }))) },
        },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    fixture = TestBed.createComponent(StoreDetailsTab);
    await fixture.whenStable();
  });

  it('saves the edited details with the loaded rowVersion, and the showroom pictures in their new order', async () => {
    expect(button('שמירה').disabled).toBe(true);
    const phone = el().querySelector<HTMLInputElement>('input[type="tel"]')!;
    phone.value = ' 03-7654321 ';
    phone.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    el().querySelector<HTMLButtonElement>('[aria-label="הזזת תמונה 2 קדימה"]')!.click();
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent).toEqual([
      {
        address: 'הרצל 1, בני ברק',
        phone: '03-7654321',
        email: 'shop@example.com',
        openingHours: 'א׳–ה׳ 10:00–20:00',
        showroomImages: ['/media/showroom/b.webp', '/media/showroom/a.webp'],
        rowVersion: 'r1',
      },
    ]);
    expect(el().textContent).not.toContain('יש שינויים שלא נשמרו');
  });

  it('does not send a store email that is not an email address, and says so beside the field', async () => {
    const email = el().querySelector<HTMLInputElement>('#store-email')!;
    email.value = 'store.co.il';
    email.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent).toEqual([]);
    expect(email.getAttribute('aria-invalid')).toBe('true');
    expect(el().querySelector(`#${email.getAttribute('aria-describedby')}`)?.textContent).toBe('כתובת המייל אינה תקינה.');
    expect(document.activeElement).toBe(email);
  });

  it('asks before leaving with unsaved changes', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    const tab = fixture.componentInstance;
    expect(await tab.canLeave()).toBe(true);
    const address = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    address.value = 'אחרת';
    address.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    expect(await tab.canLeave()).toBe(false);
    expect(confirm).toHaveBeenCalledTimes(1);
    confirm.mockRestore();
  });

  it('moves the focus with the moved picture', async () => {
    el().querySelector<HTMLButtonElement>('[aria-label="הזזת תמונה 1 אחורה"]')!.click();
    await fixture.whenStable();
    // At the end now: "back" is disabled, so the focus goes to its "forward" arrow.
    expect(document.activeElement?.getAttribute('aria-label')).toBe('הזזת תמונה 2 קדימה');
  });

  it('adds a picture by link only when the link is safe', async () => {
    const link = el().querySelector<HTMLInputElement>('[aria-label="קישור לתמונה"]')!;
    link.value = 'http://example.com/a.jpg';
    link.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('הוספה').click();
    await fixture.whenStable();
    expect(el().querySelector('.error')?.textContent).toContain('https://');
    expect(el().querySelectorAll('.images li').length).toBe(2);

    link.value = 'https://example.com/a.jpg';
    link.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('הוספה').click();
    await fixture.whenStable();
    expect(el().querySelectorAll('.images li').length).toBe(3);
  });

  it('keeps her changes on a conflict and loads the current version only when she asks', async () => {
    update = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: details({ address: 'רחוב אחר', rowVersion: 'r9' }) }));
    const address = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    address.value = 'הכתובת שלי';
    address.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')).not.toBeNull();
    expect(el().querySelector<HTMLInputElement>('input[type="text"]')!.value).toBe('הכתובת שלי');
    expect(button('שמירה').disabled).toBe(true);

    button('טעינת הגרסה העדכנית').click();
    await fixture.whenStable();
    expect(el().querySelector('.conflict')).toBeNull();
    expect(el().querySelector<HTMLInputElement>('input[type="text"]')!.value).toBe('רחוב אחר');
  });
});
