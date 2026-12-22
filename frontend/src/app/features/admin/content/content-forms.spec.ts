import { ApiError } from '../../../core/api-error';
import { conflictCurrent, errorMessage, isSafeUrl, orNull } from './content-forms';

describe('content form helpers', () => {
  it('accepts https links and site paths only, like the server', () => {
    expect(isSafeUrl('https://example.com/a.jpg')).toBe(true);
    expect(isSafeUrl('/sale')).toBe(true);
    expect(isSafeUrl('//evil.example.com')).toBe(false);
    expect(isSafeUrl('/\\evil.example.com')).toBe(false);
    expect(isSafeUrl('http://example.com')).toBe(false);
    expect(isSafeUrl('javascript:alert(1)')).toBe(false);
    expect(isSafeUrl('/a b')).toBe(false);
    expect(isSafeUrl('')).toBe(false);
  });

  it('shows the first field error, else the title, else the fallback', () => {
    expect(errorMessage(new ApiError(400, 'כותרת', null, { Phone: ['מספר טלפון לא תקין.'] }, null, null), 'x')).toBe('מספר טלפון לא תקין.');
    expect(errorMessage(new ApiError(500, 'כותרת', null, {}, null, null), 'x')).toBe('כותרת');
    expect(errorMessage(new Error('boom'), 'נכשל')).toBe('נכשל');
  });

  it('reads the current version only from a 409', () => {
    expect(conflictCurrent(new ApiError(409, 'x', null, {}, null, { current: { a: 1 } }))).toEqual({ a: 1 });
    expect(conflictCurrent(new ApiError(422, 'x', null, {}, null, { current: { a: 1 } }))).toBeNull();
    expect(conflictCurrent(new Error('x'))).toBeNull();
  });

  it('turns blank text into null', () => {
    expect(orNull('  ')).toBeNull();
    expect(orNull(' a ')).toBe('a');
  });
});
