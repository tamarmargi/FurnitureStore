import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SiteInfo } from '../../../models/site.model';
import { SiteFooter } from './site-footer';

/** פרטי אתר לבדיקה, עם עמודי התוכן שיש בהם תוכן. */
function site(pages: SiteInfo['pages']): SiteInfo {
  return { storeName: 'פיניש', address: '', phone: '', openingHours: '', showroomImages: [], topBar: [], pages };
}

describe('SiteFooter', () => {
  let fixture: ComponentFixture<SiteFooter>;
  const infoLinks = () =>
    [...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLAnchorElement>('nav[aria-labelledby="footer-info"] a')].map(
      (a) => [a.textContent?.trim(), a.getAttribute('href')],
    );

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [SiteFooter], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(SiteFooter);
    fixture.componentRef.setInput('storeName', 'פיניש');
  });

  it('links only to the content pages that have content, with the titles the owner set (D73)', async () => {
    fixture.componentRef.setInput('site', site([{ slug: 'about', title: 'מי אנחנו' }, { slug: 'terms', title: 'תקנון' }]));
    await fixture.whenStable();

    expect(infoLinks()).toEqual([
      ['מי אנחנו', '/page/about'],
      ['תקנון', '/page/terms'],
      ['צור קשר', '/contact'],
    ]);
  });

  it('shows only the contact link when no page has content yet, or an older server sends no pages', async () => {
    fixture.componentRef.setInput('site', site([]));
    await fixture.whenStable();
    expect(infoLinks()).toEqual([['צור קשר', '/contact']]);

    fixture.componentRef.setInput('site', site(undefined));
    await fixture.whenStable();
    expect(infoLinks()).toEqual([['צור קשר', '/contact']]);
  });
});
