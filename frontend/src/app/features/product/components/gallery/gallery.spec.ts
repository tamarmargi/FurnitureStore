import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ProductImage } from '../../../../models/product-details.model';
import { Gallery } from './gallery';

const IMAGES: ProductImage[] = [
  { url: '/a.webp', alt: null, isMain: true, optionId: null },
  { url: '/grey.webp', alt: null, isMain: false, optionId: 11 },
  { url: '/green.webp', alt: null, isMain: false, optionId: 12 },
];

describe('Gallery', () => {
  let fixture: ComponentFixture<Gallery>;
  const mainSrc = () =>
    (fixture.nativeElement as HTMLElement).querySelector('.main img')?.getAttribute('src');

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [Gallery] });
    fixture = TestBed.createComponent(Gallery);
    fixture.componentRef.setInput('images', IMAGES);
    fixture.componentRef.setInput('name', 'מיטה');
    await fixture.whenStable();
  });

  it('shows the photo of the chosen colour', async () => {
    fixture.componentRef.setInput('optionId', 12);
    await fixture.whenStable();

    expect(mainSrc()).toBe('/green.webp');
  });

  it('switches the main image from a thumbnail', async () => {
    (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('.thumb')[1].click();
    await fixture.whenStable();

    expect(mainSrc()).toBe('/grey.webp');
  });

  it('moves to the next photo with a finger swipe, without opening the full-screen view', async () => {
    const main = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('.main')!;
    const touch = (type: string, x: number) =>
      main.dispatchEvent(
        new PointerEvent(type, { pointerType: 'touch', clientX: x, bubbles: true }),
      );

    touch('pointerdown', 200);
    touch('pointerup', 120);
    main.click();
    await fixture.whenStable();

    expect(mainSrc()).toBe('/green.webp');
    expect((fixture.nativeElement as HTMLElement).querySelector('dialog')?.open).toBe(false);
  });
});
