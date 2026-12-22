/**
 * An admin user (T-48, D42). hasPassword = false until they set one from the invite link; lockedOutUntil = after
 * wrong passwords; isCurrentUser = the admin who is signed in.
 */
export interface AdminUser {
  id: number;
  fullName: string;
  email: string;
  hasPassword: boolean;
  lockedOutUntil: string | null;
  isCurrentUser: boolean;
  createdAt: string;
}

export interface AddAdminUserRequest {
  fullName: string;
  email: string;
}
