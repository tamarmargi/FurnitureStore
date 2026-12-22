/** Percent off, or a fixed amount in shekels (D41). */
export type CouponType = 'Percent' | 'FixedAmount';

/** Active, off, not started yet, past its last day, or used up to its limit. */
export type CouponState = 'Active' | 'Inactive' | 'Scheduled' | 'Expired' | 'Exhausted';

/**
 * A coupon in the admin area (T-47, F32, D41). ValidFrom/ValidTo are Israel dates (yyyy-MM-dd), the last day included.
 * UsedCount = orders created with it and not cancelled before payment; OrderCount = every order that used it (then it
 * cannot be deleted, only switched off).
 */
export interface AdminCoupon {
  id: number;
  code: string;
  type: CouponType;
  value: number;
  minOrderAmount: number | null;
  categoryId: number | null;
  categoryName: string | null;
  validFrom: string | null;
  validTo: string | null;
  usageLimit: number | null;
  usedCount: number;
  isActive: boolean;
  state: CouponState;
  orderCount: number;
  updatedAt: string;
  rowVersion: string;
}

export interface SaveCouponRequest {
  code: string;
  type: CouponType;
  value: number | null;
  minOrderAmount: number | null;
  categoryId: number | null;
  validFrom: string | null;
  validTo: string | null;
  usageLimit: number | null;
  isActive: boolean;
  rowVersion: string | null;
}

/** The list's filters: the start of the code, and usable now or not. */
export interface AdminCouponQuery {
  q?: string | null;
  state?: 'active' | 'inactive' | null;
  page?: number;
  pageSize?: number;
}
