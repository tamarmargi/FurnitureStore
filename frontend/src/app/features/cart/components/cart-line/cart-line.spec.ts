import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { cartLine } from '../../cart.fixtures';
import { CartLine } from './cart-line';

describe('CartLine', () => {
  let fixture: ComponentFixture<CartLine>;
  let quantities: number[];
  let removed: number;
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (label: string) =>
    el().querySelector<HTMLButtonElement>(`button[aria-label="${label}"]`)!;

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [CartLine], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(CartLine);
    fixture.componentRef.setInput(
      'line',
      cartLine({ addons: [{ id: 1, name: 'פינוי רהיט ישן', priceDelta: 100 }] }),
    );
    fixture.componentRef.setInput('quantity', 2);
    quantities = [];
    removed = 0;
    fixture.componentInstance.quantityChanged.subscribe((q) => quantities.push(q));
    fixture.componentInstance.removed.subscribe(() => removed++);
    await fixture.whenStable();
  });

  it('shows the choices and add-ons in one line', () => {
    expect(el().querySelector('.details')?.textContent).toBe('צבע: אפור · + פינוי רהיט ישן');
  });

  it('emits the next quantity from the + and − buttons', () => {
    button('הוספת כמות').click();
    button('הפחתת כמות').click();

    expect(quantities).toEqual([3, 1]);
  });

  it('cannot go below 1', async () => {
    fixture.componentRef.setInput('quantity', 1);
    await fixture.whenStable();

    expect(button('הפחתת כמות').disabled).toBe(true);
  });

  it('keeps a typed quantity between 1 and 99 and writes it back to the field', () => {
    const field = el().querySelector<HTMLInputElement>('input[type="number"]')!;

    field.value = '250';
    field.dispatchEvent(new Event('change'));
    expect(field.value).toBe('99');

    field.value = '';
    field.dispatchEvent(new Event('change'));
    expect(quantities).toEqual([99, 1]);
  });

  it('shows the problem the server found, linked to the quantity', async () => {
    fixture.componentRef.setInput(
      'line',
      cartLine({ issue: 'OutOfStock', issueMessage: 'המוצר אזל מהמלאי.' }),
    );
    await fixture.whenStable();

    const issue = el().querySelector('.issue')!;
    expect(issue.textContent).toBe('המוצר אזל מהמלאי.');
    expect(el().querySelector('.qty')?.getAttribute('aria-describedby')).toBe(issue.id);
  });

  it('emits removal', () => {
    button('הסרת ספה דגם ונציה מהסל').click();

    expect(removed).toBe(1);
  });

  it('in the side window shows the quantity without the stepper', async () => {
    fixture.componentRef.setInput('compact', true);
    await fixture.whenStable();

    expect(el().querySelector('.qty')).toBeNull();
    expect(el().textContent).toContain('כמות: 2');
  });
});
