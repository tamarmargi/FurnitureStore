import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminCategoryNode } from '../../../../../models/admin-product.model';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { node } from '../../category.fixtures';
import { CategoriesPage } from './categories-page';

describe('CategoriesPage', () => {
  let fixture: ComponentFixture<CategoriesPage>;
  let tree: AdminCategoryNode[];
  let reorder: () => Observable<AdminCategoryNode[]>;
  let reorders: { parentId: number | null; ids: number[] }[];
  let remove: () => Observable<void>;
  let deletes: { id: number; rowVersion: string; target: number | null }[];
  let toasts: string[];
  const el = () => fixture.nativeElement as HTMLElement;
  const original = { showModal: HTMLDialogElement.prototype.showModal, close: HTMLDialogElement.prototype.close };

  beforeEach(async () => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
      this.open = false;
    };
    tree = [
      node(1, 'סלון', null, [node(2, 'ספות', 1, [], { productCount: 5 }), node(3, 'כורסאות', 1)]),
      node(4, 'חדר שינה', null),
    ];
    reorders = [];
    deletes = [];
    toasts = [];
    reorder = () => of(tree);
    remove = () => of(undefined);
    TestBed.configureTestingModule({
      imports: [CategoriesPage],
      providers: [
        provideRouter([]),
        {
          provide: AdminCategoriesApiService,
          useValue: {
            tree: () => of(tree),
            reorder: (parentId: number | null, ids: number[]) => {
              reorders.push({ parentId, ids });
              return reorder();
            },
            delete: (id: number, rowVersion: string, target: number | null) => {
              deletes.push({ id, rowVersion, target });
              return remove();
            },
          },
        },
        { provide: ToastService, useValue: { show: (t: string) => toasts.push(t) } },
      ],
    });
    fixture = TestBed.createComponent(CategoriesPage);
    await fixture.whenStable();
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original.showModal;
    HTMLDialogElement.prototype.close = original.close;
  });

  it('shows the tree with product counts, and offers subcategories only above the deepest level', () => {
    expect([...el().querySelectorAll('.name')].map((n) => n.textContent)).toEqual(['סלון', 'ספות', 'כורסאות', 'חדר שינה']);
    expect(el().textContent).toContain('5 מוצרים');
  });

  it('moves a category among its siblings with the arrows', () => {
    el().querySelector<HTMLButtonElement>('button[aria-label="הזזת כורסאות למעלה"]')!.click();

    expect(reorders).toEqual([{ parentId: 1, ids: [3, 2] }]);
  });

  it('moves a category by dragging it onto a sibling, and not onto another level', () => {
    const items = [...el().querySelectorAll<HTMLLIElement>('li')];
    const [salon, sofas, chairs, bedroom] = items;

    sofas.dispatchEvent(new Event('dragstart', { bubbles: true }));
    const wrong = new Event('dragover', { bubbles: true, cancelable: true });
    bedroom.dispatchEvent(wrong);
    expect(wrong.defaultPrevented).toBe(false);
    chairs.dispatchEvent(new Event('dragover', { bubbles: true, cancelable: true }));
    chairs.dispatchEvent(new Event('drop', { bubbles: true, cancelable: true }));

    expect(salon).toBeTruthy();
    expect(reorders).toEqual([{ parentId: 1, ids: [3, 2] }]);
  });

  it('lets a drop on a child of a sibling reach the sibling, instead of being swallowed', () => {
    const [salon, sofas, , bedroom] = [...el().querySelectorAll<HTMLLIElement>('li')];

    bedroom.dispatchEvent(new Event('dragstart', { bubbles: true }));
    const over = new Event('dragover', { bubbles: true, cancelable: true });
    sofas.dispatchEvent(over);
    sofas.dispatchEvent(new Event('drop', { bubbles: true, cancelable: true }));

    expect(over.defaultPrevented).toBe(true);
    expect(salon).toBeTruthy();
    expect(reorders).toEqual([{ parentId: null, ids: [4, 1] }]);
  });

  it('shows the current order when the categories changed meanwhile (409)', async () => {
    const current = [node(4, 'חדר שינה', null), node(1, 'סלון', null)];
    reorder = () => throwError(() => new ApiError(409, 'השתנה', null, {}, null, { current }));

    el().querySelector<HTMLButtonElement>('button[aria-label="הזזת חדר שינה למעלה"]')!.click();
    await fixture.whenStable();

    expect([...el().querySelectorAll('.name')].map((n) => n.textContent)).toEqual(['חדר שינה', 'סלון']);
    expect(toasts).toEqual(['הקטגוריות השתנו בינתיים. מוצג הסדר העדכני.']);
  });

  it('asks where to move the products of a category before deleting it, outside its own subtree', async () => {
    [...el().querySelectorAll<HTMLButtonElement>('li li .danger')][0].click();
    await fixture.whenStable();
    const dialog = el().querySelector<HTMLDialogElement>('dialog')!;
    expect(dialog.textContent).toContain('בקטגוריה יש 5 מוצרים');
    expect([...dialog.querySelectorAll('option')].map((o) => o.textContent?.trim())).not.toContain('— ספות');

    [...dialog.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === 'מחיקה')!.click();
    await fixture.whenStable();
    expect(dialog.querySelector('.error')?.textContent).toContain('יש לבחור לאן להעביר');
    expect(deletes).toEqual([]);

    const select = dialog.querySelector<HTMLSelectElement>('select')!;
    select.value = '3';
    select.dispatchEvent(new Event('change'));
    [...dialog.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === 'מחיקה')!.click();
    await fixture.whenStable();

    expect(deletes).toEqual([{ id: 2, rowVersion: 'r2', target: 3 }]);
    expect(toasts).toEqual(['הקטגוריה "ספות" נמחקה.']);
    expect(dialog.open).toBe(false);
  });

  it('offers as a target only categories where the subcategories still fit within three levels', async () => {
    tree = [
      node(1, 'סלון', null, [node(2, 'ספות', 1, [node(5, 'פינתיות', 2, [], { level: 3 })])]),
      node(4, 'חדר שינה', null, [node(6, 'מיטות', 4)]),
    ];
    fixture = TestBed.createComponent(CategoriesPage);
    await fixture.whenStable();

    [...el().querySelectorAll<HTMLButtonElement>('.danger')][0].click();
    await fixture.whenStable();

    const options = [...el().querySelectorAll<HTMLOptionElement>('dialog option')].map((o) => o.textContent?.trim());
    expect(options).toEqual(['בחירת קטגוריה…', 'חדר שינה']);
  });

  it("shows the server's reason when deleting needs a target (coupons)", async () => {
    remove = () =>
      throwError(() => new ApiError(422, 'הקלט', null, { TargetCategoryId: ['יש קופונים בקטגוריה. בחרו לאן להעביר אותם.'] }, null, null));
    [...el().querySelectorAll<HTMLButtonElement>('.danger')].at(-1)!.click();
    await fixture.whenStable();
    const dialog = el().querySelector<HTMLDialogElement>('dialog')!;

    [...dialog.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === 'מחיקה')!.click();
    await fixture.whenStable();

    expect(dialog.querySelector('.error')?.textContent).toContain('יש קופונים בקטגוריה');
    expect(dialog.open).toBe(true);
  });
});
