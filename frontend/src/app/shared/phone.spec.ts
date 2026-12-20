import { normalizePhone } from './phone';

describe('normalizePhone', () => {
  it('keeps digits only', () => {
    expect(normalizePhone('050-123 4567')).toBe('0501234567');
    expect(normalizePhone('02-6543210')).toBe('026543210');
  });

  it('turns +972 into 0', () => {
    expect(normalizePhone('+972 50 123 4567')).toBe('0501234567');
  });

  it('refuses what is not an Israeli number', () => {
    expect(normalizePhone('')).toBeNull();
    expect(normalizePhone(null)).toBeNull();
    expect(normalizePhone('12345')).toBeNull();
    expect(normalizePhone('5501234567')).toBeNull();
    expect(normalizePhone('050123456789')).toBeNull();
  });
});
