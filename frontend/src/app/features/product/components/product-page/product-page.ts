import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { categoryLink, SITE_LINKS } from '../../../../core/layout/site-links';
import { SeoService } from '../../../../core/seo/seo.service';
import { SITE_ORIGIN } from '../../../../core/seo/site-origin';
import { breadcrumbJsonLd, productJsonLd } from '../../../../core/seo/structured-data';
import { mainLabel, PRODUCT_LABELS } from '../../../../shared/labels';
import { ProductCard } from '../../../catalog/components/product-card/product-card';
import { LeadForm, ProductLeadType } from '../../../leads/components/lead-form/lead-form';
import { NotFoundPage } from '../../../errors/components/not-found-page/not-found-page';
import { ProductPageState } from '../../product-page.state';
import { AddToCart } from '../add-to-cart/add-to-cart';
import { Gallery } from '../gallery/gallery';
import { PriceBox } from '../price-box/price-box';
import { ProductTabs } from '../product-tabs/product-tabs';
import { VariantPicker } from '../variant-picker/variant-picker';

/**
 * The product page, /product/{slug} (T-23, F06–F09): breadcrumbs, gallery, name, price, choices, add to cart and
 * the information tabs. A missing or hidden product answers 404 and offers similar products (R3). "יש לך שאלה על
 * הדגם?" on every product and "לקבלת הצעת מחיר" on a made-to-order one open their form in place (T-25, D53).
 */
@Component({
  selector: 'app-product-page',
  imports: [
    RouterLink,
    Gallery,
    VariantPicker,
    PriceBox,
    AddToCart,
    ProductTabs,
    ProductCard,
    NotFoundPage,
    LeadForm,
  ],
  templateUrl: './product-page.html',
  styleUrl: './product-page.scss',
  providers: [ProductPageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductPage {
  protected readonly state = inject(ProductPageState);
  protected readonly links = SITE_LINKS;
  protected readonly categoryLink = categoryLink;
  /** The lead form open under its button, if any. */
  protected readonly openForm = signal<ProductLeadType | null>(null);
  /** The open form is sending: it stays open until the server answers. */
  protected readonly formSending = signal(false);
  private readonly questionButton = viewChild<ElementRef<HTMLButtonElement>>('questionButton');
  private readonly quoteButton = viewChild<ElementRef<HTMLButtonElement>>('quoteButton');
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly label = computed(() => {
    const p = this.state.product();
    const label = p ? mainLabel(p.labels) : null;
    return label ? { key: label, text: PRODUCT_LABELS[label] } : null;
  });

  protected readonly soldOut = computed(() => {
    const p = this.state.product();
    return !!p && !p.isPriceOnRequest && !this.state.variant()?.isAvailable;
  });

  /**
   * קובע את פרטי העמוד למנועי חיפוש ולשיתוף (כותרת, תיאור, תמונה ראשית, נתוני מוצר ופירורי לחם), וסוגר טופס פתוח
   * כשעוברים למוצר אחר.
   */
  constructor() {
    const seo = inject(SeoService);
    const origin = inject(SITE_ORIGIN);
    effect(() => {
      const p = this.state.product();
      if (!p) return;
      const path = `/product/${encodeURIComponent(p.slug)}`;
      const crumbs = [
        { name: 'עמוד הבית', path: SITE_LINKS.home },
        ...p.breadcrumbs.map((b) => ({ name: b.name, path: categoryLink(b.path) })),
        { name: p.name, path },
      ];
      seo.set({
        title: p.seoTitle || p.name,
        description: p.seoDescription || p.shortLine || p.description,
        image: (p.images.find((i) => i.isMain) ?? p.images[0])?.url,
        type: 'product',
        canonical: path,
        jsonLd: [productJsonLd(p, origin, path), breadcrumbJsonLd(crumbs, origin)],
      });
    });
    effect(() => {
      this.state.product();
      untracked(() => this.openForm.set(null));
    });
  }

  /** פותח טופס במקומו ומעביר את הפוקוס לשדה הראשון שלו. */
  protected open(type: ProductLeadType): void {
    this.openForm.set(type);
    afterNextRender(
      () => this.host.nativeElement.querySelector<HTMLElement>(`#${type}-form input`)?.focus(),
      { injector: this.injector },
    );
  }

  /** סוגר את הטופס (אחרי שליחה או ביטול) ומחזיר את הפוקוס לכפתור שפתח אותו. */
  protected closeForm(): void {
    const closing = this.openForm();
    this.openForm.set(null);
    this.formSending.set(false);
    afterNextRender(
      () =>
        (closing === 'quote' ? this.quoteButton() : this.questionButton())?.nativeElement.focus(),
      { injector: this.injector },
    );
  }
}
