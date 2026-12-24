import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ProductCard as ProductCardModel } from '../../../../models/product.model';
import { ProductCard } from './product-card';

const BASE: ProductCardModel = {
  id: 1,
  name: 'מיטה מרופדת דגם לונדון',
  slug: 'london-bed',
  imageUrl: null,
  isPriceOnRequest: false,
  minPrice: 2890,
  maxPrice: 3400,
  price: 2890,
  compareAtPrice: null,
  savings: null,
  isOnSale: false,
  isInStock: true,
  labels: [],
  swatches: [],
};

describe('ProductCard', () => {
  let fixture: ComponentFixture<ProductCard>;
  const el = () => fixture.nativeElement as HTMLElement;
  const text = (selector: string) =>
    el().querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim();

  /** מציג כרטיס עם מוצר לדוגמה ששונו בו השדות הנתונים, ומחכה שיתייצב. */
  async function render(product: Partial<ProductCardModel>) {
    TestBed.configureTestingModule({ imports: [ProductCard], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(ProductCard);
    fixture.componentRef.setInput('product', { ...BASE, ...product });
    await fixture.whenStable();
  }

  it('shows the price range until a size is chosen, and links to the product page', async () => {
    await render({});

    expect(text('.price')).toBe('2,890 ₪ – 3,400 ₪');
    expect(el().querySelector('a.link')?.getAttribute('href')).toBe('/product/london-bed');
  });

  it('shows the sale price with the original price struck through', async () => {
    await render({ isOnSale: true, price: 8170, compareAtPrice: 9500, labels: ['Sale', 'New'] });

    expect(text('.price')).toBe('8,170 ₪');
    expect(text('.old')).toContain('9,500 ₪');
    expect(text('.tag')).toBe('מבצע');
  });

  it('shows "price on request" with a quote link instead of a price', async () => {
    await render({
      isPriceOnRequest: true,
      minPrice: null,
      maxPrice: null,
      price: null,
      labels: ['CustomMade'],
    });

    expect(el().querySelector('.price')).toBeNull();
    expect(text('.quote')).toBe('לקבלת הצעה');
    expect(text('.tag')).toBe('בייצור אישי');
  });

  it('keeps an out-of-stock product visible, lighter, with its label first', async () => {
    await render({ isInStock: false, labels: ['BestSeller', 'OutOfStock'] });

    expect(el().querySelector('.card')?.classList).toContain('soldout');
    expect(text('.tag')).toBe('אזל מהמלאי');
  });

  it('shows up to five swatches and the number of the others', async () => {
    const swatches = Array.from({ length: 7 }, (_, i) => ({
      optionId: i,
      label: `צבע ${i}`,
      hexColor: '#123456',
      swatchUrl: null,
    }));
    await render({ swatches });

    expect(el().querySelectorAll('.dot').length).toBe(5);
    expect(text('.more')).toBe('+2');
  });

  it('reads the product name once: the picture is decorative inside the named link (IS 5568)', async () => {
    await render({ imageUrl: '/media/products/london.webp' });

    expect(el().querySelector('a.link img')?.getAttribute('alt')).toBe('');
    expect(text('a.link h3')).toBeTruthy();
  });
});
