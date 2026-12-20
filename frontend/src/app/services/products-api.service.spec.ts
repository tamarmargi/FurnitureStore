import { convertToParamMap } from '@angular/router';
import { parseQuery } from '../features/catalog/catalog-query';
import { toApiParams } from './products-api.service';

describe('toApiParams', () => {
  it('sends filters as the API expects: repeated attr and brand, sort split into sort and dir', () => {
    const query = parseQuery(
      convertToParamMap({
        attr: ['color:12', 'size:3'],
        brand: '4',
        sort: 'priceDesc',
        inStock: 'true',
      }),
      { category: 'bedroom', saleMode: false },
    );

    const params = toApiParams(query, 2, 16);

    expect(params.toString()).toBe(
      'page=2&pageSize=16&category=bedroom&attr=color:12&attr=size:3&brand=4&inStock=true&sort=price&dir=desc',
    );
  });

  it('leaves out the default sort', () => {
    const query = parseQuery(convertToParamMap({}), { category: null, saleMode: true });

    expect(toApiParams(query, 1, 16).toString()).toBe('page=1&pageSize=16&onSale=true');
  });
});
