import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { categoryLink, SITE_LINKS } from '../../../../core/layout/site-links';
import { mainLabel, PRODUCT_LABELS } from '../../../../shared/labels';
import { ProductCard } from '../../../catalog/components/product-card/product-card';
import { NotFoundPage } from '../../../errors/components/not-found-page/not-found-page';
import { ProductPageState } from '../../product-page.state';
import { AddToCart } from '../add-to-cart/add-to-cart';
import { Gallery } from '../gallery/gallery';
import { PriceBox } from '../price-box/price-box';
import { ProductTabs } from '../product-tabs/product-tabs';
import { VariantPicker } from '../variant-picker/variant-picker';

/**
 * The product page, /product/{slug} (T-23, F06–F09): breadcrumbs, gallery, name, price, choices, add to cart and
 * the information tabs. A missing or hidden product answers 404 and offers similar products (R3).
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

  protected readonly label = computed(() => {
    const p = this.state.product();
    const label = p ? mainLabel(p.labels) : null;
    return label ? { key: label, text: PRODUCT_LABELS[label] } : null;
  });

  protected readonly soldOut = computed(() => {
    const p = this.state.product();
    return !!p && !p.isPriceOnRequest && !this.state.variant()?.isAvailable;
  });

  /** קובע את כותרת הלשונית לפי שם המוצר. */
  constructor() {
    const title = inject(Title);
    effect(() => {
      const p = this.state.product();
      if (p) title.setTitle(`${p.seoTitle || p.name} · פיניש`);
      else if (this.state.status() === 'notFound') title.setTitle('המוצר אינו זמין · פיניש');
    });
  }
}
