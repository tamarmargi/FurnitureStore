import { ComponentFixture, TestBed } from '@angular/core/testing';
import { VariantAttribute } from '../../../../models/product-details.model';
import { VariantPicker } from './variant-picker';

const COLORS: VariantAttribute = {
  id: 1,
  code: 'color',
  name: 'צבע',
  options: [
    { id: 11, label: 'אפור', hexColor: '#999', swatchUrl: null, isAvailable: true },
    { id: 12, label: 'ירוק', hexColor: '#185', swatchUrl: null, isAvailable: false },
  ],
};

describe('VariantPicker', () => {
  let fixture: ComponentFixture<VariantPicker>;
  let chosen: { attributeId: number; optionId: number }[];
  const swatches = () =>
    (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('.swatch');

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [VariantPicker] });
    fixture = TestBed.createComponent(VariantPicker);
    fixture.componentRef.setInput('attributes', [COLORS]);
    fixture.componentRef.setInput('variants', [
      {
        id: 1,
        sku: 'a',
        optionIds: [11],
        regularPrice: 1,
        price: 1,
        savings: null,
        isAvailable: true,
        isMadeToOrder: false,
        leadTimeMinDays: null,
        leadTimeMaxDays: null,
      },
    ]);
    fixture.componentRef.setInput('selection', { 1: 11 });
    chosen = [];
    fixture.componentInstance.chosen.subscribe((c) => chosen.push(c));
    await fixture.whenStable();
  });

  it('shows the chosen value next to the attribute name', () => {
    expect((fixture.nativeElement as HTMLElement).querySelector('legend')?.textContent).toContain(
      'אפור',
    );
    expect(swatches()[0].getAttribute('aria-pressed')).toBe('true');
  });

  it('marks a value sold out everywhere, keeps its tooltip, and does not choose it', () => {
    const soldOut = swatches()[1];

    soldOut.click();

    expect(soldOut.getAttribute('aria-disabled')).toBe('true');
    expect(soldOut.title).toBe('ירוק · אזל מהמלאי');
    expect(chosen).toEqual([]);
  });

  it('emits the value that was picked', () => {
    swatches()[0].click();

    expect(chosen).toEqual([{ attributeId: 1, optionId: 11 }]);
  });
});
