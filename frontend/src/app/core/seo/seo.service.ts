import { DOCUMENT } from '@angular/common';
import { inject, Injectable } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { ActivatedRouteSnapshot, ResolveEnd, Router, TitleStrategy } from '@angular/router';
import { filter } from 'rxjs';
import { absoluteUrl, SITE_ORIGIN } from './site-origin';

/** The name after every page title, and the site name in Open Graph. */
export const SITE_NAME = 'פיניש';

/** Used when a page has no description of its own (the same text as in index.html). */
export const DEFAULT_DESCRIPTION =
  'פיניש · ריהוט ומזרנים. גימור מושלם לבית: חדרי שינה, מערכות ישיבה, ספריות קודש ומזרנים, עם הובלה והרכבה עד הבית ועד 12 תשלומים.';

/** The picture shown when a link to a page without a picture of its own is shared (D57): the logo on turquoise. */
export const DEFAULT_SHARE_IMAGE = '/brand/share.png';

/** The store's logo for structured data. */
export const LOGO = '/brand/logo-full.webp';

/** Search engines read up to about 160 characters of a description. */
export const MAX_DESCRIPTION = 160;

/** What a page tells search engines and link previews (T-50, F36). */
export interface SeoPage {
  /** The page title, e.g. "מיטה זוגית". The site name is added after it unless the title already has it. */
  title: string;
  description?: string | null;
  /** A path on the site or a full address. Without one, the logo picture. */
  image?: string | null;
  type?: 'website' | 'product';
  /** The address search engines should keep for this page (path and query). Without one, the path without query. */
  canonical?: string;
  noindex?: boolean;
  /** Schema.org objects, each written as its own JSON-LD script. */
  jsonLd?: object[];
}

/**
 * Title, description, canonical link, robots, Open Graph and JSON-LD for every page (T-50). At the start of each
 * navigation everything goes back to the defaults of the new route (its title, the default description and picture,
 * the address without query, and noindex when the route has data.noindex), so a page that sets nothing never keeps
 * the previous page's details. A page with content of its own calls set() once its data arrives. On the server the
 * tags are written into the HTML, so crawlers and link previews get them without running scripts.
 */
@Injectable({ providedIn: 'root' })
export class SeoService {
  private readonly document = inject(DOCUMENT);
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly router = inject(Router);
  private readonly origin = inject(SITE_ORIGIN);

  /** The path of the last page the defaults were applied to. */
  private path: string | null = null;

  /**
   * מאפס לברירות המחדל כשעוברים לעמוד אחר, לפני שהרכיבים שלו נוצרים (ResolveEnd קורה לפני ההפעלה). שינוי של
   * הפרמטרים בלבד (סינון, מיון, "טען עוד") נשאר באותו עמוד, והעמוד עצמו מעדכן את מה שתלוי בהם.
   */
  constructor() {
    this.router.events
      .pipe(filter((e): e is ResolveEnd => e instanceof ResolveEnd))
      .subscribe((event) => {
        const path = pathOf(event.urlAfterRedirects);
        if (path === this.path) return;
        this.path = path;
        this.applyDefaults(event.state.root, path);
      });
  }

  /** קובע את כל פרטי העמוד: כותרת, תיאור, תמונה, כתובת קנונית, אינדוקס ונתונים מובנים. */
  set(page: SeoPage): void {
    // A title that already names the store (the home page) is kept as is.
    const fullTitle = page.title.includes(SITE_NAME) ? page.title : `${page.title} · ${SITE_NAME}`;
    const description = shorten(page.description) || DEFAULT_DESCRIPTION;
    const url = this.absolute(page.canonical ?? pathOf(this.router.url));
    const image = this.absolute(page.image || DEFAULT_SHARE_IMAGE);

    this.title.setTitle(fullTitle);
    this.tag('name', 'description', description);
    this.tag('name', 'robots', page.noindex ? 'noindex, follow' : null);
    this.tag('property', 'og:site_name', SITE_NAME);
    this.tag('property', 'og:locale', 'he_IL');
    this.tag('property', 'og:type', page.type ?? 'website');
    this.tag('property', 'og:title', page.title || SITE_NAME);
    this.tag('property', 'og:description', description);
    this.tag('property', 'og:url', page.noindex ? null : url);
    this.tag('property', 'og:image', image);
    this.tag('name', 'twitter:card', 'summary_large_image');
    this.setCanonical(page.noindex ? null : url);
    this.setJsonLd(page.jsonLd ?? []);
  }

  /** מסמן שהעמוד לא יאונדקס (לא נמצא, שגיאה), ומוריד כתובת קנונית ונתונים מובנים. */
  noindex(title: string): void {
    this.set({ title, noindex: true });
  }

  /** ברירות המחדל של הנתיב: הכותרת שלו, הכתובת בלי פרמטרים, ו-noindex כשהנתיב או אחד מאבותיו ביקשו. */
  private applyDefaults(root: ActivatedRouteSnapshot, path: string): void {
    let route: ActivatedRouteSnapshot | null = root;
    let title: string | undefined;
    let noindex = false;
    while (route) {
      title = route.title ?? title;
      noindex ||= route.data['noindex'] === true;
      route = route.firstChild;
    }
    this.set({
      title: (title ?? SITE_NAME).replace(new RegExp(`\\s*·\\s*${SITE_NAME}$`), ''),
      canonical: path,
      noindex,
    });
  }

  /** כתובת מלאה לפי כתובת האתר. */
  private absolute(url: string): string {
    return absoluteUrl(this.origin, url) ?? url;
  }

  /** קובע תגית meta, או מוחק אותה כשהערך null. */
  private tag(attribute: 'name' | 'property', key: string, content: string | null): void {
    const selector = `${attribute}="${key}"`;
    if (content === null) this.meta.removeTag(selector);
    else this.meta.updateTag({ [attribute]: key, content }, selector);
  }

  /** קובע את link rel=canonical (גם זה שהגיע מהשרת), או מוחק אותו. */
  private setCanonical(url: string | null): void {
    const head = this.document.head;
    let link = head.querySelector<HTMLLinkElement>('link[rel="canonical"]');
    if (url === null) {
      link?.remove();
      return;
    }
    if (!link) {
      link = this.document.createElement('link');
      link.setAttribute('rel', 'canonical');
      head.appendChild(link);
    }
    link.setAttribute('href', url);
  }

  /** מחליף את סקריפטי ה-JSON-LD של העמוד הקודם בחדשים. "<" מקודד כדי שטקסט לא יוכל לסגור את התגית. */
  private setJsonLd(items: object[]): void {
    const head = this.document.head;
    head.querySelectorAll('script[data-seo]').forEach((s) => s.remove());
    for (const item of items) {
      const script = this.document.createElement('script');
      script.setAttribute('type', 'application/ld+json');
      script.setAttribute('data-seo', '');
      script.textContent = JSON.stringify(item).replace(/</g, '\\u003c');
      head.appendChild(script);
    }
  }
}

/**
 * Route titles are applied by SeoService when the page changes. Angular's default strategy would put the route title
 * back after every navigation, also a filter or sort change, over the title the page set (e.g. "ספות · אפור").
 */
@Injectable({ providedIn: 'root' })
export class SeoTitleStrategy extends TitleStrategy {
  /** לא עושה כלום: SeoService קובע את הכותרת. */
  override updateTitle(): void {}
}

/** הנתיב בלי פרמטרים ובלי עוגן. */
export function pathOf(url: string): string {
  return url.split(/[?#]/)[0] || '/';
}

/** The named entities the content editor writes; numeric ones are read by their code. */
const ENTITIES: Record<string, string> = { nbsp: ' ', amp: '&', quot: '"', apos: "'", lt: '<', gt: '>' };

/** מפענח ישויות HTML (&nbsp;, &quot;, &#39; וכו'); ישות לא מוכרת נשארת כמו שהיא. */
function decodeEntities(text: string): string {
  return text.replace(/&(#x[0-9a-f]+|#\d+|[a-z]+);/gi, (entity, name: string) => {
    if (name[0] !== '#') return ENTITIES[name.toLowerCase()] ?? entity;
    const code = name[1] === 'x' || name[1] === 'X' ? parseInt(name.slice(2), 16) : parseInt(name.slice(1), 10);
    return code > 0 && code <= 0x10ffff ? String.fromCodePoint(code) : entity;
  });
}

/**
 * טקסט פשוט בשורה אחת (בלי תגיות, עם ישויות מפוענחות), מקוצר עד MAX_DESCRIPTION תווים בגבול של מילה; ריק כשאין
 * טקסט.
 */
export function shorten(text: string | null | undefined, max = MAX_DESCRIPTION): string {
  const plain = decodeEntities((text ?? '').replace(/<[^>]*>/g, ' '))
    .replace(/\s+/g, ' ')
    .trim();
  if (plain.length <= max) return plain;
  const cut = plain.slice(0, max - 1);
  const space = cut.lastIndexOf(' ');
  return `${(space > max / 2 ? cut.slice(0, space) : cut).trimEnd()}…`;
}
