import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CategoryNode } from '../../../models/category.model';
import { MainNav } from './main-nav';

/** יוצר קטגוריה לבדיקה, עם כתובת ותתי-קטגוריות. */
function node(id: number, name: string, path: string, children: CategoryNode[] = []): CategoryNode {
  return {
    id,
    name,
    slug: path,
    path,
    imageUrl: null,
    showInMenu: true,
    fromPrice: null,
    children,
    bannerUrl: null,
    topText: null,
    seoTitle: null,
    seoDescription: null,
  };
}

const MENU = [
  node(1, 'חדר שינה', 'bedroom', [
    node(2, 'מיטות', 'bedroom/beds', [node(3, 'מיטות מרופדות', 'bedroom/beds/upholstered')]),
  ]),
  node(4, 'מזרנים', 'mattresses'),
];

describe('MainNav', () => {
  let fixture: ComponentFixture<MainNav>;
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [MainNav], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(MainNav);
    fixture.componentRef.setInput('menu', MENU);
    await fixture.whenStable();
  });

  it('shows a button for a room with subcategories, a link for one without, and the sale link', () => {
    expect(el().querySelector('button.top')?.textContent?.trim()).toBe('חדר שינה');
    const links = Array.from(el().querySelectorAll('a.top')).map((a) => a.getAttribute('href'));
    expect(links).toEqual(['/category/mattresses', '/sale']);
  });

  it('opens the mega menu on click (keyboard or tap) and closes it on Escape', async () => {
    const button = el().querySelector<HTMLButtonElement>('button.top')!;
    button.click();
    await fixture.whenStable();

    expect(button.getAttribute('aria-expanded')).toBe('true');
    const hrefs = Array.from(el().querySelectorAll('.mega a')).map((a) => a.getAttribute('href'));
    expect(hrefs).toEqual([
      '/category/bedroom/beds',
      '/category/bedroom/beds/upholstered',
      '/category/bedroom',
    ]);

    button.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await fixture.whenStable();

    expect(button.getAttribute('aria-expanded')).toBe('false');
  });
});
