/** The kinds of lead the site sends (F10 question on a product, F11 quote request, F23 contact). */
export type LeadType = 'question' | 'quote' | 'contact';

/**
 * POST /api/leads. Name, phone and consent (a box that is never ticked in advance) are always required. A question
 * needs the product and the question; a quote needs the product and the city; a contact needs a message and no
 * product. options = the choices on the product page ("צבע": "אפור"), shown in the store's email.
 * turnstileToken = the token from the Cloudflare widget (F39), when it is switched on.
 */
export interface CreateLeadRequest {
  type: LeadType;
  productId: number | null;
  options: Record<string, string> | null;
  name: string;
  phone: string;
  email: string | null;
  message: string | null;
  city: string | null;
  desiredDimensions: string | null;
  consent: boolean;
  turnstileToken: string | null;
}
