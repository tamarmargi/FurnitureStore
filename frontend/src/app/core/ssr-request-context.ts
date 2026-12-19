/** What server.ts passes to the app for each server render (read with REQUEST_CONTEXT). */
export interface SsrRequestContext {
  /** The customer's address chain for X-Forwarded-For on API calls made during the render. */
  forwardedFor?: string;
}
