import {
  PriceOptionGroup,
  ProductVariant,
  VariantAttribute,
} from '../../models/product-details.model';
import {
  cheapestVariant,
  defaultPriceOptions,
  findVariant,
  isCombinable,
  leadOptionsOf,
  selectionOf,
  selectOption,
  unitPrice,
} from './variant-selection';

// Colour (1 grey, 2 beige, 3 green) × size (10 small, 11 large).
const COLOR = 1;
const SIZE = 2;
const ATTRS: VariantAttribute[] = [
  {
    id: COLOR,
    code: 'color',
    name: 'צבע',
    options: [1, 2, 3].map((id) => ({
      id,
      label: `c${id}`,
      hexColor: '#000',
      swatchUrl: null,
      isAvailable: id !== 3,
    })),
  },
  {
    id: SIZE,
    code: 'size',
    name: 'מידה',
    options: [10, 11].map((id) => ({
      id,
      label: `s${id}`,
      hexColor: null,
      swatchUrl: null,
      isAvailable: true,
    })),
  },
];

/** יוצר וריאציה לבדיקה עם הערכים, המחיר והזמינות הנתונים. */
function variant(id: number, options: number[], price: number, isAvailable = true): ProductVariant {
  return {
    id,
    sku: `v${id}`,
    optionIds: options,
    regularPrice: price,
    price,
    savings: null,
    isAvailable,
    isMadeToOrder: false,
    leadTimeMinDays: null,
    leadTimeMaxDays: null,
  };
}

const VARIANTS = [
  variant(1, [1, 10], 1000),
  variant(2, [1, 11], 1400),
  variant(3, [2, 10], 900, false), // beige small: sold out
  variant(4, [2, 11], 1300),
  variant(5, [3, 10], 800, false), // green: sold out everywhere
];

describe('variant selection', () => {
  it('starts with the cheapest variant that can be bought', () => {
    expect(cheapestVariant(VARIANTS)?.id).toBe(1);
    expect(selectionOf(VARIANTS[0], ATTRS)).toEqual({ [COLOR]: 1, [SIZE]: 10 });
  });

  it('falls back to the cheapest of all when nothing can be bought', () => {
    expect(cheapestVariant(VARIANTS.map((v) => ({ ...v, isAvailable: false })))?.id).toBe(5);
  });

  it('finds the variant of a full selection, or none when one is missing', () => {
    expect(findVariant(VARIANTS, ATTRS, { [COLOR]: 2, [SIZE]: 11 })?.id).toBe(4);
    expect(findVariant(VARIANTS, ATTRS, { [COLOR]: 2 })).toBeNull();
  });

  it('tells which values exist with the other choices', () => {
    const smallGrey = { [COLOR]: 1, [SIZE]: 10 };

    expect(isCombinable(VARIANTS, ATTRS, smallGrey, COLOR, 2)).toBe(false); // beige small is sold out
    expect(isCombinable(VARIANTS, ATTRS, { [COLOR]: 1, [SIZE]: 11 }, COLOR, 2)).toBe(true);
  });

  it('moves to an available combination when the chosen one does not exist', () => {
    const next = selectOption(VARIANTS, ATTRS, { [COLOR]: 1, [SIZE]: 10 }, COLOR, 2);

    expect(next).toEqual({ [COLOR]: 2, [SIZE]: 11 });
  });

  it('keeps the other choices when the combination exists', () => {
    expect(selectOption(VARIANTS, ATTRS, { [COLOR]: 1, [SIZE]: 10 }, SIZE, 11)).toEqual({
      [COLOR]: 1,
      [SIZE]: 11,
    });
  });
});

describe('price options and the shown price', () => {
  const GROUPS: PriceOptionGroup[] = [
    {
      attributeId: 7,
      code: 'handles',
      name: 'ידיות',
      options: [
        {
          id: 70,
          label: 'זהב',
          hexColor: null,
          swatchUrl: null,
          priceDelta: 150,
          isAvailable: true,
        },
        {
          id: 71,
          label: 'שחור',
          hexColor: null,
          swatchUrl: null,
          priceDelta: 0,
          isAvailable: true,
        },
        {
          id: 72,
          label: 'כסף',
          hexColor: null,
          swatchUrl: null,
          priceDelta: -10,
          isAvailable: false,
        },
      ],
    },
  ];

  it('chooses the available value with the lowest extra in every group', () => {
    expect(defaultPriceOptions(GROUPS)).toEqual({ 7: 71 });
  });

  it('adds the chosen option and add-ons to the variant price', () => {
    const addons = [{ id: 5, name: 'פינוי', priceDelta: 250 }];

    expect(unitPrice(VARIANTS[0], GROUPS, { 7: 70 }, addons, [5])).toBe(1400);
    expect(unitPrice(VARIANTS[0], GROUPS, { 7: 71 }, addons, [])).toBe(1000);
    expect(unitPrice(null, GROUPS, {}, addons, [])).toBeNull();
  });
});

describe('leadOptionsOf', () => {
  const handles: PriceOptionGroup[] = [
    {
      attributeId: 7,
      code: 'handles',
      name: 'ידיות',
      options: [
        { id: 70, label: 'זהב', hexColor: null, swatchUrl: null, priceDelta: 200, isAvailable: true },
      ],
    },
  ];
  const addons = [
    { id: 5, name: 'פינוי רהיט ישן', priceDelta: 250 },
    { id: 6, name: 'הרכבה', priceDelta: 100 },
  ];

  it('names every choice: variant values, price options and the add-ons together', () => {
    expect(leadOptionsOf(ATTRS, { [COLOR]: 2, [SIZE]: 11 }, handles, { 7: 70 }, addons, [5, 6])).toEqual({
      צבע: 'c2',
      מידה: 's11',
      ידיות: 'זהב',
      תוספות: 'פינוי רהיט ישן, הרכבה',
    });
  });

  it('leaves out what was not chosen', () => {
    expect(leadOptionsOf(ATTRS, { [COLOR]: 1 }, handles, {}, addons, [])).toEqual({ צבע: 'c1' });
  });

  it('keeps at most 10 choices, short enough for the server', () => {
    const many: VariantAttribute[] = Array.from({ length: 12 }, (_, i) => ({
      id: 100 + i,
      code: `a${i}`,
      name: `מאפיין ${i}`,
      options: [{ id: 1, label: 'x'.repeat(150), hexColor: null, swatchUrl: null, isAvailable: true }],
    }));
    const selection = Object.fromEntries(many.map((a) => [a.id, 1]));

    const result = leadOptionsOf(many, selection, [], {}, [], []);

    expect(Object.keys(result)).toHaveLength(10);
    expect(Object.values(result).every((v) => v.length <= 80)).toBe(true);
  });

  it('stops before the choices are too long for the server once quotes are encoded', () => {
    const quoted: VariantAttribute[] = Array.from({ length: 10 }, (_, i) => ({
      id: 200 + i,
      code: `q${i}`,
      name: `"מידה" ${i} `.padEnd(60, '"'),
      options: [{ id: 1, label: '"'.repeat(80), hexColor: null, swatchUrl: null, isAvailable: true }],
    }));
    const selection = Object.fromEntries(quoted.map((a) => [a.id, 1]));

    const result = leadOptionsOf(quoted, selection, [], {}, [], []);

    // As the server stores it: {"name":"value",...} with every " inside a text written as 6 characters.
    const inner = (t: string) => t.length + 5 * (t.split('"').length - 1);
    const entries = Object.entries(result);
    const stored = 2 + entries.reduce((sum, [k, v]) => sum + inner(k) + inner(v) + 6, 0) - 1;
    expect(entries.length).toBeGreaterThan(0);
    expect(entries.length).toBeLessThan(10);
    expect(stored).toBeLessThanOrEqual(2000);
  });

  it('never cuts a character in two', () => {
    const emoji: VariantAttribute[] = [
      {
        id: 300,
        code: 'e',
        name: 'צבע',
        options: [{ id: 1, label: 'א'.repeat(79) + '😀', hexColor: null, swatchUrl: null, isAvailable: true }],
      },
    ];

    expect(leadOptionsOf(emoji, { 300: 1 }, [], {}, [], [])['צבע']).toBe('א'.repeat(79) + '😀');
  });
});
