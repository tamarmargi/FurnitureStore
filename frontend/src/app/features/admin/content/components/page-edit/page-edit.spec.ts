import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminContentPage, UpdateContentPageRequest } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { PageEdit } from './page-edit';

/** עמוד אודות לבדיקה. */
function about(overrides: Partial<AdminContentPage> = {}): AdminContentPage {
  return {
    slug: 'about',
    title: 'אודות',
    html: '<p>חנות משפחתית.</p>',
    seoTitle: null,
    seoDescription: null,
    updatedAt: '2026-12-01T10:00:00Z',
    updatedBy: 'מנהלת',
    rowVersion: 'p1',
    ...overrides,
  };
}

describe('PageEdit', () => {
  let fixture: ComponentFixture<PageEdit>;
  let sent: UpdateContentPageRequest[];
  let get: () => Observable<AdminContentPage>;
  let update: (r: UpdateContentPageRequest) => Observable<AdminContentPage>;
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text))!;

  beforeEach(() => {
    sent = [];
    get = () => of(about());
    update = (r) => of(about({ ...r, rowVersion: 'p2' }));
    TestBed.configureTestingModule({
      imports: [PageEdit],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: new BehaviorSubject(convertToParamMap({ slug: 'about' })), snapshot: { paramMap: convertToParamMap({ slug: 'about' }) } } },
        {
          provide: AdminContentApiService,
          useValue: {
            getPage: () => get(),
            updatePage: (_slug: string, r: UpdateContentPageRequest) => {
              sent.push(r);
              return update(r);
            },
          },
        },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
  });

  it('shows the page text in the editor and saves the edited text and Google fields', async () => {
    fixture = TestBed.createComponent(PageEdit);
    await fixture.whenStable();
    const area = el().querySelector<HTMLElement>('[role="textbox"]')!;
    expect(area.innerHTML).toBe('<p>חנות משפחתית.</p>');

    area.innerHTML = '<p>חנות משפחתית מ-1990.</p>';
    area.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    const description = el().querySelector<HTMLTextAreaElement>('.seo textarea')!;
    description.value = 'ריהוט ומזרנים';
    description.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent).toEqual([
      { title: 'אודות', html: '<p>חנות משפחתית מ-1990.</p>', seoTitle: null, seoDescription: 'ריהוט ומזרנים', rowVersion: 'p1' },
    ]);
    expect(el().textContent).not.toContain('יש שינויים שלא נשמרו');
  });

  it('keeps her changes on a conflict, and asks before leaving with them', async () => {
    update = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: about({ title: 'מי אנחנו', rowVersion: 'p9' }) }));
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    fixture = TestBed.createComponent(PageEdit);
    await fixture.whenStable();
    const title = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    title.value = 'אודותינו';
    title.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')).not.toBeNull();
    expect(el().querySelector<HTMLInputElement>('input[type="text"]')!.value).toBe('אודותינו');
    expect(await fixture.componentInstance.canLeave()).toBe(false);
    button('טעינת הגרסה העדכנית').click();
    await fixture.whenStable();
    expect(el().querySelector<HTMLInputElement>('input[type="text"]')!.value).toBe('מי אנחנו');
    expect(await fixture.componentInstance.canLeave()).toBe(true);
    confirm.mockRestore();
  });

  it('says when the page is empty and hidden from the site', async () => {
    get = () => of(about({ html: '' }));
    fixture = TestBed.createComponent(PageEdit);
    await fixture.whenStable();
    expect(el().textContent).toContain('העמוד ריק ולכן לא מוצג באתר.');
  });

  it('shows not found for an unknown page', async () => {
    get = () => throwError(() => new ApiError(404, 'x', null, {}, null, null));
    fixture = TestBed.createComponent(PageEdit);
    await fixture.whenStable();
    expect(el().textContent).toContain('העמוד לא נמצא.');
  });
});
