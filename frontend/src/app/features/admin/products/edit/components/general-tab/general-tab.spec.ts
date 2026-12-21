import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { AdminCategoriesApiService } from '../../../../../../services/admin-categories-api.service';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { categoryNode } from '../../../admin-product.fixtures';
import { emptyProduct, ProductEditState } from '../../product-edit.state';
import { GeneralTab } from './general-tab';

describe('GeneralTab', () => {
  let fixture: ComponentFixture<GeneralTab>;
  let state: ProductEditState;
  let fieldRequests: number[][];
  const el = () => fixture.nativeElement as HTMLElement;
  const box = (name: string) =>
    [...el().querySelectorAll<HTMLLabelElement>('.categories label')].find((l) => l.textContent?.trim() === name)!.querySelector('input')!;

  beforeEach(async () => {
    fieldRequests = [];
    TestBed.configureTestingModule({
      imports: [GeneralTab],
      providers: [
        ProductEditState,
        {
          provide: AdminCategoriesApiService,
          useValue: { tree: () => of([categoryNode(1, 'סלון', [categoryNode(2, 'ספות')]), categoryNode(3, 'חדר שינה')]) },
        },
        {
          provide: AdminProductEditApiService,
          useValue: {
            formFields: (ids: number[]) => {
              fieldRequests.push(ids);
              return of([]);
            },
          },
        },
      ],
    });
    state = TestBed.inject(ProductEditState);
    state.draft.set(emptyProduct());
    fixture = TestBed.createComponent(GeneralTab);
    await fixture.whenStable();
  });

  it('makes the first category the primary one, offers a choice of primary, and reloads the fields', async () => {
    box('ספות').click();
    box('חדר שינה').click();
    await fixture.whenStable();

    expect(state.draft().categoryIds).toEqual([2, 3]);
    expect(state.draft().primaryCategoryId).toBe(2);
    expect(fieldRequests).toEqual([[2], [2, 3]]);
    const primary = el().querySelector<HTMLSelectElement>('fieldset:last-of-type select')!;
    expect(primary.value).toBe('2');
    primary.value = '3';
    primary.dispatchEvent(new Event('change'));
    expect(state.draft().primaryCategoryId).toBe(3);
  });

  it('moves the primary category to the first one left when it is removed', () => {
    box('ספות').click();
    box('חדר שינה').click();

    box('ספות').click();

    expect(state.draft()).toEqual(expect.objectContaining({ categoryIds: [3], primaryCategoryId: 3 }));
  });

  it('ticks the "מבצע השבוע" label', () => {
    const weekly = [...el().querySelectorAll<HTMLLabelElement>('label.inline')].find((l) => l.textContent?.includes('מבצע השבוע'))!;

    weekly.querySelector('input')!.click();

    expect(state.draft().labels).toEqual(['WeeklyDeal']);
  });
});
