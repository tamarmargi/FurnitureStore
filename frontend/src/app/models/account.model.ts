import { CurrentUser } from './user.model';

/**
 * POST /api/account/login. rememberMe = a cookie for 14 days instead of until the browser closes (never ticked in
 * advance, D56). turnstileToken from the 4th wrong attempt for the same email (D43).
 */
export interface LoginRequest {
  email: string;
  password: string;
  rememberMe: boolean;
  turnstileToken: string | null;
}

/** Signed in, or (an admin) a code was sent by email and the second step is needed (D21). */
export interface LoginResponse {
  requiresTwoFactor: boolean;
  user: CurrentUser | null;
}

/** POST /api/account/register (F19): the phone is optional; Turnstile always (D43). */
export interface RegisterRequest {
  fullName: string;
  email: string;
  password: string;
  phone: string | null;
  turnstileToken: string | null;
}

/** POST /api/account/reset-password, with the user id and token from the emailed link (?uid=…&token=…). */
export interface ResetPasswordRequest {
  userId: number;
  token: string;
  newPassword: string;
}

export interface UpdateProfileRequest {
  fullName: string;
  phone: string | null;
}

export interface SaveAddressRequest {
  city: string;
  street: string;
  floor: string | null;
  hasElevator: boolean;
  notes: string | null;
}

/** The emailed confirmation link carries these in its fragment (#uid=…&email=…&token=…), so they never reach logs. */
export interface ConfirmEmailChangeRequest {
  userId: number;
  newEmail: string;
  token: string;
}

/** The server's password rule (AccountRules.ValidNewPassword): 8 to 100 characters with at least one digit. */
export const PASSWORD_MIN_LENGTH = 8;
export const PASSWORD_MAX_LENGTH = 100;
