import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminAttribute, SaveAttributeRequest } from '../../../../../models/admin-category.model';
import { AdminAttributesApiService } from '../../../../../services/admin-attributes-api.service';
import { AdminImagesApiService } from '../../../../../services/admin-images-api.service';
import { AttributesListState } from '../../attributes-list.state';
import { AttributePanel, emptyAttribute, toRequest } from './attribute-panel';

/** מאפיין צבע לבדיקה: "אפור" בשימוש בשני מוצרים, "ירוק" לא בשימוש. */
function colour(overrides: Partial<AdminAttribute> = {}): AdminAttribute {
  return {
    id: 4,
    code: 'color',
    name: 'צבע ריפוד',
    dataType: 'Option',
    unit: null,
    isActive: true,
    productCount: 2,
    typeLocked: true,
    options: [
      { id: 41, label: 'אפור', hexColor: '#888888', swatchUrl: null, isActive: true, productCount: 2 },
      { id: 42, label: 'ירוק', hexColor: null, swatchUrl: null, isActive: true, productCount: 0 },
    ],
    categories: [{ id: 2, name: 'ספות' }],
    rowVersion: 'a1',
    ...overrides,
  };
}

describe('attribute form helpers', () => {
  it('sends values only for a list, the unit only for a number, and the code only when creating', () => {
    const d = { ...emptyAttribute(), name: ' עובי ', code: 'thick', dataType: 'Number' as const, unit: ' ס״מ ' };

    expect(toRequest(d, true, null)).toEqual({
      name: 'עובי',
      code: 'thick',
      dataType: 'Number',
      unit: 'ס״מ',
      isActive: true,
      options: [],
      rowVersion: null,
    });
    expect(toRequest(d, false, 'a1').code).toBeNull();
  });
});

describe('AttributePanel', () => {
  let fixture: ComponentFixture<AttributePanel>;
  let params: BehaviorSubject<ParamMap>;
  let update: (r: SaveAttributeRequest) => Observable<AdminAttribute>;
  let sent: SaveAttributeRequest[];
  let deletes: string[];
  let reloads: number;
  let navigations: unknown[][];
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) => [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text));
  const original = HTMLDialogElement.prototype.showModal;

  /** פותח את החלון לכתובת הנתונה. */
  async function open(id: string): Promise<void> {
    params.next(convertToParamMap({ id }));
    fixture = TestBed.createComponent(AttributePanel);
    await fixture.whenStable();
  }

  beforeEach(() => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    params = new BehaviorSubject(convertToParamMap({ id: '4' }));
    sent = [];
    deletes = [];
    reloads = 0;
    navigations = [];
    update = (r) => of(colour({ name: r.name, rowVersion: 'a2' }));
    TestBed.configureTestingModule({
      imports: [AttributePanel],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params } },
        {
          provide: AdminAttributesApiService,
          useValue: {
            get: () => of(colour()),
            update: (_id: number, r: SaveAttributeRequest) => {
              sent.push(r);
              return update(r);
            },
            create: (r: SaveAttributeRequest) => {
              sent.push(r);
              return of(colour({ id: 9, name: r.name, productCount: 0, typeLocked: false }));
            },
            delete: (_id: number, rowVersion: string) => {
              deletes.push(rowVersion);
              return of(undefined);
            },
          },
        },
        {
          provide: AdminImagesApiService,
          useValue: { upload: () => of([{ url: '/media/swatches/velvet.webp', width: 1, height: 1, sizes: [] }]) },
        },
        { provide: AttributesListState, useValue: { reload: () => reloads++ } },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands) => {
      navigations.push(commands as unknown[]);
      return Promise.resolve(true);
    });
  });

  afterEach(() => (HTMLDialogElement.prototype.showModal = original));

  it('offers hiding, with the product count, for a value in use, and deleting only for an unused one', async () => {
    await open('4');
    const [grey, green] = [...el().querySelectorAll('.values li')];

    expect(grey.textContent).toContain('הסתרה (בשימוש ב-2 מוצרים)');
    expect(grey.querySelector('button[aria-label^="מחיקת"]')).toBeNull();
    expect(green.querySelector('button[aria-label="מחיקת ירוק"]')).not.toBeNull();
  });

  it('lets a type in use change only from a one-value list to several values', async () => {
    await open('4');

    const types = [...el().querySelectorAll<HTMLOptionElement>('select option')].map((o) => o.value);
    expect(types).toEqual(['Option', 'MultiOption']);
  });

  it('hides a value in use, removes an unused one, and saves the whole list with the row version', async () => {
    await open('4');
    el().querySelector<HTMLInputElement>('.used input')!.click();
    el().querySelector<HTMLButtonElement>('button[aria-label="מחיקת ירוק"]')!.click();
    await fixture.whenStable();

    button('שמירה')!.click();
    await fixture.whenStable();

    expect(sent[0]).toEqual(
      expect.objectContaining({
        rowVersion: 'a1',
        code: null,
        options: [{ id: 41, label: 'אפור', hexColor: '#888888', swatchUrl: null, isActive: false }],
      }),
    );
    expect(reloads).toBe(1);
  });

  it('puts a fabric picture instead of the colour circle', async () => {
    await open('4');
    const input = el().querySelector<HTMLInputElement>('.values li input[type="file"]')!;
    Object.defineProperty(input, 'files', { value: [new File(['x'], 'v.jpg', { type: 'image/jpeg' })], configurable: true });

    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();

    expect(el().querySelector<HTMLImageElement>('.values li img')!.getAttribute('src')).toBe('/media/swatches/velvet.webp');
    button('שמירה')!.click();
    expect(sent[0].options[0]).toEqual(expect.objectContaining({ hexColor: null, swatchUrl: '/media/swatches/velvet.webp' }));
  });

  it('finds duplicate values before sending', async () => {
    await open('4');
    const green = el().querySelectorAll<HTMLInputElement>('.values .label')[1];
    green.value = ' אפור';
    green.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    button('שמירה')!.click();
    await fixture.whenStable();

    expect(sent).toEqual([]);
    expect(el().querySelector('.error')?.textContent).toBe('הערך "אפור" מופיע פעמיים.');
  });

  it('shows the conflict when someone else saved first (409)', async () => {
    update = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: colour({ name: 'אחר', rowVersion: 'a9' }) }));
    await open('4');
    const name = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    name.value = 'שלי';
    name.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    button('שמירה')!.click();
    await fixture.whenStable();
    expect(el().querySelector('.conflict')).not.toBeNull();

    button('טעינת הגרסה העדכנית')!.click();
    await fixture.whenStable();
    expect(el().querySelector('h2')?.textContent?.trim()).toBe('אחר');
  });

  it('creates a new attribute and moves to its address', async () => {
    await open('new');
    const [name, , value] = [...el().querySelectorAll<HTMLInputElement>('input[type="text"]')];
    name.value = 'סוג בד';
    name.dispatchEvent(new Event('input'));
    value.value = 'קטיפה';
    value.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    button('יצירה')!.click();
    await fixture.whenStable();

    expect(sent[0]).toEqual(expect.objectContaining({ name: 'סוג בד', options: [expect.objectContaining({ id: null, label: 'קטיפה' })] }));
    expect(navigations).toEqual([['..', 9]]);
  });

  it('deletes only an attribute no product uses', async () => {
    await open('4');
    expect(button('מחיקת המאפיין')).toBeUndefined();
    expect(el().textContent).toContain('אפשר רק להסתיר');
  });

  it('deletes an unused attribute after a confirmation and closes', async () => {
    TestBed.inject(AdminAttributesApiService).get = () => of(colour({ productCount: 0, typeLocked: false, options: [] , dataType: 'Text'}));
    await open('4');
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true);

    button('מחיקת המאפיין')!.click();
    await fixture.whenStable();

    expect(deletes).toEqual(['a1']);
    expect(navigations).toEqual([['..']]);
    confirm.mockRestore();
  });

  it('asks before leaving with unsaved changes (the guard of its route)', async () => {
    await open('4');
    expect(await fixture.componentInstance.canLeave()).toBe(true);
    const name = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    name.value = 'שינוי';
    name.dispatchEvent(new Event('input'));
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);

    expect(await fixture.componentInstance.canLeave()).toBe(false);
    expect(confirm).toHaveBeenCalledWith('יש שינויים שלא נשמרו. לסגור בלי לשמור?');
    confirm.mockRestore();
  });

  it('opens the dialog again when leaving was refused after the browser closed it', async () => {
    await open('4');
    const dialog = el().querySelector<HTMLDialogElement>('dialog')!;
    (TestBed.inject(Router).navigate as unknown as { mockResolvedValue(v: boolean): void }).mockResolvedValue(false);
    dialog.open = false;

    dialog.dispatchEvent(new Event('close'));
    await fixture.whenStable();

    expect(dialog.open).toBe(true);
  });

  it('shows the current attribute when deleting meets a change (409)', async () => {
    TestBed.inject(AdminAttributesApiService).get = () => of(colour({ productCount: 0, typeLocked: false }));
    TestBed.inject(AdminAttributesApiService).delete = () =>
      throwError(() => new ApiError(409, 'x', null, {}, null, { current: colour({ name: 'שם חדש', productCount: 0, rowVersion: 'a9' }) }));
    await open('4');
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true);

    button('מחיקת המאפיין')!.click();
    await fixture.whenStable();

    expect(el().querySelector('h2')?.textContent?.trim()).toBe('שם חדש');
    expect(el().querySelector('.error')?.textContent).toContain('מוצגת הגרסה העדכנית');
    confirm.mockRestore();
  });

  it('puts an uploaded picture on its own value even if the values moved meanwhile, and blocks saving until then', async () => {
    const pending = new Subject<{ url: string; width: number; height: number; sizes: [] }[]>();
    TestBed.inject(AdminImagesApiService).upload = () => pending;
    await open('4');
    const input = el().querySelectorAll<HTMLInputElement>('.values li input[type="file"]')[1];
    Object.defineProperty(input, 'files', { value: [new File(['x'], 'g.jpg', { type: 'image/jpeg' })], configurable: true });
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    expect(button('שמירה')!.disabled).toBe(true);

    el().querySelector<HTMLButtonElement>('button[aria-label="הזזת ירוק למעלה"]')!.click();
    pending.next([{ url: '/media/swatches/green.webp', width: 1, height: 1, sizes: [] }]);
    await fixture.whenStable();

    const [first, second] = [...el().querySelectorAll('.values li')];
    expect(first.querySelector('.label') && (first.querySelector('.label') as HTMLInputElement).value).toBe('ירוק');
    expect(first.querySelector('img')?.getAttribute('src')).toBe('/media/swatches/green.webp');
    expect(second.querySelector('img')).toBeNull();
  });

  it('asks before a list becomes another type, which deletes its values', async () => {
    TestBed.inject(AdminAttributesApiService).get = () => of(colour({ productCount: 0, typeLocked: false }));
    await open('4');
    const select = el().querySelector<HTMLSelectElement>('select')!;
    select.value = 'Number';
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);

    button('שמירה')!.click();

    expect(confirm).toHaveBeenCalledWith('בשינוי הסוג 2 הערכים של המאפיין יימחקו. להמשיך?');
    expect(sent).toEqual([]);
    confirm.mockRestore();
  });

  it("shows the server's message from a refused save", async () => {
    update = () => throwError(() => new ApiError(422, 'x', null, { DataType: ['אי אפשר לשנות את הסוג.'] }, null, null));
    await open('4');
    const name = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    name.value = 'אחר';
    name.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    button('שמירה')!.click();
    await fixture.whenStable();

    expect(el().querySelector('.error')?.textContent).toBe('אי אפשר לשנות את הסוג.');
  });
});
