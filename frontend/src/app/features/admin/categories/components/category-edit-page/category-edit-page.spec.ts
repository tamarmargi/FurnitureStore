import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminCategory, SaveCategoryRequest } from '../../../../../models/admin-category.model';
import { AdminAttributesApiService } from '../../../../../services/admin-attributes-api.service';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { AdminImagesApiService } from '../../../../../services/admin-images-api.service';
import { adminCategory, categoryAttributes, node } from '../../category.fixtures';
import { CategoryEditPage } from './category-edit-page';

describe('CategoryEditPage', () => {
  let fixture: ComponentFixture<CategoryEditPage>;
  let params: BehaviorSubject<ParamMap>;
  let query: BehaviorSubject<ParamMap>;
  let created: SaveCategoryRequest[];
  let navigations: unknown[][];
  let uploads: string[];
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את הטופס בכתובת הנתונה. */
  async function open(id: string, parent?: string): Promise<void> {
    params.next(convertToParamMap({ id }));
    query.next(convertToParamMap(parent ? { parent } : {}));
    fixture = TestBed.createComponent(CategoryEditPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    params = new BehaviorSubject(convertToParamMap({ id: '2' }));
    query = new BehaviorSubject(convertToParamMap({}));
    created = [];
    navigations = [];
    uploads = [];
    TestBed.configureTestingModule({
      imports: [CategoryEditPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params, queryParamMap: query } },
        {
          provide: AdminCategoriesApiService,
          useValue: {
            tree: () => of([node(1, 'סלון', null, [node(2, 'ספות', 1)], { path: 'living-room' }), node(4, 'חדר שינה', null)]),
            get: () => of(adminCategory()),
            create: (r: SaveCategoryRequest) => {
              created.push(r);
              return of(adminCategory({ ...(r as Partial<AdminCategory>), id: 7 }));
            },
            attributes: () => of(categoryAttributes()),
          },
        },
        { provide: AdminAttributesApiService, useValue: { list: () => of([]) } },
        {
          provide: AdminImagesApiService,
          useValue: {
            upload: (_files: File[], folder: string) => {
              uploads.push(folder);
              return of([{ url: '/media/categories/x.webp', width: 1, height: 1, sizes: [] }]);
            },
          },
        },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands) => {
      navigations.push(commands as unknown[]);
      return Promise.resolve(true);
    });
  });

  it('creates a category under the parent from the address, and moves to its address', async () => {
    await open('new', '1');

    expect(el().querySelector('#ctab-attributes')).toBeNull();
    const select = el().querySelector<HTMLSelectElement>('select')!;
    expect(select.value).toBe('1');
    const [name, slug] = [...el().querySelectorAll<HTMLInputElement>('input[type="text"]')];
    name.value = 'פינות ישיבה';
    name.dispatchEvent(new Event('input'));
    slug.value = ' Corner Sofas ';
    slug.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    expect(el().textContent).toContain('/category/living-room/corner-sofas');

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('יצירת הקטגוריה'))!.click();
    await fixture.whenStable();

    expect(created[0]).toEqual(expect.objectContaining({ parentId: 1, name: 'פינות ישיבה', slug: 'corner-sofas' }));
    expect(navigations).toEqual([['/admin/categories', 7]]);
  });

  it('offers as parents only categories outside its own subtree', async () => {
    await open('2');

    const options = [...el().querySelectorAll<HTMLOptionElement>('select option')].map((o) => o.textContent?.trim());
    expect(options).toEqual(['— קטגוריה ראשית —', 'סלון', 'חדר שינה']);
  });

  it('makes a new category a main one when the parent in the link cannot take it', async () => {
    await open('new', '99');

    expect(el().querySelector<HTMLSelectElement>('select')!.value).toBe('');
    expect(el().textContent).toContain('היא תיווצר כקטגוריה ראשית');
    expect(await fixture.componentInstance.canLeave()).toBe(true);
  });

  it('uploads the category image to the categories folder', async () => {
    await open('2');
    el().querySelector<HTMLButtonElement>('#ctab-images')!.click();
    await fixture.whenStable();
    const input = el().querySelector<HTMLInputElement>('input[type="file"]')!;
    Object.defineProperty(input, 'files', { value: [new File(['x'], 'a.jpg', { type: 'image/jpeg' })], configurable: true });

    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();

    expect(uploads).toEqual(['categories']);
    expect(el().querySelector<HTMLImageElement>('.image img')!.getAttribute('src')).toBe('/media/categories/x.webp');
  });

  it('asks before leaving with unsaved changes', async () => {
    await open('2');
    const name = el().querySelector<HTMLInputElement>('input[type="text"]')!;
    name.value = 'שינוי';
    name.dispatchEvent(new Event('input'));
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);

    expect(await fixture.componentInstance.canLeave()).toBe(false);
    confirm.mockRestore();
  });

  it('opens the attributes tab of an existing category', async () => {
    await open('2');

    el().querySelector<HTMLButtonElement>('#ctab-attributes')!.click();
    await fixture.whenStable();

    expect(el().querySelector('app-category-attributes-tab')).not.toBeNull();
    expect(el().textContent).toContain('מידות');
  });
});
