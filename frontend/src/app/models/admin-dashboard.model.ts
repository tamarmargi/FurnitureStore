/** GET /api/admin/dashboard (F29, D32): the numbers on the admin dashboard, cached on the server for up to a minute. */
export interface DashboardStats {
  /** Orders whose payment was confirmed today (Israel time). */
  paidToday: number;
  /** Net revenue this Israel calendar month: paid minus refunds recorded this month. */
  monthRevenue: number;
  /** Paid, in production or ready for delivery: everything not yet scheduled. */
  awaitingScheduling: number;
  deliveriesToday: number;
  /** Leads not yet handled, without the ones marked as spam. */
  newLeads: number;
  paymentsNeedingAttention: number;
  outOfStockProducts: number;
  /** When the server calculated these numbers (UTC). */
  calculatedAt: string;
}
