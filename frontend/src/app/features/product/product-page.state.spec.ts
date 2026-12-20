import { PLATFORM_ID, RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, Router } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { ApiError } from '../../core/api-error';
import { ProductDetails, ProductVariant } from '../../models/product-details.model';
import { CartApiService } from '../../services/cart-api.service';
import { ProductsApiService } from '../../services/products-api.service';
import { CartState } from '../cart/cart.state';
import { ProductPageState } from './product-page.state';

/** וריאציה לבדיקה במידה הנתונה. */
function variant(
  id: number,
  optionId: number,
  price: number,
  savings: number | null = null,
): ProductVariant {
  return {
    id,
    sku: `B-${id}`,
    optionIds: [optionId],
    regularPrice: price + (savings ?? 0),
    price,
    savings,
    isAvailable: true,
    isMadeToOrder: false,
    leadTimeMinDays: null,
    leadTimeMaxDays: null,
  };
}

/** מוצר לבדיקה: מידה קטנה (1,000 ₪) וגדולה במבצע (1,400 ₪ במקום 1,600 ₪), ותוספת פינוי. */
function product(overrides: Partial<ProductDetails> = {}): ProductDetails {
  return {
    id: 1,
    name: 'מיטה',
    slug: 'bed',
    sku: 'B-1',
    shortLine: null,
    description: 'תיאור',
    careInstructions: null,
    brand: null,
    breadcrumbs: [],
    isPriceOnRequest: false,
    minPrice: 1000,
    maxPrice: 1600,
    price: 1000,
    compareAtPrice: null,
    savings: null,
    isOnSale: false,
    isInStock: true,
    labels: [],
    width: 90,
    depth: 200,
    height: 100,
    warrantyYears: 5,
    leadTimeMinDays: 7,
    leadTimeMaxDays: 10,
    deliveryFee: 200,
    videoUrl: null,
    seoTitle: null,
    seoDescription: null,
    images: [],
    variantAttributes: [
      {
        id: 9,
        code: 'size',
        name: 'מידה',
        options: [
          { id: 91, label: 'קטן', hexColor: null, swatchUrl: null, isAvailable: true },
          { id: 92, label: 'גדול', hexColor: null, swatchUrl: null, isAvailable: true },
        ],
      },
    ],
    variants: [variant(11, 92, 1400, 200), variant(10, 91, 1000)],
    priceOptions: [],
    addons: [{ id: 5, name: 'פינוי', priceDelta: 250 }],
    specs: [],
    ...overrides,
  };
}

describe('ProductPageState', () => {
  let getProduct: ReturnType<typeof vi.fn>;
  let addItem: ReturnType<typeof vi.fn>;
  let navigateByUrl: ReturnType<typeof vi.fn>;
  let cartUpdate: ReturnType<typeof vi.fn>;

  /** יוצר את ה-state לכתובת /product/{slug}, ובשרת (עם RESPONSE_INIT) כשניתן response. */
  function create(slug = 'bed', response?: ResponseInit): ProductPageState {
    TestBed.configureTestingModule({
      providers: [
        ProductPageState,
        { provide: ProductsApiService, useValue: { getProduct } },
        { provide: CartApiService, useValue: { addItem } },
        { provide: CartState, useValue: { update: cartUpdate } },
        { provide: Router, useValue: { navigateByUrl } },
        {
          provide: ActivatedRoute,
          useValue: { paramMap: new BehaviorSubject<ParamMap>(convertToParamMap({ slug })) },
        },
        ...(response
          ? [
              { provide: RESPONSE_INIT, useValue: response },
              { provide: PLATFORM_ID, useValue: 'server' },
            ]
          : []),
      ],
    });
    return TestBed.inject(ProductPageState);
  }

  beforeEach(() => {
    getProduct = vi.fn(() => of(product()));
    addItem = vi.fn(() => of({ itemCount: 1, total: 1450 }));
    navigateByUrl = vi.fn();
    cartUpdate = vi.fn();
  });

  it('shows the product with the cheapest variant chosen and its exact price', () => {
    const state = create();

    expect(state.status()).toBe('ready');
    expect(state.variant()?.id).toBe(10);
    expect(state.price()).toBe(1000);
    expect(state.regularPrice()).toBeNull();
    expect(state.leadTime()).toEqual({ min: 7, max: 10 });
  });

  it('updates the price with the choice, the sale and the add-ons', () => {
    const state = create();

    state.choose(9, 92);
    state.toggleAddon(5);

    expect(state.price()).toBe(1650);
    expect(state.regularPrice()).toBe(1850);
  });

  it('adds the choice to the cart and updates the header from the answer', () => {
    const state = create();
    state.toggleAddon(5);
    state.setQuantity(2);

    state.addToCart();

    expect(addItem).toHaveBeenCalledWith({
      variantId: 10,
      quantity: 2,
      priceOptionIds: [],
      addonIds: [5],
    });
    expect(cartUpdate).toHaveBeenCalledWith({ itemCount: 1, total: 1450 });
    expect(state.addStatus()).toBe('added');
  });

  it('shows the server message when the cart refuses (e.g. not enough stock)', () => {
    addItem = vi.fn(() =>
      throwError(() => new ApiError(409, 'אין מספיק במלאי.', null, {}, null, null)),
    );
    const state = create();

    state.addToCart();

    expect(state.addStatus()).toBe('error');
    expect(state.addError()).toBe('אין מספיק במלאי.');
  });

  it('keeps the quantity between 1 and 99', () => {
    const state = create();

    state.setQuantity(0);
    expect(state.quantity()).toBe(1);
    state.setQuantity(500);
    expect(state.quantity()).toBe(99);
  });

  it('offers the similar products when the product is missing (404)', () => {
    const similar = [{ id: 3 }];
    getProduct = vi.fn(() =>
      throwError(
        () => new ApiError(404, 'המוצר אינו זמין.', null, {}, null, { similarProducts: similar }),
      ),
    );
    const state = create('gone');

    expect(state.status()).toBe('notFound');
    expect(state.similar()).toEqual(similar);
  });

  it('moves an old address to the current one: 301 on the server, address replaced in the browser', () => {
    getProduct = vi.fn(() => of(product({ slug: 'new-bed' })));
    const response: ResponseInit = { headers: new Headers({ 'Content-Type': 'text/html' }) };

    create('old-bed', response);

    expect(response.status).toBe(301);
    expect(navigateByUrl).toHaveBeenCalledWith('/product/new-bed', { replaceUrl: true });
    expect((response.headers as Headers).get('Content-Type')).toBe('text/html');
  });

  it('sends a deleted product to its category (movedTo)', () => {
    getProduct = vi.fn(() =>
      throwError(
        () =>
          new ApiError(404, 'המוצר אינו זמין.', null, {}, null, {
            similarProducts: [],
            movedTo: '/category/bedroom',
          }),
      ),
    );
    const response: ResponseInit = {};

    create('deleted', response);

    expect(response.status).toBe(301);
    expect(navigateByUrl).toHaveBeenCalledWith('/category/bedroom', { replaceUrl: true });
  });

  it('answers 503 on the server when the API cannot be reached, so the error page is not indexed', () => {
    getProduct = vi.fn(() => throwError(() => new ApiError(0, 'אין חיבור', null, {}, null, null)));
    const response: ResponseInit = {};

    const state = create('bed', response);

    expect(state.status()).toBe('error');
    expect(response.status).toBe(503);
  });

  it('sends the chosen price option with the line', () => {
    getProduct = vi.fn(() =>
      of(
        product({
          priceOptions: [
            {
              attributeId: 7,
              code: 'handles',
              name: 'ידיות',
              options: [
                {
                  id: 70,
                  label: 'שחור',
                  hexColor: null,
                  swatchUrl: null,
                  priceDelta: 0,
                  isAvailable: true,
                },
                {
                  id: 71,
                  label: 'זהב',
                  hexColor: null,
                  swatchUrl: null,
                  priceDelta: 150,
                  isAvailable: true,
                },
              ],
            },
          ],
        }),
      ),
    );
    const state = create();

    state.choosePriceOption(7, 71);
    state.addToCart();

    expect(state.price()).toBe(1150);
    expect(addItem).toHaveBeenCalledWith({
      variantId: 10,
      quantity: 1,
      priceOptionIds: [71],
      addonIds: [],
    });
  });

  it('cannot buy a "price on request" product', () => {
    getProduct = vi.fn(() =>
      of(
        product({
          isPriceOnRequest: true,
          variants: [{ ...variant(10, 91, 0), price: null, regularPrice: null }],
        }),
      ),
    );

    expect(create().canBuy()).toBe(false);
  });
});
