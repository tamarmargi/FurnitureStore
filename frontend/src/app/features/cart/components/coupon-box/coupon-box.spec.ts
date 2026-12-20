import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, Subject } from 'rxjs';
import { CartState } from '../../cart.state';
import { CouponBox } from './coupon-box';

describe('CouponBox', () => {
  let fixture: ComponentFixture<CouponBox>;
  let applied: string[];
  let removed: number;
  let answer: () => Observable<string | null>;
  const el = () => fixture.nativeElement as HTMLElement;
  const field = () => el().querySelector<HTMLInputElement>('#coupon-code')!;
  const submit = () => el().querySelector<HTMLButtonElement>('button[type="submit"]')!;

  /** מקליד קוד ושולח את הטופס. */
  async function apply(code: string): Promise<void> {
    field().value = code;
    field().dispatchEvent(new Event('input'));
    await fixture.whenStable();
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  beforeEach(async () => {
    applied = [];
    removed = 0;
    answer = () => of(null);
    TestBed.configureTestingModule({
      imports: [CouponBox],
      providers: [
        {
          provide: CartState,
          useValue: {
            applyCoupon: (code: string) => {
              applied.push(code);
              return answer();
            },
            removeCoupon: () => removed++,
          },
        },
      ],
    });
    fixture = TestBed.createComponent(CouponBox);
    await fixture.whenStable();
  });

  it('cannot apply an empty code', async () => {
    expect(submit().disabled).toBe(true);

    await apply('   ');

    expect(applied).toEqual([]);
  });

  it('applies the code and clears the field', async () => {
    await apply('SAVE10');

    expect(applied).toEqual(['SAVE10']);
    expect(field().value).toBe('');
  });

  it('shows the reason the server gave, and keeps the code', async () => {
    answer = () => of('קוד הקופון אינו תקף.');

    await apply('NOPE');

    expect(el().querySelector('#coupon-error')?.textContent).toBe('קוד הקופון אינו תקף.');
    expect(field().getAttribute('aria-invalid')).toBe('true');
    expect(field().value).toBe('NOPE');
  });

  it('does not apply twice while waiting for the server', async () => {
    const pending = new Subject<string | null>();
    answer = () => pending;

    await apply('SAVE10');
    expect(submit().textContent?.trim()).toBe('בודק…');
    await apply('SAVE10');

    expect(applied).toEqual(['SAVE10']);
  });

  it('shows an applied coupon with its discount and removes it', async () => {
    fixture.componentRef.setInput('coupon', {
      code: 'SAVE10',
      discount: 120,
      issue: null,
      issueMessage: null,
    });
    await fixture.whenStable();

    expect(el().textContent).toContain('SAVE10');
    el().querySelector<HTMLButtonElement>('.remove')!.click();
    expect(removed).toBe(1);
  });

  it('shows why an applied coupon stopped applying', async () => {
    fixture.componentRef.setInput('coupon', {
      code: 'SAVE10',
      discount: 0,
      issue: 'MinimumNotReached',
      issueMessage: 'הקופון תקף מ-1,000 ₪.',
    });
    await fixture.whenStable();

    expect(el().querySelector('[role="alert"]')?.textContent).toBe('הקופון תקף מ-1,000 ₪.');
  });
});
