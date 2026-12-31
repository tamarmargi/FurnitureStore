import { ProductDetails, ProductVariant } from '../../models/product-details.model';
import { SiteInfo } from '../../models/site.model';
import { breadcrumbJsonLd, productJsonLd, storeJsonLd } from './structured-data';

const ORIGIN = 'https://shop.test';

/** וריאציה לבדיקה, זמינה במלאי כברירת מחדל. */
function variant(overrides: Partial<ProductVariant> = {}): ProductVariant {
  return {
    id: 1,
    sku: 'V-1',
    optionIds: [],
    regularPrice: 1000,
    price: 1000,
    savings: null,
    isAvailable: true,
    isMadeToOrder: false,
    leadTimeMinDays: null,
    leadTimeMaxDays: null,
    ...overrides,
  };
}

/** מוצר לבדיקה במחיר אחד. */
function product(overrides: Partial<ProductDetails> = {}): ProductDetails {
  return {
    id: 7,
    name: 'ספה דגם פראג',
    slug: 'prague',
    sku: 'S-7',
    shortLine: 'ספה תלת מושבית',
    description: null,
    careInstructions: null,
    brand: null,
    breadcrumbs: [],
    isPriceOnRequest: false,
    minPrice: 1000,
    maxPrice: 1000,
    price: 1000,
    compareAtPrice: null,
    savings: null,
    isOnSale: false,
    isInStock: true,
    labels: [],
    width: null,
    depth: null,
    height: null,
    warrantyYears: null,
    leadTimeMinDays: null,
    leadTimeMaxDays: null,
    deliveryFee: 0,
    videoUrl: null,
    seoTitle: null,
    seoDescription: null,
    images: [{ url: '/images/prague.webp', alt: null, isMain: true, optionId: null }],
    variantAttributes: [],
    variants: [variant()],
    priceOptions: [],
    addons: [],
    specs: [],
    similarProducts: [],
    completeTheRoom: [],
    ...overrides,
  };
}

describe('productJsonLd', () => {
  it('gives one price as an Offer in shekels, with full addresses', () => {
    const data = productJsonLd(product({ brand: { id: 1, name: 'ייצור עצמי', logoUrl: null } }), ORIGIN, '/product/prague');

    expect(data).toEqual({
      '@context': 'https://schema.org',
      '@type': 'Product',
      name: 'ספה דגם פראג',
      sku: 'S-7',
      url: 'https://shop.test/product/prague',
      image: ['https://shop.test/images/prague.webp'],
      description: 'ספה תלת מושבית',
      brand: { '@type': 'Brand', name: 'ייצור עצמי' },
      offers: {
        '@type': 'Offer',
        price: 1000,
        priceCurrency: 'ILS',
        availability: 'https://schema.org/InStock',
        itemCondition: 'https://schema.org/NewCondition',
        url: 'https://shop.test/product/prague',
      },
    });
  });

  it('gives a price range of the variants that can be bought as an AggregateOffer', () => {
    const data = productJsonLd(
      product({
        price: 900,
        variants: [
          variant({ price: 900 }),
          variant({ id: 2, price: 1400 }),
          variant({ id: 3, price: 5000, isAvailable: false }),
        ],
      }),
      ORIGIN,
      '/product/prague',
    ) as { offers: Record<string, unknown> };

    expect(data.offers).toEqual(
      expect.objectContaining({ '@type': 'AggregateOffer', lowPrice: 900, highPrice: 1400, offerCount: 3 }),
    );
  });

  it('gives the sale price that is paid, not the regular price', () => {
    const data = productJsonLd(
      product({ minPrice: 3000, maxPrice: 3000, price: 2500, variants: [variant({ regularPrice: 3000, price: 2500 })] }),
      ORIGIN,
      '/product/prague',
    ) as { offers: Record<string, unknown> };

    expect(data.offers).toEqual(expect.objectContaining({ '@type': 'Offer', price: 2500 }));
  });

  it('leaves the price out of a "price on request" product', () => {
    const data = productJsonLd(
      product({ isPriceOnRequest: true, minPrice: null, maxPrice: null, price: null }),
      ORIGIN,
      '/product/prague',
    );

    expect(data).not.toHaveProperty('offers');
  });

  it('says made to order when only made-to-order variants can be bought, and out of stock when none can', () => {
    const madeToOrder = productJsonLd(
      product({ isInStock: false, variants: [variant({ isMadeToOrder: true })] }),
      ORIGIN,
      '/product/prague',
    ) as { offers: { availability: string } };
    const soldOut = productJsonLd(
      product({ isInStock: false, variants: [variant({ isAvailable: false })] }),
      ORIGIN,
      '/product/prague',
    ) as { offers: { availability: string } };

    expect(madeToOrder.offers.availability).toBe('https://schema.org/MadeToOrder');
    expect(soldOut.offers.availability).toBe('https://schema.org/OutOfStock');
  });
});

describe('storeJsonLd', () => {
  const site: SiteInfo = {
    storeName: 'החנות',
    address: ' הרצל 10, בני ברק ',
    phone: '03-1234567',
    openingHours: 'א-ה 10:00-20:00',
    showroomImages: ['/media/showroom.webp'],
    topBar: [],
  };

  it('gives the store with its address, phone and showroom photo', () => {
    expect(storeJsonLd(site, ORIGIN, '/brand/logo.webp')).toEqual({
      '@context': 'https://schema.org',
      '@type': 'FurnitureStore',
      name: 'פיניש',
      url: 'https://shop.test/',
      logo: 'https://shop.test/brand/logo.webp',
      image: 'https://shop.test/media/showroom.webp',
      telephone: '03-1234567',
      address: { '@type': 'PostalAddress', streetAddress: 'הרצל 10, בני ברק', addressCountry: 'IL' },
    });
  });

  it('leaves out details the owner has not filled', () => {
    const data = storeJsonLd({ ...site, address: '', phone: ' ', showroomImages: [] }, ORIGIN, '/brand/logo.webp');

    expect(data).not.toHaveProperty('address');
    expect(data).not.toHaveProperty('telephone');
    expect(data).toHaveProperty('image', 'https://shop.test/brand/logo.webp');
  });
});

describe('breadcrumbJsonLd', () => {
  it('numbers the steps from 1 with full addresses', () => {
    expect(
      breadcrumbJsonLd(
        [
          { name: 'עמוד הבית', path: '/' },
          { name: 'סלון', path: '/category/living-room' },
        ],
        ORIGIN,
      ),
    ).toEqual({
      '@context': 'https://schema.org',
      '@type': 'BreadcrumbList',
      itemListElement: [
        { '@type': 'ListItem', position: 1, name: 'עמוד הבית', item: 'https://shop.test/' },
        { '@type': 'ListItem', position: 2, name: 'סלון', item: 'https://shop.test/category/living-room' },
      ],
    });
  });
});
