/** Question about a product, quote request or contact form (F10, F11, F23). */
export type LeadType = 'Question' | 'Quote' | 'Contact';

/** New, being handled, or closed (F31). */
export type LeadStatus = 'New' | 'InProgress' | 'Closed';

/** A lead in the admin list (T-24 admin, F31, D66). MessageStart = up to 120 characters of the message. */
export interface AdminLeadListItem {
  id: number;
  type: LeadType;
  status: LeadStatus;
  name: string;
  /** Empty when the customer left no phone (D71); the email is shown instead. */
  phone: string;
  email: string | null;
  productId: number | null;
  productName: string | null;
  city: string | null;
  messageStart: string | null;
  isSpam: boolean;
  hasNote: boolean;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
}

/** A status change; previousStatus is null when the lead arrived; changedBy = "website" or the admin's name. */
export interface AdminLeadHistory {
  previousStatus: LeadStatus | null;
  newStatus: LeadStatus;
  changedAt: string;
  changedBy: string;
}

/** A whole lead. productSlug is null when the product was deleted; options = what was picked on the product page. */
export interface AdminLead {
  id: number;
  type: LeadType;
  status: LeadStatus;
  name: string;
  phone: string;
  email: string | null;
  productId: number | null;
  productName: string | null;
  productSlug: string | null;
  options: Record<string, string>;
  message: string | null;
  city: string | null;
  desiredDimensions: string | null;
  consentAt: string;
  isSpam: boolean;
  internalNote: string | null;
  createdAt: string;
  updatedAt: string;
  history: AdminLeadHistory[];
  rowVersion: string;
}

export interface UpdateLeadRequest {
  status: LeadStatus;
  isSpam: boolean;
  internalNote: string | null;
  rowVersion: string;
}

/** The list's filters (the API's values). */
export interface AdminLeadQuery {
  status?: 'new' | 'inProgress' | 'closed' | null;
  type?: 'question' | 'quote' | 'contact' | null;
  /** false = only leads not suspected as spam (the dashboard's "new leads" count). */
  spam?: boolean | null;
  q?: string | null;
  page?: number;
  pageSize?: number;
}
