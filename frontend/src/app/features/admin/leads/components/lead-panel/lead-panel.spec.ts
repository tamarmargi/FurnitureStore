import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminLead, UpdateLeadRequest } from '../../../../../models/admin-lead.model';
import { AdminLeadsApiService } from '../../../../../services/admin-leads-api.service';
import { LeadsListState } from '../../leads-list.state';
import { LeadPanel } from './lead-panel';

/** בקשת הצעת מחיר לבדיקה: על ספה, עם צבע, עיר ומידות. */
function quote(overrides: Partial<AdminLead> = {}): AdminLead {
  return {
    id: 7,
    type: 'Quote',
    status: 'New',
    name: 'דנה כהן',
    phone: '0501234567',
    email: 'dana@example.com',
    productId: 3,
    productName: 'ספה פינתית',
    productSlug: 'corner-sofa',
    options: { צבע: 'אפור' },
    message: 'אפשר במידה אחרת?',
    city: 'חיפה',
    desiredDimensions: '240x160',
    consentAt: '2026-12-21T10:00:00Z',
    isSpam: false,
    internalNote: null,
    createdAt: '2026-12-21T10:00:00Z',
    updatedAt: '2026-12-21T10:00:00Z',
    history: [{ previousStatus: null, newStatus: 'New', changedAt: '2026-12-21T10:00:00Z', changedBy: 'website' }],
    rowVersion: 'r1',
    ...overrides,
  };
}

describe('LeadPanel', () => {
  let fixture: ComponentFixture<LeadPanel>;
  let sent: UpdateLeadRequest[];
  let update: (r: UpdateLeadRequest) => Observable<AdminLead>;
  let remove: () => Observable<void>;
  let deletes: string[];
  let reloads: number;
  let navigations: unknown[][];
  let confirmed: boolean;
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text))!;
  const original = HTMLDialogElement.prototype.showModal;

  beforeEach(async () => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    sent = [];
    deletes = [];
    reloads = 0;
    navigations = [];
    confirmed = true;
    update = (r) =>
      of(
        quote({
          status: r.status,
          isSpam: r.isSpam,
          internalNote: r.internalNote,
          rowVersion: 'r2',
          history: [
            ...quote().history,
            { previousStatus: 'New', newStatus: r.status, changedAt: '2026-12-22T09:00:00Z', changedBy: 'admin@store.test' },
          ],
        }),
      );
    remove = () => {
      deletes.push('r1');
      return of(undefined);
    };
    vi.spyOn(window, 'confirm').mockImplementation(() => confirmed);
    TestBed.configureTestingModule({
      imports: [LeadPanel],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: new BehaviorSubject(convertToParamMap({ id: '7' })) } },
        {
          provide: AdminLeadsApiService,
          useValue: {
            get: () => of(quote()),
            update: (_id: number, r: UpdateLeadRequest) => {
              sent.push(r);
              return update(r);
            },
            delete: () => remove(),
          },
        },
        { provide: LeadsListState, useValue: { reload: () => reloads++ } },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands) => {
      navigations.push(commands as unknown[]);
      return Promise.resolve(true);
    });
    fixture = TestBed.createComponent(LeadPanel);
    await fixture.whenStable();
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original;
    vi.restoreAllMocks();
  });

  /** בוחר סטטוס לפי התווית. */
  async function pick(label: string): Promise<void> {
    const radio = [...el().querySelectorAll('label')].find((l) => l.textContent?.trim() === label)!.querySelector('input')!;
    radio.click();
    await fixture.whenStable();
  }

  it('shows how to reach her and what she asked about', () => {
    expect(el().querySelector<HTMLAnchorElement>('a[href^="tel:"]')!.getAttribute('href')).toBe('tel:0501234567');
    expect(el().querySelector<HTMLAnchorElement>('a[href^="mailto:"]')!.textContent).toBe('dana@example.com');
    expect(el().querySelector<HTMLAnchorElement>('a[href="/product/corner-sofa"]')!.textContent).toBe('ספה פינתית (נפתח בלשונית חדשה)');
    const details = el().querySelector('.details')!.textContent!;
    for (const text of ['צבע', 'אפור', 'חיפה', '240x160', 'אפשר במידה אחרת?']) expect(details).toContain(text);
    expect(el().querySelector('.history')!.textContent).toContain('האתר');
  });

  it('saves status, spam and the note together, and shows the new history', async () => {
    expect(button('שמירה').disabled).toBe(true);
    await pick('בטיפול');
    const note = el().querySelector<HTMLTextAreaElement>('textarea')!;
    note.value = '  חוזרת אחרי החג ';
    note.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent).toEqual([{ status: 'InProgress', isSpam: false, internalNote: 'חוזרת אחרי החג', rowVersion: 'r1' }]);
    expect(reloads).toBe(1);
    expect(el().querySelector('.history')!.textContent).toContain('חדשה ← בטיפול');
    expect(await fixture.componentInstance.canLeave()).toBe(true);
  });

  it('keeps her changes on a conflict and asks before leaving with them', async () => {
    update = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: quote({ status: 'Closed', rowVersion: 'r9' }) }));
    await pick('נסגרה');
    el().querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')?.textContent).toContain('נסגרה');
    expect(el().querySelector<HTMLInputElement>('input[type="checkbox"]')!.checked).toBe(true);
    confirmed = false;
    expect(await fixture.componentInstance.canLeave()).toBe(false);
    button('טעינת הגרסה העדכנית').click();
    await fixture.whenStable();
    expect(el().querySelector<HTMLInputElement>('input[type="checkbox"]')!.checked).toBe(false);
  });

  it('deletes only after she confirms, then goes back to the list', async () => {
    confirmed = false;
    button('מחיקת הפנייה').click();
    expect(deletes).toEqual([]);

    confirmed = true;
    button('מחיקת הפנייה').click();
    await fixture.whenStable();
    expect(deletes).toEqual(['r1']);
    expect(reloads).toBe(1);
    expect(navigations.at(-1)).toEqual(['..']);
  });

  it('closes and reloads the list when the lead was already deleted elsewhere', async () => {
    remove = () => throwError(() => new ApiError(404, 'הפנייה לא נמצאה.', null, {}, null, null));
    button('מחיקת הפנייה').click();
    await fixture.whenStable();

    expect(el().querySelector('.error')).toBeNull();
    expect(reloads).toBe(1);
    expect(navigations.at(-1)).toEqual(['..']);
  });

  it('keeps unsaved changes when a delete meets a newer version', async () => {
    remove = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: quote({ status: 'Closed', rowVersion: 'r9' }) }));
    await pick('בטיפול');
    button('מחיקת הפנייה').click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')).not.toBeNull();
    const checked = [...el().querySelectorAll<HTMLInputElement>('input[type="radio"]')].find((r) => r.checked);
    expect(checked?.parentElement?.textContent?.trim()).toBe('בטיפול');
  });
});
