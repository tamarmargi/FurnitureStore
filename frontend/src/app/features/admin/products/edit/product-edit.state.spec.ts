import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { AdminProduct, ProductFormAttribute, SaveProductRequest } from '../../../../models/admin-product-edit.model';
import { AdminProductEditApiService } from '../../../../services/admin-product-edit-api.service';
import { adminProduct, formField } from './product-edit.fixtures';
import { emptyProduct, numberOf, ProductEditState, tabOf, textOf } from './product-edit.state';

describe('ProductEditState', () => {
  let state: ProductEditState;
  let update: (r: SaveProductRequest) => Observable<AdminProduct>;
  let create: (r: SaveProductRequest) => Observable<AdminProduct>;
  let sent: { kind: string; request: SaveProductRequest }[];
  let fieldRequests: number[][];
  let fields: () => Observable<ProductFormAttribute[]>;

  beforeEach(() => {
    sent = [];
    fieldRequests = [];
    update = (r) => of(adminProduct({ ...r, id: 5, rowVersion: 'p2' } as Partial<AdminProduct>));
    create = (r) => of(adminProduct({ ...r, id: 9, rowVersion: 'p1' } as Partial<AdminProduct>));
    fields = () => of([formField(1, 'Variant', 'Option', [{ id: 11, label: 'אגוז' }]), formField(2, 'Info', 'Number')]);
    TestBed.configureTestingModule({
      providers: [
        ProductEditState,
        {
          provide: AdminProductEditApiService,
          useValue: {
            get: () => of(adminProduct()),
            update: (_id: number, r: SaveProductRequest) => {
              sent.push({ kind: 'update', request: r });
              return update(r);
            },
            create: (r: SaveProductRequest) => {
              sent.push({ kind: 'create', request: r });
              return create(r);
            },
            formFields: (ids: number[]) => {
              fieldRequests.push(ids);
              return fields();
            },
          },
        },
      ],
    });
    state = TestBed.inject(ProductEditState);
  });

  it('loads a product into the form, without unsaved changes, and tells when something changed', () => {
    state.load(5).subscribe();

    expect(state.status()).toBe('ready');
    expect(state.draft().name).toBe('ספה פראג');
    expect(state.draft()).not.toHaveProperty('sitePath');
    expect(state.dirty()).toBe(false);

    state.patch({ name: 'ספה רומא' });
    expect(state.dirty()).toBe(true);
    state.patch({ name: 'ספה פראג' });
    expect(state.dirty()).toBe(false);
  });

  it('keeps the brand it loaded, since the form has no brand field (D61)', () => {
    state.load(5).subscribe();
    state.save().subscribe();

    expect(sent[0].request.brandId).toBe(2);
  });

  it('saves with the status asked for, and takes the saved version as the new start', () => {
    state.load(5).subscribe();
    state.patch({ name: 'ספה רומא' });

    state.save('Published').subscribe();

    expect(sent).toEqual([{ kind: 'update', request: expect.objectContaining({ name: 'ספה רומא', status: 'Published', rowVersion: 'p1' }) }]);
    expect(state.saved()?.rowVersion).toBe('p2');
    expect(state.dirty()).toBe(false);
  });

  it('sends the product SKU as the SKU of the one price row, and shows a row SKU error once, by the product SKU', () => {
    state.load(5).subscribe();
    const row = state.draft().variants[0];
    state.patch({ variants: [{ ...row, sku: state.draft().sku }] });
    state.patch({ sku: ' SF-9 ' });

    state.save().subscribe();
    expect(sent[0].request.variants.map((v) => v.sku)).toEqual(['SF-9']);

    update = () =>
      throwError(() => new ApiError(422, 'x', null, { Sku: ['מק"ט לא תקין.'], 'Variants[0].Sku': ['מק"ט לא תקין.'] }, null, null));
    state.save().subscribe();
    expect(state.problems()).toEqual([{ field: 'Sku', message: 'מק"ט לא תקין.', tab: 'general' }]);
  });

  it('keeps a different SKU the one price row already had, and the SKU of a row with variant values', () => {
    state.load(5).subscribe();
    const row = state.draft().variants[0];
    state.patch({ sku: 'BR-10', variants: [{ ...row, sku: 'BR-10-STD', options: [] }] });
    expect(state.rowSkuFollowsProduct()).toBe(false);
    state.save().subscribe();
    expect(sent[0].request.variants.map((v) => v.sku)).toEqual(['BR-10-STD']);

    // Before the category fields load the form cannot tell the attributes, so it goes by the row's values.
    state.fields.set([]);
    state.patch({ variants: [{ ...row, sku: 'BR-10-WAL', options: [{ attributeId: 1, optionId: 11 }] }] });
    state.save().subscribe();
    expect(sent[1].request.variants.map((v) => v.sku)).toEqual(['BR-10-WAL']);
  });

  it('sends no SKU for the one price row of a draft without an SKU', () => {
    state.startNew();
    state.patch({ variants: [{ ...state.draft().variants[0], id: null, sku: null, price: 100, salePrice: null, stock: null, isAvailable: true, leadTimeMinDays: null, leadTimeMaxDays: null, options: [], rowVersion: null }] });

    state.save('Draft').subscribe();

    expect(sent[0].request.variants.map((v) => v.sku)).toEqual([null]);
  });

  it('creates a new product', () => {
    state.startNew();
    state.patch({ name: 'כורסה' });

    state.save('Draft').subscribe();

    expect(sent[0].kind).toBe('create');
    expect(state.id()).toBe(9);
  });

  it('lists what to fix, each with its tab', () => {
    state.load(5).subscribe();
    update = () =>
      throwError(
        () =>
          new ApiError(422, 'חסר מחיר', null, { 'Variants[0].Price': ['חסר מחיר.'], 'Images': ['חסרה תמונה ראשית.'] }, null, null),
      );

    state.save('Published').subscribe((r) => expect(r).toBeNull());

    expect(state.problems()).toEqual([
      { field: 'Variants[0].Price', message: 'חסר מחיר.', tab: 'price' },
      { field: 'Images', message: 'חסרה תמונה ראשית.', tab: 'images' },
    ]);
    expect(state.problemFor('variants[0].price')).toBe('חסר מחיר.');
    expect(state.dirty()).toBe(false);
  });

  it('keeps my changes when someone else saved first, until I choose (409)', () => {
    state.load(5).subscribe();
    state.patch({ name: 'שלי' });
    const current = adminProduct({ name: 'של מישהו אחר', rowVersion: 'p9' });
    update = () => throwError(() => new ApiError(409, 'עודכן', null, {}, null, { current }));

    state.save().subscribe();

    expect(state.conflict()).toEqual(current);
    expect(state.draft().name).toBe('שלי');

    state.loadCurrent();
    expect(state.draft().name).toBe('של מישהו אחר');
    expect(state.conflict()).toBeNull();
    expect(state.dirty()).toBe(false);
  });

  it('keeps my changes over the current version, with its row versions and the stock it has where I did not change it', () => {
    state.load(5).subscribe();
    state.patch({
      name: 'שלי',
      variants: [
        state.draft().variants[0],
        { ...state.draft().variants[0], id: null, sku: 'NEW', rowVersion: null },
      ],
    });
    const current = adminProduct({
      rowVersion: 'p9',
      variants: [{ ...adminProduct().variants[0], stock: 1, rowVersion: 'v9' }],
    });
    update = () => throwError(() => new ApiError(409, 'עודכן', null, {}, null, { current }));
    state.save().subscribe();

    state.keepMine();

    const d = state.draft();
    expect(d.name).toBe('שלי');
    expect(d.rowVersion).toBe('p9');
    expect(d.variants[0]).toEqual(expect.objectContaining({ id: 50, rowVersion: 'v9', stock: 1 }));
    expect(d.variants[1]).toEqual(expect.objectContaining({ id: null, sku: 'NEW' }));
  });

  it('follows the current status when I did not change it, and says which variants added meanwhile will go', () => {
    state.load(5).subscribe();
    state.patch({ name: 'שלי' });
    const added = { ...adminProduct().variants[0], id: 77, sku: 'NEW-THERE', rowVersion: 'v7' };
    const current = adminProduct({ status: 'Hidden', rowVersion: 'p9', variants: [adminProduct().variants[0], added] });
    update = () => throwError(() => new ApiError(409, 'עודכן', null, {}, null, { current }));
    state.save().subscribe();

    state.keepMine();

    expect(state.draft().status).toBe('Hidden');
    expect(state.message()).toContain('1 וריאציות שנוספו בינתיים יוסרו בשמירה');
  });

  it('shows the conflict also when restoring or deleting', () => {
    state.load(5).subscribe();
    const current = adminProduct({ rowVersion: 'p9' });
    TestBed.inject(AdminProductEditApiService).restore = () =>
      throwError(() => new ApiError(409, 'עודכן', null, {}, null, { current }));
    TestBed.inject(AdminProductEditApiService).delete = () =>
      throwError(() => new ApiError(409, 'עודכן', null, {}, null, { current }));

    state.restore(4).subscribe((r) => expect(r).toBeNull());
    expect(state.conflict()).toEqual(current);
    state.clearOutcome();
    state.delete().subscribe((deleted) => expect(deleted).toBe(false));
    expect(state.conflict()).toEqual(current);
  });

  it('sends no primary category for a product without categories', () => {
    state.startNew();

    state.save('Draft').subscribe();

    expect(sent[0].request.primaryCategoryId).toBeNull();
  });

  it('shows hidden variant and price-option attributes only when the product uses them', () => {
    state.load(5).subscribe();
    state.fields.set([
      formField(1, 'Variant', 'Option', [], { isActive: false }),
      formField(2, 'Variant', 'Option', [], { isActive: false }),
      formField(3, 'PriceOption', 'Option', [], { isActive: false }),
    ]);
    state.patch({ variants: [{ ...state.draft().variants[0], options: [{ attributeId: 2, optionId: 21 }] }] });

    expect(state.variantAttributes().map((f) => f.attributeId)).toEqual([2]);
    expect(state.priceOptionAttributes()).toEqual([]);
  });

  it('finds a message about an item or any of its fields', () => {
    state.load(5).subscribe();
    update = () => throwError(() => new ApiError(422, 'x', null, { 'Attributes[2]': ['ערך מוסתר.'] }, null, null));
    state.save().subscribe();

    expect(state.problemIn('Attributes[2]')).toBe('ערך מוסתר.');
    expect(state.problemIn('Attributes[1]')).toBeNull();
  });

  it('keeps stock I changed myself when keeping my changes', () => {
    state.load(5).subscribe();
    state.patch({ variants: [{ ...state.draft().variants[0], stock: 10 }] });
    const current = adminProduct({ variants: [{ ...adminProduct().variants[0], stock: 1, rowVersion: 'v9' }] });
    update = () => throwError(() => new ApiError(409, 'עודכן', null, {}, null, { current }));
    state.save().subscribe();

    state.keepMine();

    expect(state.draft().variants[0].stock).toBe(10);
  });

  it('loads the fields of the categories once per set, the primary first', () => {
    state.startNew();
    state.patch({ categoryIds: [3, 7], primaryCategoryId: 7 });

    state.loadFields().subscribe();
    state.loadFields().subscribe();

    expect(fieldRequests).toEqual([[7, 3]]);
    expect(state.variantAttributes().map((f) => f.attributeId)).toEqual([1]);
    expect(state.infoAttributes().map((f) => f.attributeId)).toEqual([2]);
  });
});

describe('product form helpers', () => {
  it('finds the tab of a server field', () => {
    expect(tabOf('Name')).toBe('general');
    expect(tabOf('SaleType')).toBe('general');
    expect(tabOf('Variants[3].SalePrice')).toBe('price');
    expect(tabOf('$.Images[0].Url')).toBe('images');
    expect(tabOf('Attributes[1]')).toBe('specs');
    expect(tabOf('DeliveryFee')).toBe('delivery');
    expect(tabOf('Related')).toBe('related');
    expect(tabOf('Slug')).toBe('seo');
  });

  it('reads numbers and text from inputs, empty as null', () => {
    expect(numberOf('12.5')).toBe(12.5);
    expect(numberOf('  ')).toBeNull();
    expect(numberOf('abc')).toBeNull();
    expect(textOf('  ')).toBeNull();
    expect(textOf(' x ')).toBe(' x ');
  });

  it('starts a new product as a draft for purchase, free delivery and no lists', () => {
    expect(emptyProduct()).toEqual(expect.objectContaining({ status: 'Draft', saleType: 'Purchase', deliveryFee: 0, variants: [] }));
  });
});
