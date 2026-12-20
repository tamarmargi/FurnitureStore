import { ProductLabel } from '../models/product.model';

/** Hebrew text for the card labels (F04), in the order of priority when a card shows only one. */
export const PRODUCT_LABELS: Record<ProductLabel, string> = {
  OutOfStock: 'אזל מהמלאי',
  Sale: 'מבצע',
  CustomMade: 'בייצור אישי',
  BestSeller: 'הכי נמכר',
  New: 'חדש',
};

const PRIORITY = Object.keys(PRODUCT_LABELS) as ProductLabel[];

/** מחזיר את התווית החשובה ביותר להצגה על הכרטיס, או null כשאין. */
export function mainLabel(labels: readonly ProductLabel[]): ProductLabel | null {
  return PRIORITY.find((label) => labels.includes(label)) ?? null;
}
