import { SiteInfo } from '../../models/site.model';
import { ProductDetails } from '../../models/product-details.model';
import { absoluteUrl } from './site-origin';
import { shorten, SITE_NAME } from './seo.service';

const CONTEXT = 'https://schema.org';

/** One step in a breadcrumb trail: its name and its path on the site. */
export interface CrumbLink {
  name: string;
  path: string;
}

/**
 * החנות כעסק מקומי (FurnitureStore) לכרטיס העסק בחיפוש ובמפות (D57), רק עם הפרטים שמולאו. שעות הפתיחה הן טקסט חופשי
 * (D35) ש-schema.org לא יודע לקרוא, ולכן נשארות בפרופיל Google Business.
 */
export function storeJsonLd(site: SiteInfo | null, origin: string, logo: string): object {
  const data: Record<string, unknown> = {
    '@context': CONTEXT,
    '@type': 'FurnitureStore',
    name: SITE_NAME,
    url: `${origin}/`,
    logo: absoluteUrl(origin, logo),
    image: absoluteUrl(origin, site?.showroomImages[0] || logo),
  };
  if (site?.phone.trim()) data['telephone'] = site.phone.trim();
  if (site?.address.trim()) {
    data['address'] = {
      '@type': 'PostalAddress',
      streetAddress: site.address.trim(),
      addressCountry: 'IL',
    };
  }
  return data;
}

/** שרשרת פירורי הלחם (BreadcrumbList), מעמוד הבית ועד העמוד הנוכחי. */
export function breadcrumbJsonLd(crumbs: CrumbLink[], origin: string): object {
  return {
    '@context': CONTEXT,
    '@type': 'BreadcrumbList',
    itemListElement: crumbs.map((crumb, index) => ({
      '@type': 'ListItem',
      position: index + 1,
      name: crumb.name,
      item: absoluteUrl(origin, crumb.path),
    })),
  };
}

/**
 * מוצר עם המחיר והזמינות (Product/Offer). המחיר הוא המחיר לתשלום (אחרי מבצע), כמו בעמוד: הנמוך הוא Price של השרת,
 * והגבוה — המחיר הגבוה מבין הווריאציות שאפשר לקנות. כשיש כמה מחירים — AggregateOffer; מוצר "מחיר לפי הצעה" יוצא
 * בלי הצעת מחיר.
 */
export function productJsonLd(product: ProductDetails, origin: string, path: string): object {
  const url = absoluteUrl(origin, path);
  const data: Record<string, unknown> = {
    '@context': CONTEXT,
    '@type': 'Product',
    name: product.name,
    sku: product.sku,
    url,
    image: product.images.map((i) => absoluteUrl(origin, i.url)).filter((u) => u !== null),
  };
  const description = shorten(product.description || product.shortLine, 5000);
  if (description) data['description'] = description;
  if (product.brand) data['brand'] = { '@type': 'Brand', name: product.brand.name };

  // minPrice and maxPrice are the regular (before sale) range; price is what the customer pays (D23).
  const low = product.price;
  const paid = product.variants.filter((v) => v.isAvailable && v.price !== null).map((v) => v.price!);
  const high = low === null ? null : Math.max(low, ...paid);
  if (!product.isPriceOnRequest && low !== null) {
    const common = {
      priceCurrency: 'ILS',
      availability: `${CONTEXT}/${availabilityOf(product)}`,
      itemCondition: `${CONTEXT}/NewCondition`,
      url,
    };
    data['offers'] =
      high !== null && high > low
        ? {
            '@type': 'AggregateOffer',
            lowPrice: low,
            highPrice: high,
            offerCount: product.variants.length,
            ...common,
          }
        : { '@type': 'Offer', price: low, ...common };
  }
  return data;
}

/** במלאי, בהזמנה אישית (כשרק וריאציות "בהזמנה" זמינות), או אזל. */
function availabilityOf(product: ProductDetails): string {
  if (product.isInStock) return 'InStock';
  return product.variants.some((v) => v.isAvailable && v.isMadeToOrder) ? 'MadeToOrder' : 'OutOfStock';
}
