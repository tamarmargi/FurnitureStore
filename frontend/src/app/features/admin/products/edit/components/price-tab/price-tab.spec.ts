import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of } from 'rxjs';
import { VariantCombination } from '../../../../../../models/admin-product-edit.model';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { adminProduct, formField } from '../../product-edit.fixtures';
import { ProductEditState, toRequest } from '../../product-edit.state';
import { newVariant, optionsKey, PriceTab } from './price-tab';

describe('PriceTab', () => {
  let fixture: ComponentFixture<PriceTab>;
  let state: ProductEditState;
  let combos: () => Observable<VariantCombination[]>;
  let comboRequests: unknown[];
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את הלשונית עם המוצר והשדות הנתונים. */
  async function open(fields = state.fields()): Promise<void> {
    state.fields.set(fields);
    fixture = TestBed.createComponent(PriceTab);
    await fixture.whenStable();
  }

  /** ממלא שדה. */
  function type(input: HTMLInputElement, value: string): void {
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  beforeEach(() => {
    comboRequests = [];
    combos = () =>
      of([
        { sku: 'SF-1-WAL', options: [{ attributeId: 1, optionId: 11, label: 'אגוז' }] },
        { sku: 'SF-1-OAK', options: [{ attributeId: 1, optionId: 12, label: 'אלון' }] },
      ]);
    TestBed.configureTestingModule({
      imports: [PriceTab],
      providers: [
        ProductEditState,
        {
          provide: AdminProductEditApiService,
          useValue: {
            combinations: (sku: string, attributes: unknown) => {
              comboRequests.push({ sku, attributes });
              return combos();
            },
          },
        },
      ],
    });
    state = TestBed.inject(ProductEditState);
    state.draft.set(toRequest(adminProduct({ variants: [] })));
  });

  it('edits the one price row of a product without variant attributes, creating it on first input', async () => {
    await open([]);

    type(el().querySelector<HTMLInputElement>('input[type="number"]')!, '2500');

    expect(state.draft().variants).toEqual([expect.objectContaining({ id: null, price: 2500, isAvailable: true })]);
  });

  it('has no SKU field of its own on the one price row: it is the product SKU', async () => {
    state.patch({ sku: 'SF-1' });
    await open([]);

    expect(el().querySelector('input[data-field="variants[0].sku"]')).toBeNull();
    expect(el().textContent).toContain('SF-1');
  });

  it('keeps an SKU field for a price row whose saved SKU differs from the product SKU', async () => {
    state.patch({ sku: 'SF-1', variants: [{ ...newVariant([], 'SF-1-OLD'), id: 8 }] });
    await open([]);

    expect(el().querySelector<HTMLInputElement>('input[data-field="variants[0].sku"]')!.value).toBe('SF-1-OLD');
  });

  it('gives the first new combination to a row without values, keeping its id, price and stock', async () => {
    state.patch({ sku: 'OLD', variants: [{ ...newVariant([], 'OLD'), id: 8, price: 700, stock: 3 }] });
    await open([formField(1, 'Variant', 'Option', [{ id: 11, label: 'אגוז' }, { id: 12, label: 'אלון' }])]);
    el().querySelectorAll<HTMLInputElement>('fieldset input[type="checkbox"]').forEach((b) => b.click());

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('צור את כל השילובים'))!.click();
    await fixture.whenStable();

    expect(state.draft().variants.map((v) => [v.id, v.price, v.stock, v.options.map((o) => o.optionId)])).toEqual([
      [8, 700, 3, [11]],
      [null, null, null, [12]],
    ]);
    // Its SKU was the product SKU, so it takes the suggested one.
    expect(state.draft().variants.map((v) => v.sku)).toEqual(['SF-1-WAL', 'SF-1-OAK']);
  });

  it('keeps the order of price options when one changes, so going back leaves nothing unsaved', async () => {
    state.draft.set(
      toRequest(
        adminProduct({
          priceOptions: [
            { attributeId: 4, optionId: 41, priceDelta: 100, isAvailable: true },
            { attributeId: 4, optionId: 42, priceDelta: 200, isAvailable: true },
          ],
        }),
      ),
    );
    state.saved.set(adminProduct());
    await open([formField(4, 'PriceOption', 'Option', [{ id: 41, label: 'א' }, { id: 42, label: 'ב' }])]);
    const delta = el().querySelectorAll<HTMLInputElement>('section:nth-of-type(2) input[type="number"]')[0];

    delta.value = '150';
    delta.dispatchEvent(new Event('change'));
    delta.value = '100';
    delta.dispatchEvent(new Event('change'));

    expect(state.draft().priceOptions.map((p) => p.optionId)).toEqual([41, 42]);
  });

  it('creates all combinations, keeps the variants that exist and adds the new ones with the suggested SKU', async () => {
    state.patch({ variants: [{ ...newVariant([{ attributeId: 1, optionId: 11 }], 'MINE'), id: 3, price: 900 }] });
    await open([formField(1, 'Variant', 'Option', [{ id: 11, label: 'אגוז' }, { id: 12, label: 'אלון' }])]);
    const boxes = el().querySelectorAll<HTMLInputElement>('fieldset input[type="checkbox"]');
    expect(boxes[0].checked).toBe(true);
    boxes[1].click();

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('צור את כל השילובים'))!.click();
    await fixture.whenStable();

    expect(comboRequests).toEqual([{ sku: 'SF-1', attributes: [{ attributeId: 1, optionIds: [11, 12] }] }]);
    expect(state.draft().variants.map((v) => [v.id, v.sku, v.price])).toEqual([
      [3, 'MINE', 900],
      [null, 'SF-1-OAK', null],
    ]);
    expect(el().querySelectorAll('tbody tr').length).toBe(2);
  });

  it('asks for a value in every attribute before creating combinations', async () => {
    await open([formField(1, 'Variant', 'Option', [{ id: 11, label: 'אגוז' }])]);

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('צור את כל השילובים'))!.click();
    await fixture.whenStable();

    expect(comboRequests).toEqual([]);
    expect(el().textContent).toContain('יש לסמן לפחות ערך אחד בכל מאפיין.');
  });

  it('offers a price option when ticked, with what it adds, and drops it when unticked', async () => {
    await open([formField(4, 'PriceOption', 'Option', [{ id: 41, label: 'ידיות זהב' }])]);
    const tick = el().querySelector<HTMLInputElement>('section:nth-of-type(2) input[type="checkbox"]')!;

    tick.click();
    await fixture.whenStable();
    const delta = el().querySelector<HTMLInputElement>('section:nth-of-type(2) input[type="number"]')!;
    delta.value = '120';
    delta.dispatchEvent(new Event('change'));
    expect(state.draft().priceOptions).toEqual([{ attributeId: 4, optionId: 41, priceDelta: 120, isAvailable: true }]);

    tick.click();
    expect(state.draft().priceOptions).toEqual([]);
  });

  it('adds, edits and removes extras', async () => {
    await open([]);

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('תוספת'))!.click();
    await fixture.whenStable();
    type(el().querySelector<HTMLInputElement>('input[aria-label="שם התוספת"]')!, 'פינוי רהיט ישן');
    expect(state.draft().addons).toEqual([{ id: null, name: 'פינוי רהיט ישן', priceDelta: 0, isActive: true }]);

    el().querySelector<HTMLButtonElement>('button[aria-label="הסרת התוספת"]')!.click();
    expect(state.draft().addons).toEqual([]);
  });

  it('compares combinations regardless of the order of their values', () => {
    expect(optionsKey([{ attributeId: 2, optionId: 5 }, { attributeId: 1, optionId: 9 }])).toBe(
      optionsKey([{ attributeId: 1, optionId: 9 }, { attributeId: 2, optionId: 5 }]),
    );
  });
});
