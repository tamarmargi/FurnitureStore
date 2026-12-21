import { AdminProduct, ProductFormAttribute } from '../../../../models/admin-product-edit.model';

/** מוצר בטופס לבדיקה: טיוטה עם וריאציה אחת. */
export function adminProduct(overrides: Partial<AdminProduct> = {}): AdminProduct {
  return {
    id: 5,
    name: 'ספה פראג',
    sku: 'SF-1',
    slug: 'sofa-prague',
    shortLine: null,
    description: null,
    careInstructions: null,
    brandId: 2,
    categoryIds: [10],
    primaryCategoryId: 10,
    saleType: 'Purchase',
    status: 'Draft',
    labels: [],
    warrantyYears: null,
    leadTimeMinDays: null,
    leadTimeMaxDays: null,
    width: null,
    depth: null,
    height: null,
    deliveryFee: 150,
    videoUrl: null,
    seoTitle: null,
    seoDescription: null,
    variants: [
      {
        id: 50,
        sku: 'SF-1',
        price: 3000,
        salePrice: null,
        stock: 4,
        isAvailable: true,
        leadTimeMinDays: null,
        leadTimeMaxDays: null,
        options: [],
        rowVersion: 'v1',
      },
    ],
    priceOptions: [],
    addons: [],
    attributes: [],
    images: [],
    related: [],
    sitePath: '/product/sofa-prague',
    createdAt: '2026-12-01T10:00:00Z',
    updatedAt: '2026-12-20T10:00:00Z',
    updatedBy: 'admin@b.co',
    rowVersion: 'p1',
    ...overrides,
  };
}

/** שדה בטופס לבדיקה. */
export function formField(
  attributeId: number,
  usage: ProductFormAttribute['usage'],
  dataType: ProductFormAttribute['dataType'] = 'Option',
  options: { id: number; label: string; isActive?: boolean }[] = [],
  overrides: Partial<ProductFormAttribute> = {},
): ProductFormAttribute {
  return {
    attributeId,
    code: `a${attributeId}`,
    name: `מאפיין ${attributeId}`,
    dataType,
    unit: null,
    isActive: true,
    isRequired: false,
    isFilter: false,
    usage,
    showInSpecs: true,
    fromCategoryId: 10,
    fromCategoryName: 'סלון',
    options: options.map((o) => ({ id: o.id, label: o.label, hexColor: null, swatchUrl: null, isActive: o.isActive ?? true })),
    ...overrides,
  };
}
