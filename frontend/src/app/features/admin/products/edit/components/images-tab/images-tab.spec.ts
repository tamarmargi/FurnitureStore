import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../../core/api-error';
import { UploadedImage } from '../../../../../../models/admin-product-edit.model';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { adminProduct, formField } from '../../product-edit.fixtures';
import { ProductEditState, toRequest } from '../../product-edit.state';
import { ImagesTab, moveItem } from './images-tab';

describe('moveItem', () => {
  it('moves an item to another place, and leaves the list alone for a place outside it', () => {
    expect(moveItem(['a', 'b', 'c'], 0, 2)).toEqual(['b', 'c', 'a']);
    expect(moveItem(['a', 'b', 'c'], 2, 0)).toEqual(['c', 'a', 'b']);
    expect(moveItem(['a', 'b'], 1, 5)).toEqual(['a', 'b']);
  });
});

describe('ImagesTab', () => {
  let fixture: ComponentFixture<ImagesTab>;
  let state: ProductEditState;
  let upload: () => Observable<UploadedImage[]>;
  const el = () => fixture.nativeElement as HTMLElement;
  const urls = () => state.draft().images.map((i) => i.url);
  const image = (url: string) => ({ url, alt: null, isMain: false, optionId: null });

  beforeEach(async () => {
    upload = () => of([{ url: '/media/products/a.webp', width: 1600, height: 1200, sizes: [] }]);
    TestBed.configureTestingModule({
      imports: [ImagesTab],
      providers: [
        ProductEditState,
        { provide: AdminProductEditApiService, useValue: { uploadImages: () => upload() } },
      ],
    });
    state = TestBed.inject(ProductEditState);
    state.draft.set(toRequest(adminProduct()));
    fixture = TestBed.createComponent(ImagesTab);
    await fixture.whenStable();
  });

  /** "בוחר" קבצים בשדה ההעלאה. */
  async function chooseFiles(count: number): Promise<void> {
    const input = el().querySelector<HTMLInputElement>('input[type="file"]')!;
    const files = Array.from({ length: count }, (_, i) => new File(['x'], `${i}.jpg`, { type: 'image/jpeg' }));
    Object.defineProperty(input, 'files', { value: files, configurable: true });
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
  }

  it('uploads files and makes the first image of the product the main one', async () => {
    await chooseFiles(1);

    expect(state.draft().images).toEqual([{ url: '/media/products/a.webp', alt: null, isMain: true, optionId: null }]);
  });

  it('says why an upload failed, from the message per file', async () => {
    upload = () =>
      throwError(() => new ApiError(400, 'הקלט אינו תקין.', null, { 'files[0]': ['הקובץ 0.jpg אינו תמונה.'] }, null, null));

    await chooseFiles(1);

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('הקובץ 0.jpg אינו תמונה.');
  });

  it('refuses more than 10 files at once, and files over 20MB, before uploading', async () => {
    let uploads = 0;
    upload = () => {
      uploads++;
      return of([]);
    };

    await chooseFiles(11);
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('עד 10 תמונות בכל פעם');

    const input = el().querySelector<HTMLInputElement>('input[type="file"]')!;
    const big = new File(['x'], 'big.jpg', { type: 'image/jpeg' });
    Object.defineProperty(big, 'size', { value: 21 * 1024 * 1024 });
    Object.defineProperty(input, 'files', { value: [big], configurable: true });
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('big.jpg גדול מ-20MB');
    expect(uploads).toBe(0);
  });

  it('offers only colours the product uses, and shows the saved one', async () => {
    state.fields.set([formField(1, 'Variant', 'Option', [{ id: 11, label: 'אגוז' }, { id: 12, label: 'אלון' }])]);
    state.patch({
      variants: [{ ...state.draft().variants[0], options: [{ attributeId: 1, optionId: 12 }] }],
      images: [{ url: '/a', alt: null, isMain: true, optionId: 12 }],
    });
    await fixture.whenStable();

    const options = [...el().querySelectorAll<HTMLOptionElement>('.gallery select option')];
    expect(options.map((o) => o.textContent?.trim())).toEqual(['לכל הצבעים', 'מאפיין 1: אלון']);
    expect(el().querySelector<HTMLSelectElement>('.gallery select')!.value).toBe('12');
  });

  it('adds a link only when it is https or a path on the site', async () => {
    const link = el().querySelector<HTMLInputElement>('input[type="url"]')!;
    link.value = 'http://other.example/a.jpg';
    link.dispatchEvent(new Event('input'));
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('הוספת קישור'))!.click();
    await fixture.whenStable();
    expect(urls()).toEqual([]);
    expect(el().textContent).toContain('הקישור חייב להתחיל ב-https://');

    link.value = 'https://cdn.example/a.jpg';
    link.dispatchEvent(new Event('input'));
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('הוספת קישור'))!.click();
    expect(urls()).toEqual(['https://cdn.example/a.jpg']);
  });

  it('moves images with the arrows and makes another one the main image', async () => {
    state.patch({ images: [{ ...image('/a'), isMain: true }, image('/b'), image('/c')] });
    await fixture.whenStable();

    el().querySelector<HTMLButtonElement>('button[aria-label="הזזת תמונה 1 אחורה"]')!.click();
    expect(urls()).toEqual(['/b', '/a', '/c']);
    await fixture.whenStable();

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('תמונה ראשית'))!.click();
    expect(state.draft().images.map((i) => i.isMain)).toEqual([true, false, false]);
  });

  it('moves an image by dragging it onto another', async () => {
    state.patch({ images: [image('/a'), image('/b'), image('/c')] });
    await fixture.whenStable();
    const items = el().querySelectorAll('.gallery li');

    items[0].dispatchEvent(new Event('dragstart'));
    const over = new Event('dragover', { cancelable: true });
    items[2].dispatchEvent(over);
    items[2].dispatchEvent(new Event('drop', { cancelable: true }));

    expect(over.defaultPrevented).toBe(true);
    expect(urls()).toEqual(['/b', '/c', '/a']);
  });

  it('refuses more than 30 images', async () => {
    state.patch({ images: Array.from({ length: 30 }, (_, i) => image(`/${i}`)) });

    await chooseFiles(1);

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('אפשר עד 30 תמונות');
    expect(urls().length).toBe(30);
  });
});
