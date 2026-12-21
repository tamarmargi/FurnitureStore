import { toOrderParams } from './admin-orders-api.service';

describe('toOrderParams', () => {
  it('sends every status as its own parameter and leaves out empty fields', () => {
    const params = toOrderParams({
      status: ['Cancelled', 'Returned'],
      q: 'כהן',
      from: '2026-12-01',
      to: null,
      sort: 'total',
      dir: 'asc',
      page: 2,
    });

    expect(params.toString()).toBe(
      'page=2&status=Cancelled&status=Returned&q=%D7%9B%D7%94%D7%9F&from=2026-12-01&sort=total&dir=asc',
    );
  });

  it('sends only the page for the default list (orders to handle)', () => {
    expect(
      toOrderParams({ status: [], q: null, from: null, to: null, sort: null, dir: null, page: 1 }).toString(),
    ).toBe('page=1');
  });
});
