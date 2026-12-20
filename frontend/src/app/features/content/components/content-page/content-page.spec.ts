import { RESPONSE_INIT } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Meta, Title } from '@angular/platform-browser';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { ContentPage as ContentPageModel } from '../../../../models/site.model';
import { ContentApiService } from '../../../../services/content-api.service';
import { ContentPage } from './content-page';

const PRIVACY: ContentPageModel = {
  slug: 'privacy',
  title: 'מדיניות פרטיות',
  html:
    '<h2>איסוף מידע</h2><p>אנחנו שומרים רק את מה שצריך. ראו <a href="/page/terms">תקנון</a>' +
    ' ו<a href="https://example.com">אתר חיצוני</a>.</p>',
  seoTitle: null,
  seoDescription: 'איך החנות שומרת על הפרטים שלך',
  updatedAt: '2026-12-01T00:00:00Z',
};

describe('ContentPage', () => {
  let fixture: ComponentFixture<ContentPage>;
  let respond: () => Observable<ContentPageModel>;
  let response: { status?: number };
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את העמוד /page/privacy. */
  async function open(): Promise<void> {
    TestBed.configureTestingModule({
      imports: [ContentPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ slug: 'privacy' })) } },
        { provide: ContentApiService, useValue: { getPage: () => respond() } },
        { provide: RESPONSE_INIT, useValue: response },
      ],
    });
    fixture = TestBed.createComponent(ContentPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    respond = () => of(PRIVACY);
    response = {};
  });

  it('shows the page the owner wrote, with its title in the tab', async () => {
    await open();

    expect(el().querySelector('h1')?.textContent).toBe('מדיניות פרטיות');
    expect(el().querySelector('.body h2')?.textContent).toBe('איסוף מידע');
    expect(TestBed.inject(Title).getTitle()).toBe('מדיניות פרטיות · פיניש');
    expect(TestBed.inject(Meta).getTag('name="description"')?.content).toBe(PRIVACY.seoDescription);
  });

  it('opens a link to another page of the site without reloading, and leaves outside links alone', async () => {
    await open();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const [inside, outside] = el().querySelectorAll<HTMLAnchorElement>('.body a');

    const insideClick = new MouseEvent('click', { bubbles: true, cancelable: true, button: 0 });
    inside.dispatchEvent(insideClick);
    const outsideClick = new MouseEvent('click', { bubbles: true, cancelable: true, button: 0 });
    outside.dispatchEvent(outsideClick);

    expect(insideClick.defaultPrevented).toBe(true);
    expect(navigate).toHaveBeenCalledWith('/page/terms');
    expect(outsideClick.defaultPrevented).toBe(false);
    expect(navigate).toHaveBeenCalledTimes(1);
  });

  it('answers 404 for a page that does not exist or is still empty', async () => {
    respond = () => throwError(() => new ApiError(404, 'העמוד לא נמצא.', null, {}, null, null));

    await open();

    expect(el().querySelector('app-not-found-page')).not.toBeNull();
    expect(response.status).toBe(404);
  });

  it('answers 503 when the page could not be loaded', async () => {
    respond = () => throwError(() => new ApiError(0, 'אין חיבור', null, {}, null, null));

    await open();

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('לא הצלחנו לטעון');
    expect(response.status).toBe(503);
    expect(TestBed.inject(Title).getTitle()).toBe('שגיאה בטעינת העמוד · פיניש');
  });
});
