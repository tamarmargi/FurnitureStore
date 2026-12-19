/** GET /api/account/me. */
export interface CurrentUser {
  id: number;
  fullName: string;
  email: string;
  phone: string | null;
  isAdmin: boolean;
}
