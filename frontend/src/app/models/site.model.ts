/** GET /api/site: what every page shows (F28). Fields the owner has not filled yet arrive empty. */
export interface SiteInfo {
  storeName: string;
  address: string;
  phone: string;
  /** Free text in several lines (D35). */
  openingHours: string;
  showroomImages: string[];
  /** The store's email for customers (D71); empty until filled (missing from an older server). */
  email?: string;
  /** Active top-bar messages only, in display order. */
  topBar: TopBarMessage[];
  /** Content pages that have content, in footer order (D73); only these are linked. Missing from an older server. */
  pages?: ContentPageLink[];
}

/** A link to a content page that has content: its address and the title the owner set. */
export interface ContentPageLink {
  slug: string;
  title: string;
}

export interface TopBarMessage {
  text: string;
  linkUrl: string | null;
}

/** A home-page banner (GET /api/banners), as the owner set it in the admin (D35). */
export interface Banner {
  id: number;
  title: string | null;
  text: string | null;
  buttonText: string | null;
  /** https, or a path on the site (D35). */
  linkUrl: string | null;
  desktopImageUrl: string;
  mobileImageUrl: string;
}

/** A content page (GET /api/pages/{slug}): about, terms, privacy, shipping and returns, accessibility (D35). */
export interface ContentPage {
  slug: string;
  title: string;
  /** Already cleaned on the server: only allowed tags. */
  html: string;
  seoTitle: string | null;
  seoDescription: string | null;
  updatedAt: string;
}
