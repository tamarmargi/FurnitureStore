import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../../../core/api-error';
import { ToastService } from '../../../../../../core/toast/toast.service';
import { AdminProduct, SaveProductRequest } from '../../../../../../models/admin-product-edit.model';
import { AdminCategoriesApiService } from '../../../../../../services/admin-categories-api.service';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { adminProduct } from '../../product-edit.fixtures';
import { ProductEditPage } from './product-edit-page';

describe('ProductEditPage', () => {
  let fixture: ComponentFixture<ProductEditPage>;
  let params: BehaviorSubject<ParamMap>;
  let product: AdminProduct;
  let get: () => Observable<AdminProduct>;
  let update: (r: SaveProductRequest) => Observable<AdminProduct>;
  let deletes: string[];
  let toasts: string[];
  let navigations: unknown[][];
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text));
  const original = { showModal: HTMLDialogElement.prototype.showModal, close: HTMLDialogElement.prototype.close };

  /** פותח את הטופס בכתובת הנתונה. */
  async function open(id: string): Promise<void> {
    params.next(convertToParamMap({ id }));
    fixture = TestBed.createComponent(ProductEditPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
      this.open = false;
    };
    params = new BehaviorSubject(convertToParamMap({ id: '5' }));
    product = adminProduct();
    get = () => of(product);
    update = (r) => of(adminProduct({ ...(r as Partial<AdminProduct>), rowVersion: 'p2' }));
    deletes = [];
    toasts = [];
    navigations = [];
    TestBed.configureTestingModule({
      imports: [ProductEditPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params } },
        { provide: AdminCategoriesApiService, useValue: { tree: () => of([]) } },
        {
          provide: AdminProductEditApiService,
          useValue: {
            get: () => get(),
            formFields: () => of([]),
            update: (_id: number, r: SaveProductRequest) => update(r),
            create: (r: SaveProductRequest) => of(adminProduct({ ...(r as Partial<AdminProduct>), id: 12 })),
            delete: (_id: number, rowVersion: string) => {
              deletes.push(rowVersion);
              return of(undefined);
            },
            history: () => of([]),
            duplicate: () => of(adminProduct({ id: 30, name: 'ספה פראג (עותק)' })),
          },
        },
        { provide: ToastService, useValue: { show: (t: string) => toasts.push(t) } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands) => {
      navigations.push(commands as unknown[]);
      return Promise.resolve(true);
    });
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original.showModal;
    HTMLDialogElement.prototype.close = original.close;
  });

  it('offers "save draft" and "publish" for a draft, and publishes with the status', async () => {
    await open('5');

    expect(button('שמירת טיוטה')).toBeTruthy();
    button('פרסום באתר')!.click();
    await fixture.whenStable();

    expect(toasts).toEqual(['המוצר פורסם.']);
    expect(el().querySelector('.badge')?.textContent).toBe('מוצג באתר');
    expect(button('שמירה והסתרה מהאתר')).toBeTruthy();
  });

  it('lists what to fix with a mark on its tab, and a click opens that tab', async () => {
    update = () =>
      throwError(() => new ApiError(422, 'חסרה תמונה', null, { Images: ['חסרה תמונה ראשית.'] }, null, null));
    await open('5');

    button('פרסום באתר')!.click();
    await fixture.whenStable();

    expect(el().querySelector('.problems')?.textContent).toContain('חסרה תמונה ראשית.');
    expect(el().querySelector('#tab-images')?.classList).toContain('has-problem');
    el().querySelector<HTMLButtonElement>('.problems .link')!.click();
    await fixture.whenStable();
    expect(el().querySelector('#tab-images')?.getAttribute('aria-selected')).toBe('true');
  });

  it('shows the conflict and lets me load the current version or keep mine', async () => {
    const current = adminProduct({ name: 'של מישהו אחר', updatedBy: 'other@b.co', rowVersion: 'p9' });
    update = () => throwError(() => new ApiError(409, 'עודכן', null, {}, null, { current }));
    await open('5');

    button('שמירת טיוטה')!.click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')?.textContent).toContain('other@b.co');
    button('טעינת הגרסה העדכנית')!.click();
    await fixture.whenStable();
    expect(el().querySelector('h1')?.textContent).toBe('של מישהו אחר');
  });

  it('starts a new product as a draft and moves to its address after the first save', async () => {
    await open('new');

    expect(el().querySelector('h1')?.textContent).toBe('מוצר חדש');
    expect(el().querySelector('#tab-history')).toBeNull();
    button('שמירת טיוטה')!.click();
    await fixture.whenStable();

    expect(navigations).toEqual([['/admin/products', 12]]);
  });

  it('asks before leaving with unsaved changes', async () => {
    await open('5');
    const page = fixture.componentInstance;
    expect(await page.canLeave()).toBe(true);

    const name = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    name.value = 'ספה רומא';
    name.dispatchEvent(new Event('input'));
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);

    expect(await page.canLeave()).toBe(false);
    expect(confirm).toHaveBeenCalledWith('יש שינויים שלא נשמרו. לצאת בלי לשמור?');
    confirm.mockRestore();
  });

  it('deletes after the confirm window, with the row version shown, and goes back to the list', async () => {
    await open('5');

    button('מחיקה')!.click();
    await fixture.whenStable();
    const dialog = el().querySelector<HTMLDialogElement>('dialog')!;
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('מחיקת "ספה פראג"');
    [...dialog.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === 'מחיקה')!.click();
    await fixture.whenStable();

    expect(deletes).toEqual(['p1']);
    expect(toasts).toEqual(['המוצר נמחק.']);
    expect(navigations).toEqual([['/admin/products']]);
  });

  it('asks once before duplicating with unsaved changes, and the leave guard does not ask again', async () => {
    await open('5');
    const name = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    name.value = 'ספה רומא';
    name.dispatchEvent(new Event('input'));
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true);

    button('שכפול')!.click();
    await fixture.whenStable();

    expect(confirm).toHaveBeenCalledTimes(1);
    expect(navigations).toEqual([['/admin/products', 30]]);
    expect(await fixture.componentInstance.canLeave()).toBe(true);
    expect(confirm).toHaveBeenCalledTimes(1);
    confirm.mockRestore();
  });

  it('moves to the first and last tab with Home and End', async () => {
    await open('5');
    const general = el().querySelector<HTMLButtonElement>('#tab-general')!;

    general.dispatchEvent(new KeyboardEvent('keydown', { key: 'End' }));
    await fixture.whenStable();
    expect(el().querySelector('#tab-history')?.getAttribute('aria-selected')).toBe('true');

    el().querySelector('#tab-history')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Home' }));
    await fixture.whenStable();
    expect(el().querySelector('#tab-general')?.getAttribute('aria-selected')).toBe('true');
  });

  it('locks the fields while saving', async () => {
    const pending = new Subject<AdminProduct>();
    update = () => pending;
    await open('5');

    button('שמירת טיוטה')!.click();
    await fixture.whenStable();

    expect(el().querySelector<HTMLFieldSetElement>('fieldset.lock')!.disabled).toBe(true);
    pending.next(adminProduct({ rowVersion: 'p2' }));
    await fixture.whenStable();
    expect(el().querySelector<HTMLFieldSetElement>('fieldset.lock')!.disabled).toBe(false);
  });

  it('moves between the tabs with the arrow keys', async () => {
    await open('5');
    const general = el().querySelector<HTMLButtonElement>('#tab-general')!;

    general.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft' }));
    await fixture.whenStable();

    expect(el().querySelector('#tab-price')?.getAttribute('aria-selected')).toBe('true');
  });

  it('says when the product does not exist', async () => {
    get = () => throwError(() => new ApiError(404, 'לא נמצא', null, {}, null, null));

    await open('99');

    expect(el().textContent).toContain('המוצר לא נמצא');
  });
});
