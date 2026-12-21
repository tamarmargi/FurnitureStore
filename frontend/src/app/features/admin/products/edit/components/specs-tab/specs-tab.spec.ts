import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { adminProduct, formField } from '../../product-edit.fixtures';
import { ProductEditState, toRequest } from '../../product-edit.state';
import { SpecsTab } from './specs-tab';

describe('SpecsTab', () => {
  let fixture: ComponentFixture<SpecsTab>;
  let state: ProductEditState;
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [SpecsTab],
      providers: [ProductEditState, { provide: AdminProductEditApiService, useValue: {} }],
    });
    state = TestBed.inject(ProductEditState);
    state.draft.set(
      toRequest(
        adminProduct({ attributes: [{ attributeId: 9, optionIds: [92], number: null, bool: null, text: null }] }),
      ),
    );
    state.fields.set([
      formField(5, 'Info', 'Number', [], { name: 'עובי', unit: 'ס״מ', isRequired: true }),
      formField(6, 'Info', 'MultiOption', [{ id: 61, label: 'עץ' }, { id: 62, label: 'מתכת' }], { name: 'חומר' }),
      formField(8, 'Info', 'Text', [], { name: 'הערה', isActive: false }),
      formField(9, 'Info', 'Option', [{ id: 91, label: 'רך' }, { id: 92, label: 'ישן', isActive: false }], { name: 'קשיחות' }),
    ]);
    fixture = TestBed.createComponent(SpecsTab);
    await fixture.whenStable();
  });

  it('shows a field per attribute by its type, marks required ones, and hides a hidden attribute the product does not use', () => {
    expect(el().textContent).toContain('עובי (ס״מ) (חובה)');
    expect(el().textContent).toContain('חומר');
    expect(el().textContent).not.toContain('הערה');
  });

  it('keeps showing a hidden value the product already uses, selected', () => {
    const select = el().querySelector<HTMLSelectElement>('select')!;
    const options = [...select.querySelectorAll('option')].map((o) => o.textContent?.trim());

    expect(options).toContain('ישן');
    expect(select.value).toBe('92');
  });

  it("shows the server's message on an attribute by its position in the product's values", async () => {
    state.problems.set([{ field: 'Attributes[0]', message: 'הערך מוסתר.', tab: 'specs' }]);
    await fixture.whenStable();

    const select = el().querySelector<HTMLSelectElement>('select[data-field="attributes[0]"]')!;
    expect(select.getAttribute('aria-invalid')).toBe('true');
    expect(select.parentElement?.querySelector('.error')?.textContent).toBe('הערך מוסתר.');
  });

  it('stores a number, several choices, and drops an attribute that was emptied', async () => {
    const number = el().querySelector<HTMLInputElement>('input[type="number"][step="any"]')!;
    number.value = '4.5';
    number.dispatchEvent(new Event('input'));
    const boxes = el().querySelectorAll<HTMLInputElement>('fieldset input[type="checkbox"]');
    boxes[0].click();
    boxes[1].click();

    expect(state.draft().attributes).toEqual(
      expect.arrayContaining([
        { attributeId: 5, optionIds: null, number: 4.5, bool: null, text: null },
        { attributeId: 6, optionIds: [61, 62], number: null, bool: null, text: null },
      ]),
    );

    number.value = '';
    number.dispatchEvent(new Event('input'));
    expect(state.draft().attributes.some((a) => a.attributeId === 5)).toBe(false);
  });
});
