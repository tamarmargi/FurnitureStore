import {
  clearCheckoutDraft,
  loadCheckoutDraft,
  saveCheckoutDraft,
  splitFullName,
  CheckoutDraft,
} from './checkout-draft';

const DRAFT: CheckoutDraft = {
  firstName: 'ישראל',
  lastName: 'ישראלי',
  phone: '0501234567',
  email: 'a@b.co',
  city: 'בית שמש',
  street: 'הגפן 1',
  floor: '2',
  hasElevator: true,
  deliveryNotes: null,
};

describe('checkout draft', () => {
  beforeEach(() => sessionStorage.clear());

  it('keeps what was typed for this tab, and forgets it after the order', () => {
    saveCheckoutDraft(sessionStorage, DRAFT);
    expect(loadCheckoutDraft(sessionStorage)).toEqual(DRAFT);

    clearCheckoutDraft(sessionStorage);
    expect(loadCheckoutDraft(sessionStorage)).toBeNull();
  });

  it('ignores a broken draft and blocked storage', () => {
    sessionStorage.setItem('checkout-draft', '{oops');
    expect(loadCheckoutDraft(sessionStorage)).toBeNull();

    const blocked = {
      getItem: () => {
        throw new Error('blocked');
      },
      setItem: () => {
        throw new Error('blocked');
      },
      removeItem: () => {
        throw new Error('blocked');
      },
    } as unknown as Storage;
    expect(() => saveCheckoutDraft(blocked, DRAFT)).not.toThrow();
    expect(loadCheckoutDraft(blocked)).toBeNull();
    expect(() => clearCheckoutDraft(blocked)).not.toThrow();
    expect(loadCheckoutDraft(null)).toBeNull();
  });
});

describe('splitFullName', () => {
  it('takes the first word as the first name and the rest as the last name', () => {
    expect(splitFullName('  ישראל בן  דוד ')).toEqual({ firstName: 'ישראל', lastName: 'בן דוד' });
    expect(splitFullName('ישראל')).toEqual({ firstName: 'ישראל', lastName: '' });
    expect(splitFullName('')).toEqual({ firstName: '', lastName: '' });
  });
});
