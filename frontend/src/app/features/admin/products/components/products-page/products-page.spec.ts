import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { BulkUpdateResult } from '../../../../../models/admin-common.model';
import { AdminProductQuery, BulkProductAction } from '../../../../../models/admin-product.model';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { categoryNode, productRow } from '../../admin-product.fixtures';
import { ProductsListState } from '../../products-list.state';
import { ProductsPage } from './products-page';

describe('ProductsPage', () => {
  let fixture: ComponentFixture<ProductsPage>;
  let sent: { action: BulkProductAction; percent: number | null; categoryId: number | null }[];
  let respond: () => Observable<BulkUpdateResult>;
  const selected = signal<ReadonlySet<number>>(new Set());
  const selectedItems = signal([productRow(1)]);
  const items = [productRow(1, { name: 'ספה פראג', minPrice: 3000 }), productRow(2, { name: 'כורסה' })];
  const el = () => fixture.nativeElement as HTMLElement;
  const dialog = () => el().querySelector<HTMLDialogElement>('dialog.confirm')!;
  const original = { showModal: HTMLDialogElement.prototype.showModal, close: HTMLDialogElement.prototype.close };

  /** בוחר פעולה ומקליד אחוז או בוחר קטגוריה. */
  async function choose(action: BulkProductAction, value?: string): Promise<void> {
    const select = el().querySelector<HTMLSelectElement>('.bulk select')!;
    select.value = action;
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    if (value === undefined) return;
    const field = el().querySelector<HTMLInputElement | HTMLSelectElement>('.bulk input[type="number"], .bulk label:nth-of-type(2) select')!;
    field.value = value;
    field.dispatchEvent(new Event(field instanceof HTMLSelectElement ? 'change' : 'input'));
    await fixture.whenStable();
  }

  /** לוחץ על כפתור לפי הטקסט שלו. */
  async function press(text: string, root: ParentNode = el()): Promise<void> {
    [...root.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text))!.click();
    await fixture.whenStable();
  }

  beforeEach(async () => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
      this.open = false;
    };
    sent = [];
    respond = () => of({ updated: 1, failed: 1, results: [
      { id: 1, result: 'updated', rowVersion: 'x', currentStatus: null, error: null },
      { id: 2, result: 'notApplicable', rowVersion: null, currentStatus: null, error: 'המוצר במחיר לפי הצעה.' },
    ] });
    selected.set(new Set([1, 2]));
    selectedItems.set(items);
    const query = signal<AdminProductQuery>({ q: null, categoryId: null, status: [], stock: null, sort: null, dir: null, page: 1 });
    const list = {
      query,
      status: signal('ready'),
      error: signal(null),
      result: signal({ items, page: 1, pageSize: 25, total: 2, hasMore: false }),
      items: signal(items),
      selected,
      selectedItems,
      pageCount: signal(1),
      allSelected: signal(true),
      update: () => Promise.resolve(true),
      sortBy: () => Promise.resolve(true),
      toggle: () => {},
      toggleAll: () => {},
      reload: () => {},
      bulk: (action: BulkProductAction, percent: number | null, categoryId: number | null) => {
        sent.push({ action, percent, categoryId });
        return respond();
      },
    };
    TestBed.configureTestingModule({
      imports: [ProductsPage],
      providers: [
        provideRouter([]),
        { provide: AdminCategoriesApiService, useValue: { tree: () => of([categoryNode(5, 'סלון')]) } },
      ],
    });
    TestBed.overrideComponent(ProductsPage, { set: { providers: [{ provide: ProductsListState, useValue: list }] } });
    fixture = TestBed.createComponent(ProductsPage);
    await fixture.whenStable();
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original.showModal;
    HTMLDialogElement.prototype.close = original.close;
  });

  it('asks for a valid percent before opening the confirm window', async () => {
    await press('המשך');
    expect(el().querySelector('#bulk-error')?.textContent).toBe('יש לכתוב אחוז.');

    await choose('changePrice', '0');
    await press('המשך');
    expect(el().querySelector('#bulk-error')?.textContent).toBe('שינוי של 0% לא משנה כלום.');

    await choose('setSale', '96');
    await press('המשך');
    expect(el().querySelector('#bulk-error')?.textContent).toBe('האחוז חייב להיות בין 1 ל-95.');
    expect(dialog().open).toBe(false);
  });

  it('shows an example of the new price, then changes the prices on confirm', async () => {
    await choose('changePrice', '10');
    await press('המשך');

    expect(dialog().open).toBe(true);
    expect(dialog().querySelector('.example')?.textContent).toContain('ספה פראג — מ-3,000 ₪ ל-3,300 ₪');

    await press('אישור', dialog());

    expect(sent).toEqual([{ action: 'changePrice', percent: 10, categoryId: null }]);
    expect(dialog().open).toBe(false);
    expect(el().querySelector('.notice')?.textContent).toContain('עודכנו 1 מוצרים, ו-1 לא עודכנו');
    expect(el().querySelector('.notice li')?.textContent).toBe('כורסה: המוצר במחיר לפי הצעה.');
  });

  it('lists the names and says deleting is permanent before deleting, then says how many were deleted', async () => {
    respond = () => of({ updated: 1, failed: 1, results: [
      { id: 1, result: 'deleted', rowVersion: null, currentStatus: null, error: null },
      { id: 2, result: 'notFound', rowVersion: null, currentStatus: null, error: null },
    ] });
    await choose('delete');
    await press('המשך');

    expect(dialog().querySelector('.warning')?.textContent).toContain('המחיקה סופית');
    expect([...dialog().querySelectorAll('.names li')].map((li) => li.textContent)).toEqual(['ספה פראג', 'כורסה']);
    expect(dialog().querySelector('[autofocus]')?.textContent?.trim()).toBe('ביטול');

    await press('מחיקה', dialog());
    expect(sent).toEqual([{ action: 'delete', percent: null, categoryId: null }]);
    expect(el().querySelector('.notice p')?.textContent).toContain('נמחקו 1 מוצרים, ו-1 לא נמחקו');
    expect(el().querySelector('.notice li')?.textContent).toBe('כורסה: המוצר כבר לא קיים.');
    expect(document.activeElement).toBe(el().querySelector('.notice'));
  });

  it('cannot be closed while the action runs, so it never looks cancelled', async () => {
    const pending = new Subject<BulkUpdateResult>();
    respond = () => pending;
    await choose('hide');
    await press('המשך');
    await press('אישור', dialog());

    const cancel = [...dialog().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === 'ביטול')!;
    expect(cancel.disabled).toBe(true);
    const escape = new Event('cancel', { cancelable: true });
    dialog().dispatchEvent(escape);
    expect(escape.defaultPrevented).toBe(true);
    expect(dialog().open).toBe(true);

    pending.next({ updated: 2, failed: 0, results: [] });
    await fixture.whenStable();
    expect(dialog().open).toBe(false);
  });

  it('names each failed product even when two have the same name', async () => {
    const twins = [productRow(7, { name: 'ספה פראג' }), productRow(8, { name: 'ספה פראג' })];
    selectedItems.set(twins);
    respond = () => of({ updated: 0, failed: 2, results: [
      { id: 7, result: 'conflict', rowVersion: null, currentStatus: null, error: 'המוצר השתנה.' },
      { id: 8, result: 'conflict', rowVersion: null, currentStatus: null, error: 'המוצר השתנה.' },
    ] });
    await choose('hide');
    await press('המשך');
    await press('אישור', dialog());

    expect(el().querySelectorAll('.notice li').length).toBe(2);
  });

  it('asks for a category for the category actions, and names it in the confirm window', async () => {
    await choose('moveCategory');
    await press('המשך');
    expect(el().querySelector('#bulk-error')?.textContent).toBe('יש לבחור קטגוריה.');

    await choose('moveCategory', '5');
    await press('המשך');
    expect(dialog().textContent).toContain('יועברו לקטגוריה "סלון"');

    await press('אישור', dialog());
    expect(sent).toEqual([{ action: 'moveCategory', percent: null, categoryId: 5 }]);
  });

  it('says so when the action was refused', async () => {
    respond = () => throwError(() => new ApiError(400, 'אפשר לעדכן בין 1 ל-100 מוצרים.', null, {}, null, null));

    await choose('hide');
    await press('המשך');
    await press('אישור', dialog());

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('אפשר לעדכן בין 1 ל-100 מוצרים.');
  });
});
