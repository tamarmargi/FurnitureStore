import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { shorten } from '../../../../../../core/seo/seo.service';
import { ProductEditState, textOf } from '../../product-edit.state';

/**
 * "SEO" (T-42 client, F36, D39, D57): the product's address (Latin letters, digits and hyphens; a suggestion from the
 * name; changing it keeps the old address as a 301), the title and description for search engines, and a preview of
 * how the result may look. Empty fields fall back to the name and the short line.
 */
@Component({
  selector: 'app-product-seo-tab',
  templateUrl: './seo-tab.html',
  styleUrls: ['../product-tabs.scss', './seo-tab.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeoTab {
  protected readonly state = inject(ProductEditState);
  private readonly api = inject(AdminProductEditApiService);
  protected readonly textOf = textOf;
  protected readonly suggesting = signal(false);

  protected readonly previewTitle = computed(() => {
    const d = this.state.draft();
    return `${d.seoTitle || d.name || 'שם המוצר'} · פיניש`;
  });
  protected readonly previewDescription = computed(() => {
    const d = this.state.draft();
    return shorten(d.seoDescription || d.shortLine || d.description) || 'התיאור הכללי של האתר';
  });
  /** The address changed from the saved one: the old one will move here with 301. */
  protected readonly slugChanged = computed(() => {
    const saved = this.state.saved()?.slug;
    const slug = this.state.draft().slug;
    return !!saved && !!slug && slug !== saved;
  });

  /** ממלא כתובת מוצעת מהשם (שעוד לא תפוסה). */
  protected suggest(): void {
    const name = this.state.draft().name.trim();
    if (!name) return;
    this.suggesting.set(true);
    this.api.suggestSlug(name, this.state.id()).subscribe({
      next: (slug) => {
        this.suggesting.set(false);
        this.state.patch({ slug });
      },
      error: () => this.suggesting.set(false),
    });
  }

  /** כתובת באותיות קטנות ובלי רווחים, כמו שהשרת שומר. */
  protected onSlug(value: string): void {
    this.state.patch({ slug: value.trim().toLowerCase().replace(/\s+/g, '-') });
  }
}
