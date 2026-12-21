import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminAttribute, SaveAttributeRequest } from '../../../../../models/admin-category.model';
import { AdminAttributesApiService } from '../../../../../services/admin-attributes-api.service';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { adminCategory, categoryAttributes } from '../../category.fixtures';
import { CategoryEditState } from '../../category-edit.state';
import { CategoryAttributesTab } from './category-attributes-tab';

describe('CategoryAttributesTab', () => {
  let fixture: ComponentFixture<CategoryAttributesTab>;
  let state: CategoryEditState;
  let create: () => Observable<AdminAttribute>;
  let created: SaveAttributeRequest[];
  const el = () => fixture.nativeElement as HTMLElement;
  const original = { showModal: HTMLDialogElement.prototype.showModal, close: HTMLDialogElement.prototype.close };
  const library = [
    { id: 3, code: 'a3', name: 'מאפיין 3', dataType: 'Option', unit: null, isActive: true, optionCount: 2, categoryCount: 1, productCount: 0, rowVersion: 'x' },
    { id: 5, code: 'seats', name: 'מספר מושבים', dataType: 'Number', unit: null, isActive: true, optionCount: 0, categoryCount: 1, productCount: 0, rowVersion: 'x' },
    { id: 6, code: 'old', name: 'מספר ישן', dataType: 'Number', unit: null, isActive: false, optionCount: 0, categoryCount: 0, productCount: 0, rowVersion: 'x' },
  ];

  beforeEach(async () => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
      this.open = false;
    };
    created = [];
    create = () =>
      of({
        id: 8, code: 'fabric', name: 'סוג בד', dataType: 'Option', unit: null, isActive: true, productCount: 0, typeLocked: false,
        options: [{ id: 81, label: 'קטיפה', hexColor: null, swatchUrl: null, isActive: true, productCount: 0 }],
        categories: [], rowVersion: 'a1',
      } as AdminAttribute);
    TestBed.configureTestingModule({
      imports: [CategoryAttributesTab],
      providers: [
        CategoryEditState,
        { provide: AdminCategoriesApiService, useValue: { tree: () => of([]), attributes: () => of(categoryAttributes()) } },
        {
          provide: AdminAttributesApiService,
          useValue: {
            list: () => of(library),
            create: (r: SaveAttributeRequest) => {
              created.push(r);
              return create();
            },
          },
        },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    state = TestBed.inject(CategoryEditState);
    state.saved.set(adminCategory());
    fixture = TestBed.createComponent(CategoryAttributesTab);
    await fixture.whenStable();
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original.showModal;
    HTMLDialogElement.prototype.close = original.close;
  });

  it('shows the inherited attributes and the own ones, and no filter for free text', () => {
    expect(el().querySelector('.inherited')?.textContent).toContain('מידות');
    expect(el().querySelectorAll('tbody tr').length).toBe(2);
    expect(el().querySelector<HTMLInputElement>('input[aria-label="מסנן באתר: מאפיין 4"]')!.disabled).toBe(true);
  });

  it('allows variants and price options only for a one-value list, and shows the saved use', () => {
    const options = [...el().querySelectorAll<HTMLSelectElement>('tbody select')[1].querySelectorAll('option')];

    expect(options.map((o) => o.disabled)).toEqual([false, true, true]);
    expect(el().querySelectorAll<HTMLSelectElement>('tbody select')[0].value).toBe('Info');
  });

  it('adds from the library only active attributes that are not bound yet', async () => {
    const search = el().querySelector<HTMLInputElement>('input[type="search"]')!;
    search.value = 'מ';
    search.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    const found = [...el().querySelectorAll('.matches .link')].map((b) => b.textContent);
    expect(found).toEqual(['מספר מושבים']);
    el().querySelector<HTMLButtonElement>('.matches .link')!.click();
    await fixture.whenStable();

    expect(state.own().map((b) => [b.attributeId, b.isFilter, b.usage])).toEqual([
      [3, true, 'Info'],
      [4, false, 'Info'],
      [5, true, 'Info'],
    ]);
    expect(state.attributesDirty()).toBe(true);
  });

  it('moves an attribute with the arrows and removes one', async () => {
    el().querySelector<HTMLButtonElement>('button[aria-label="הזזת מאפיין 4 למעלה"]')!.click();
    expect(state.own().map((b) => b.attributeId)).toEqual([4, 3]);
    await fixture.whenStable();

    el().querySelector<HTMLButtonElement>('button[aria-label="הסרת מאפיין 3 מהקטגוריה"]')!.click();
    expect(state.own().map((b) => b.attributeId)).toEqual([4]);
  });

  it('creates a new attribute in the dialog and adds it to the category', async () => {
    el().querySelector<HTMLButtonElement>('.add .btn')!.click();
    await fixture.whenStable();
    const dialog = el().querySelector<HTMLDialogElement>('dialog')!;
    const [name, value] = [...dialog.querySelectorAll<HTMLInputElement>('input[type="text"]')];
    name.value = 'סוג בד';
    name.dispatchEvent(new Event('input'));
    value.value = 'קטיפה';
    value.dispatchEvent(new Event('input'));

    [...dialog.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('יצירה'))!.click();
    await fixture.whenStable();

    expect(created).toEqual([
      expect.objectContaining({
        name: 'סוג בד',
        dataType: 'Option',
        options: [{ id: null, label: 'קטיפה', hexColor: null, swatchUrl: null, isActive: null }],
      }),
    ]);
    expect(state.own().at(-1)?.name).toBe('סוג בד');
    expect(dialog.open).toBe(false);
  });

  it('asks for a name and a value, and shows why the server refused', async () => {
    el().querySelector<HTMLButtonElement>('.add .btn')!.click();
    await fixture.whenStable();
    const dialog = el().querySelector<HTMLDialogElement>('dialog')!;
    const create$ = () => [...dialog.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('יצירה'))!;

    create$().click();
    await fixture.whenStable();
    expect(dialog.querySelector('.error')?.textContent).toBe('חסר שם למאפיין.');

    const name = dialog.querySelector<HTMLInputElement>('input[type="text"]')!;
    name.value = 'בד';
    name.dispatchEvent(new Event('input'));
    create$().click();
    await fixture.whenStable();
    expect(dialog.querySelector('.error')?.textContent).toBe('למאפיין מסוג בחירה מרשימה צריך לפחות ערך אחד.');

    const values = dialog.querySelectorAll<HTMLInputElement>('input[type="text"]');
    values[1].value = 'אפור';
    values[1].dispatchEvent(new Event('input'));
    [...dialog.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('הוספת ערך'))!.click();
    await fixture.whenStable();
    const second = dialog.querySelectorAll<HTMLInputElement>('input[type="text"]')[2];
    second.value = ' אפור ';
    second.dispatchEvent(new Event('input'));
    create$().click();
    await fixture.whenStable();
    expect(dialog.querySelector('.error')?.textContent).toBe('הערך "אפור" מופיע פעמיים.');
    dialog.querySelectorAll<HTMLButtonElement>('.value .icon-btn')[1].click();
    await fixture.whenStable();

    create = () => throwError(() => new ApiError(422, 'x', null, { Code: ['הקוד תפוס.'] }, null, null));
    const value = dialog.querySelectorAll<HTMLInputElement>('input[type="text"]')[1];
    value.value = 'פשתן';
    value.dispatchEvent(new Event('input'));
    create$().click();
    await fixture.whenStable();
    expect(dialog.querySelector('.error')?.textContent).toBe('הקוד תפוס.');
  });
});
