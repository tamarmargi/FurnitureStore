import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../core/api-error';
import {
  AdminCategory,
  CategoryAttributes,
  SaveCategoryAttributesRequest,
  SaveCategoryRequest,
} from '../../../models/admin-category.model';
import { AdminCategoriesApiService } from '../../../services/admin-categories-api.service';
import { adminCategory, binding, categoryAttributes } from './category.fixtures';
import { CategoryEditState, emptyCategory } from './category-edit.state';

describe('CategoryEditState', () => {
  let state: CategoryEditState;
  let update: (r: SaveCategoryRequest) => Observable<AdminCategory>;
  let saveAttributes: (r: SaveCategoryAttributesRequest) => Observable<CategoryAttributes>;
  let attributeRequests: SaveCategoryAttributesRequest[];
  let attributes: () => Observable<CategoryAttributes>;
  let gets: number;
  let current: AdminCategory;

  beforeEach(() => {
    attributeRequests = [];
    attributes = () => of(categoryAttributes());
    gets = 0;
    current = adminCategory();
    update = (r) => of(adminCategory({ ...(r as Partial<AdminCategory>), rowVersion: 'c2' }));
    saveAttributes = (r) => of(categoryAttributes({ rowVersion: 'c3', own: [binding(r.bindings[0].attributeId, r.bindings[0])] }));
    TestBed.configureTestingModule({
      providers: [
        CategoryEditState,
        {
          provide: AdminCategoriesApiService,
          useValue: {
            tree: () => of([]),
            get: () => {
              gets++;
              return of(current);
            },
            update: (_id: number, r: SaveCategoryRequest) => update(r),
            create: (r: SaveCategoryRequest) => of(adminCategory({ ...(r as Partial<AdminCategory>), id: 7 })),
            attributes: () => attributes(),
            saveAttributes: (_id: number, r: SaveCategoryAttributesRequest) => {
              attributeRequests.push(r);
              return saveAttributes(r);
            },
          },
        },
      ],
    });
    state = TestBed.inject(CategoryEditState);
  });

  it('starts a new category under the parent from the address, shown and in the menu', () => {
    state.startNew(4);

    expect(state.draft()).toEqual(emptyCategory(4));
    expect(state.draft()).toEqual(expect.objectContaining({ isVisible: true, showInMenu: true }));
  });

  it('saves the details with the row version shown, and tells unsaved changes', () => {
    state.load(2).subscribe();
    state.patch({ name: 'ספות ופינות' });
    expect(state.dirty()).toBe(true);

    state.save().subscribe();

    expect(state.saved()?.rowVersion).toBe('c2');
    expect(state.dirty()).toBe(false);
  });

  it("saves the attributes with the category's row version and takes the new one for the details", () => {
    state.load(2).subscribe();
    state.loadAttributes();
    state.own.update((list) => [{ ...list[0], isRequired: true }, list[1]]);
    expect(state.attributesDirty()).toBe(true);

    state.saveAttributes().subscribe();

    expect(attributeRequests).toEqual([
      {
        rowVersion: 'c1',
        bindings: [
          { attributeId: 3, isRequired: true, isFilter: true, usage: 'Info', showInSpecs: true },
          { attributeId: 4, isRequired: false, isFilter: false, usage: 'Info', showInSpecs: true },
        ],
      },
    ]);
    expect(state.saved()?.rowVersion).toBe('c3');
    expect(state.draft().rowVersion).toBe('c3');
    expect(state.dirty()).toBe(false);
  });

  it('keeps unsaved details unsaved when the attributes are saved', () => {
    state.load(2).subscribe();
    state.loadAttributes();
    state.patch({ topText: 'חדש' });

    state.saveAttributes().subscribe();

    expect(state.detailsDirty()).toBe(true);
    expect(state.draft().rowVersion).toBe('c3');
  });

  it('takes the new version for the details after its own attributes save, even when the details have changes', () => {
    state.load(2).subscribe();
    state.loadAttributes();
    state.patch({ name: 'ספות ופינות' });

    state.saveAttributes().subscribe();
    state.patch({ name: 'ספות' });

    expect(state.draft().rowVersion).toBe('c3');
    expect(state.dirty()).toBe(false);
  });

  it('never puts a newer category version on older details: reloads them, or shows a conflict when they changed', () => {
    state.load(2).subscribe();
    current = adminCategory({ name: 'שם חדש ממקום אחר', rowVersion: 'c5' });
    attributes = () => of(categoryAttributes({ rowVersion: 'c5' }));

    state.loadAttributes();
    expect(state.draft()).toEqual(expect.objectContaining({ name: 'שם חדש ממקום אחר', rowVersion: 'c5' }));
    expect(state.dirty()).toBe(false);

    state.patch({ topText: 'שלי' });
    current = adminCategory({ rowVersion: 'c6' });
    attributes = () => of(categoryAttributes({ rowVersion: 'c6' }));
    state.loadAttributes(true);
    expect(state.conflict()?.rowVersion).toBe('c6');
    expect(state.draft().rowVersion).toBe('c5');
  });

  it('loads the attributes once, so coming back to the tab keeps unsaved changes', () => {
    state.load(2).subscribe();
    state.loadAttributes();
    state.own.update((list) => list.slice(1));
    let loads = 0;
    attributes = () => {
      loads++;
      return of(categoryAttributes());
    };

    state.loadAttributes();

    expect(loads).toBe(0);
    expect(state.attributesDirty()).toBe(true);
  });

  it('shows the current attributes after a 409 on saving them', () => {
    state.load(2).subscribe();
    state.loadAttributes();
    state.own.update((list) => list.slice(1));
    saveAttributes = () =>
      throwError(() => new ApiError(409, 'x', null, {}, null, { current: categoryAttributes({ own: [binding(7)] }) }));

    state.saveAttributes().subscribe((saved) => expect(saved).toBe(false));

    expect(state.own().map((b) => b.attributeId)).toEqual([7]);
    expect(state.message()).toContain('השינויים שלך לא נשמרו');
  });

  it('reloads the attributes with the current version after a details conflict', () => {
    state.load(2).subscribe();
    state.loadAttributes();
    const latest = adminCategory({ rowVersion: 'c9' });
    update = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: latest }));
    state.patch({ name: 'שלי' });
    state.save().subscribe();
    attributes = () => of(categoryAttributes({ own: [binding(8)], rowVersion: 'c9' }));

    state.loadCurrent();

    expect(state.own().map((b) => b.attributeId)).toEqual([8]);
    expect(state.dirty()).toBe(false);
  });

  it('makes a new category a main one without marking it changed', () => {
    state.startNew(99);

    state.dropParent();

    expect(state.draft().parentId).toBeNull();
    expect(state.dirty()).toBe(false);
  });

  it('shows the current version when someone else saved first (409), and loads it on request', () => {
    state.load(2).subscribe();
    state.patch({ name: 'שלי' });
    const current = adminCategory({ name: 'של מישהו אחר', rowVersion: 'c9' });
    update = () => throwError(() => new ApiError(409, 'עודכנה', null, {}, null, { current }));

    state.save().subscribe((r) => expect(r).toBeNull());
    expect(state.conflict()).toEqual(current);
    expect(state.draft().name).toBe('שלי');

    state.loadCurrent();
    expect(state.draft().name).toBe('של מישהו אחר');
  });

  it('lists the field messages of a refused save', () => {
    state.load(2).subscribe();
    update = () => throwError(() => new ApiError(422, 'x', null, { Slug: ['הכתובת תפוסה.'] }, null, null));

    state.save().subscribe();

    expect(state.problemFor('slug')).toBe('הכתובת תפוסה.');
  });
});
