import { FormControl } from '@angular/forms';
import { emailLike, formFieldOf, israeliPhone, notBlank } from './validators';

const control = (value: string) => new FormControl(value, { nonNullable: true });

describe('form validators', () => {
  it('notBlank refuses empty and spaces only', () => {
    expect(notBlank(control('   '))).toEqual({ required: true });
    expect(notBlank(control('א'))).toBeNull();
  });

  it('israeliPhone accepts Israeli numbers and leaves empty to notBlank', () => {
    expect(israeliPhone(control('050-1234567'))).toBeNull();
    expect(israeliPhone(control('+972 2 6543210'))).toBeNull();
    expect(israeliPhone(control('12345'))).toEqual({ phone: true });
    expect(israeliPhone(control(''))).toBeNull();
  });

  it('emailLike checks like the server: one @, not first or last (a Hebrew domain is fine)', () => {
    expect(emailLike(control('a@b.co'))).toBeNull();
    expect(emailLike(control('דוד@דוגמה.ישראל'))).toBeNull();
    expect(emailLike(control('a@b@c'))).toEqual({ email: true });
    expect(emailLike(control('@b.co'))).toEqual({ email: true });
    expect(emailLike(control('a@'))).toEqual({ email: true });
    expect(emailLike(control(''))).toBeNull();
  });

  it('formFieldOf turns the server field name into the form one', () => {
    expect(formFieldOf('FirstName')).toBe('firstName');
    expect(formFieldOf('Phone')).toBe('phone');
  });
});
