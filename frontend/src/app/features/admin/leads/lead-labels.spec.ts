import { convertToParamMap } from '@angular/router';
import { changedByText, formatPhone } from './lead-labels';
import { parseLeadAddress, toLeadAddress, toLeadQuery } from './leads-list.state';

describe('lead labels', () => {
  it('writes phones with dashes', () => {
    expect(formatPhone('0501234567')).toBe('050-123-4567');
    expect(formatPhone('031234567')).toBe('03-123-4567');
    expect(formatPhone('123')).toBe('123');
  });

  it('names the website as the first changer', () => {
    expect(changedByText('website')).toBe('האתר');
    expect(changedByText('admin@store.test')).toBe('admin@store.test');
  });
});

describe('lead list address', () => {
  it('starts on new leads and ignores bad values', () => {
    expect(parseLeadAddress(convertToParamMap({}))).toEqual({ tab: 'new', type: null, noSpam: false, q: null, page: 1 });
    expect(parseLeadAddress(convertToParamMap({ tab: 'x', type: 'sms', spam: 'true', page: '0' }))).toEqual({
      tab: 'new',
      type: null,
      noSpam: false,
      q: null,
      page: 1,
    });
    expect(parseLeadAddress(convertToParamMap({ tab: 'all', type: 'quote', spam: 'false', q: ' 050 ', page: '2' }))).toEqual({
      tab: 'all',
      type: 'quote',
      noSpam: true,
      q: '050',
      page: 2,
    });
  });

  it('writes only what is not the default, and "all" asks for every status', () => {
    expect(toLeadAddress({ tab: 'new', type: null, noSpam: false, q: null, page: 1 })).toEqual({});
    expect(toLeadAddress({ tab: 'closed', type: 'contact', noSpam: true, q: 'דנה', page: 3 })).toEqual({
      tab: 'closed',
      type: 'contact',
      spam: 'false',
      q: 'דנה',
      page: 3,
    });
    expect(toLeadQuery({ tab: 'all', type: null, noSpam: false, q: null, page: 1 }).status).toBeNull();
    expect(toLeadQuery({ tab: 'inProgress', type: 'quote', noSpam: true, q: null, page: 2 })).toEqual({
      status: 'inProgress',
      type: 'quote',
      spam: false,
      q: null,
      page: 2,
      pageSize: 25,
    });
  });
});
