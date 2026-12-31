import {
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { filter } from 'rxjs';
import { categoryLink, SITE_LINKS } from '../../../../core/layout/site-links';
import { Icon } from '../../../../shared/components/icon/icon';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { MIN_SUGGEST_LENGTH, SearchSuggestState } from '../../search-suggest.state';

/** One row in the suggestions list: a category, a product, or "all results". */
interface Option {
  id: string;
  kind: 'category' | 'product' | 'all';
  label: string;
  url: string;
  imageUrl?: string | null;
  price?: number | null;
  isPriceOnRequest?: boolean;
}

/**
 * The header search with suggestions (T-22, F02): matching categories, up to 6 products with image and price, and
 * "all results". Built as an ARIA 1.2 combobox: arrows move through the list, Enter opens the highlighted row (or
 * searches), Escape closes it. On the results page the field shows the current search.
 */
@Component({
  selector: 'app-search-box',
  imports: [Icon, ShekelPipe],
  templateUrl: './search-box.html',
  styleUrl: './search-box.scss',
  providers: [SearchSuggestState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(focusout)': 'onFocusOut($event)' },
})
export class SearchBox {
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly state = inject(SearchSuggestState);
  private readonly input = viewChild.required<ElementRef<HTMLInputElement>>('field');

  protected readonly text = signal('');
  protected readonly open = signal(false);
  protected readonly activeIndex = signal(-1);

  protected readonly options = computed<Option[]>(() => {
    const suggestions = this.state.suggestions();
    const q = this.text().trim();
    // Only suggestions that belong to the text in the field (not a previous search, e.g. after Back).
    if (!suggestions || q.length < MIN_SUGGEST_LENGTH || this.state.forText() !== q) return [];
    return [
      ...suggestions.categories.map((c) => ({
        id: `sb-c${c.id}`,
        kind: 'category' as const,
        label: c.name,
        url: categoryLink(c.path),
      })),
      ...suggestions.products.map((p) => ({
        id: `sb-p${p.id}`,
        kind: 'product' as const,
        label: p.name,
        url: `/product/${p.slug}`,
        imageUrl: p.imageUrl,
        price: p.price,
        isPriceOnRequest: p.isPriceOnRequest,
      })),
      { id: 'sb-all', kind: 'all' as const, label: `לכל התוצאות עבור "${suggestions.correctedQuery ?? q}"`, url: '' },
    ];
  });

  /** The list shows once there are at least 2 characters and an answer for them. */
  protected readonly expanded = computed(() => this.open() && this.options().length > 0);
  protected readonly hasProducts = computed(() => this.options().some((o) => o.kind !== 'all'));
  protected readonly activeId = computed(() => this.options()[this.activeIndex()]?.id ?? null);
  protected readonly announcement = computed(() => {
    if (!this.expanded()) return '';
    const count = this.options().length - 1;
    const corrected = this.state.suggestions()?.correctedQuery;
    const prefix = corrected ? `מציגים הצעות עבור "${corrected}". ` : '';
    return count ? `${prefix}${count} הצעות. אפשר לעבור ביניהן בחצים.` : 'לא נמצאו הצעות.';
  });

  /**
   * מסנכרן את השדה עם הכתובת: בעמוד התוצאות מציג את החיפוש הנוכחי, ובכל עמוד אחר מרוקן. רק כשהעמוד או החיפוש
   * השתנו, כך שסינון בעמוד התוצאות לא דורס טקסט שהלקוח מקליד. בנוסף גולל את השורה המסומנת לתוך החלון.
   */
  constructor() {
    let last: string | null = null;
    this.router.events
      .pipe(
        filter((e) => e instanceof NavigationEnd),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => {
        const tree = this.router.parseUrl(this.router.url);
        const onSearch = tree.root.children['primary']?.segments[0]?.path === 'search';
        // queryParamMap gives one string even when the address repeats q.
        const q = onSearch ? (tree.queryParamMap.get('q') ?? '') : '';
        const key = `${onSearch}|${q}`;
        if (key === last) return;
        last = key;
        this.text.set(q);
        this.state.reset();
        this.close();
      });

    afterRenderEffect(() => {
      const id = this.activeId();
      if (id && this.expanded()) {
        this.host.nativeElement.querySelector(`#${id}`)?.scrollIntoView({ block: 'nearest' });
      }
    });
  }

  /** עדכון בכל הקלדה: מעביר את הטקסט להצעות ופותח את החלון. */
  protected onInput(value: string): void {
    this.text.set(value);
    this.activeIndex.set(-1);
    this.open.set(true);
    this.state.type(value);
  }

  /** חצים, Enter ו-Escape בשדה, לפי דפוס ה-combobox של ARIA. */
  protected onKeydown(event: KeyboardEvent): void {
    const count = this.options().length;
    switch (event.key) {
      case 'ArrowDown':
        event.preventDefault();
        this.open.set(true);
        if (count) this.activeIndex.update((i) => (i + 1) % count);
        break;
      case 'ArrowUp':
        event.preventDefault();
        if (count) this.activeIndex.update((i) => (i <= 0 ? count - 1 : i - 1));
        break;
      case 'Escape':
        if (this.expanded()) {
          event.preventDefault();
          this.close();
        }
        break;
      case 'Enter': {
        event.preventDefault();
        const option = this.options()[this.activeIndex()];
        if (option && this.expanded()) this.choose(option);
        else this.search();
        break;
      }
    }
  }

  /** פותח את מה שנבחר ברשימה: קטגוריה, מוצר, או עמוד כל התוצאות. */
  protected choose(option: Option): void {
    if (option.kind === 'all') {
      this.search();
      return;
    }
    this.close();
    this.input().nativeElement.blur();
    this.router.navigateByUrl(option.url);
  }

  /** עובר לעמוד תוצאות החיפוש עם הטקסט שהוקלד; לא עושה כלום כשהשדה ריק. */
  protected search(): void {
    const q = this.text().trim();
    this.close();
    if (q) {
      // Closes the phone keyboard, so it does not cover the results.
      this.input().nativeElement.blur();
      this.router.navigate([SITE_LINKS.search], { queryParams: { q } });
    }
  }

  /** פותח את החלון שוב כשחוזרים לשדה, אם יש בו הצעות. */
  protected onFocus(): void {
    this.open.set(true);
  }

  /** סוגר כשהפוקוס עוזב את רכיב החיפוש כולו (Tab החוצה או לחיצה במקום אחר). */
  protected onFocusOut(event: FocusEvent): void {
    if (!this.host.nativeElement.contains(event.relatedTarget as Node | null)) {
      this.close();
    }
  }

  /** סוגר את רשימת ההצעות ומבטל את השורה המסומנת. */
  private close(): void {
    this.open.set(false);
    this.activeIndex.set(-1);
  }
}
