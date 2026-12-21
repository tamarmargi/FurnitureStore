import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, TitleStrategy } from '@angular/router';
import { DEFAULT_DESCRIPTION, MAX_DESCRIPTION, SeoService, SeoTitleStrategy, shorten } from './seo.service';
import { SITE_ORIGIN } from './site-origin';

@Component({ template: '' })
class Blank {}

describe('SeoService', () => {
  let seo: SeoService;
  let router: Router;
  const head = () => document.head;
  const meta = (key: string) =>
    head().querySelector<HTMLMetaElement>(`meta[name="${key}"], meta[property="${key}"]`)?.content ?? null;
  const canonical = () => head().querySelector<HTMLLinkElement>('link[rel="canonical"]')?.getAttribute('href') ?? null;
  const jsonLd = () =>
    [...head().querySelectorAll('script[data-seo]')].map((s) => s.textContent ?? '');

  beforeEach(() => {
    head().querySelectorAll('meta[name], meta[property], link[rel="canonical"], script[data-seo]').forEach((e) => e.remove());
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'sofas', title: 'ספות · פיניש', component: Blank },
          { path: 'cart', title: 'סל הקניות · פיניש', data: { noindex: true }, component: Blank },
        ]),
        { provide: SITE_ORIGIN, useValue: 'https://shop.test' },
        { provide: TitleStrategy, useExisting: SeoTitleStrategy },
      ],
    });
    seo = TestBed.inject(SeoService);
    router = TestBed.inject(Router);
  });

  it('writes the title, description, picture, canonical address and Open Graph of a page', () => {
    seo.set({
      title: 'ספה דגם פראג',
      description: 'ספה תלת מושבית',
      image: '/images/prague.webp',
      type: 'product',
      canonical: '/product/prague',
    });

    expect(document.title).toBe('ספה דגם פראג · פיניש');
    expect(meta('description')).toBe('ספה תלת מושבית');
    expect(meta('og:title')).toBe('ספה דגם פראג');
    expect(meta('og:type')).toBe('product');
    expect(meta('og:image')).toBe('https://shop.test/images/prague.webp');
    expect(meta('og:url')).toBe('https://shop.test/product/prague');
    expect(canonical()).toBe('https://shop.test/product/prague');
    expect(meta('robots')).toBeNull();
    expect(head().querySelectorAll('meta[name="description"]').length).toBe(1);
  });

  it('falls back to the default description and the logo picture, and keeps a title that names the store', () => {
    seo.set({ title: 'פיניש · ריהוט ומזרנים' });

    expect(document.title).toBe('פיניש · ריהוט ומזרנים');
    expect(meta('description')).toBe(DEFAULT_DESCRIPTION);
    expect(meta('og:image')).toBe('https://shop.test/brand/share.png');
  });

  it('marks a page noindex and drops its canonical address and structured data', () => {
    seo.set({ title: 'מוצר', canonical: '/product/x', jsonLd: [{ '@type': 'Product' }] });

    seo.noindex('העמוד לא נמצא');

    expect(meta('robots')).toBe('noindex, follow');
    expect(canonical()).toBeNull();
    expect(meta('og:url')).toBeNull();
    expect(jsonLd()).toEqual([]);
  });

  it('writes each JSON-LD object once, and text cannot close the script tag', () => {
    seo.set({ title: 'א', jsonLd: [{ name: '</script><script>alert(1)</script>' }, { '@type': 'BreadcrumbList' }] });
    seo.set({ title: 'א', jsonLd: [{ name: '</script><script>alert(1)</script>' }] });

    expect(jsonLd()).toEqual(['{"name":"\\u003c/script>\\u003cscript>alert(1)\\u003c/script>"}']);
    expect(JSON.parse(jsonLd()[0]).name).toBe('</script><script>alert(1)</script>');
  });

  it("starts every new page from its route's defaults: title, address without query and noindex", async () => {
    seo.set({ title: 'מוצר', description: 'תיאור', jsonLd: [{ '@type': 'Product' }] });

    await router.navigateByUrl('/sofas?sort=newest');
    expect(document.title).toBe('ספות · פיניש');
    expect(meta('og:title')).toBe('ספות');
    expect(meta('description')).toBe(DEFAULT_DESCRIPTION);
    expect(canonical()).toBe('https://shop.test/sofas');
    expect(jsonLd()).toEqual([]);

    await router.navigateByUrl('/cart');
    expect(meta('robots')).toBe('noindex, follow');
    expect(canonical()).toBeNull();
  });

  it('keeps what the page set when only the query changes (filter, sort, "טען עוד")', async () => {
    await router.navigateByUrl('/sofas');
    seo.set({ title: 'ספות · אפור', canonical: '/sofas?attr=color:1', jsonLd: [{ '@type': 'BreadcrumbList' }] });

    await router.navigateByUrl('/sofas?attr=color:1&sort=newest');

    expect(document.title).toBe('ספות · אפור · פיניש');
    expect(canonical()).toBe('https://shop.test/sofas?attr=color:1');
    expect(jsonLd().length).toBe(1);
  });
});

describe('shorten', () => {
  it('turns HTML into one line of plain text', () => {
    expect(shorten('<h2>אודות</h2>\n<p>חנות   משפחתית</p>')).toBe('אודות חנות משפחתית');
    expect(shorten(null)).toBe('');
  });

  it('reads HTML entities from the content editor', () => {
    expect(shorten('<p>מבצע&nbsp;&quot;חורף&quot; &amp; עוד&#33; &#x41; &unknown;</p>')).toBe('מבצע "חורף" & עוד! A &unknown;');
  });

  it('cuts a long text at a word boundary, with an ellipsis', () => {
    const text = 'מילה '.repeat(60);

    const short = shorten(text);

    expect(short.length).toBeLessThanOrEqual(MAX_DESCRIPTION);
    expect(short.endsWith('מילה…')).toBe(true);
  });
});
