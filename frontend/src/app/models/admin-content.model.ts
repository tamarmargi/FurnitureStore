/** Store details in the admin area (T-46, D35). RowVersion is null until first saved. */
export interface StoreDetails {
  address: string;
  phone: string;
  /** Free text, several lines. */
  openingHours: string;
  showroomImages: string[];
  /** The store's email for customers (D71); missing from an older server. */
  email?: string;
  updatedAt: string | null;
  updatedBy: string | null;
  rowVersion: string | null;
}

export interface UpdateStoreDetailsRequest {
  address: string;
  phone: string;
  openingHours: string;
  showroomImages: string[];
  email: string;
  rowVersion: string | null;
}

/** A message in the top bar; a hidden one stays saved but is not shown. */
export interface TopBarMessage {
  text: string;
  linkUrl: string | null;
  isActive: boolean;
}

/** The top bar's messages, in order. */
export interface TopBar {
  messages: TopBarMessage[];
  updatedAt: string | null;
  updatedBy: string | null;
  rowVersion: string | null;
}

export interface UpdateTopBarRequest {
  messages: TopBarMessage[];
  rowVersion: string | null;
}

/** A home-page banner. StartsOn/EndsOn are Israel dates (yyyy-MM-dd), both days included; isLive = shown now. */
export interface AdminBanner {
  id: number;
  title: string | null;
  text: string | null;
  buttonText: string | null;
  linkUrl: string | null;
  desktopImageUrl: string;
  mobileImageUrl: string;
  startsOn: string | null;
  endsOn: string | null;
  sortOrder: number;
  isActive: boolean;
  isLive: boolean;
  updatedAt: string;
  rowVersion: string;
}

export interface SaveBannerRequest {
  title: string | null;
  text: string | null;
  buttonText: string | null;
  linkUrl: string | null;
  desktopImageUrl: string;
  mobileImageUrl: string;
  startsOn: string | null;
  endsOn: string | null;
  sortOrder: number;
  isActive: boolean;
  rowVersion: string | null;
}

/** A content page in the list; an empty one is not shown on the site. */
export interface AdminContentPageSummary {
  slug: string;
  title: string;
  isEmpty: boolean;
  updatedAt: string;
  updatedBy: string | null;
}

export interface AdminContentPage {
  slug: string;
  title: string;
  /** Already cleaned by the server (only the allowed tags). */
  html: string;
  seoTitle: string | null;
  seoDescription: string | null;
  updatedAt: string;
  updatedBy: string | null;
  rowVersion: string;
}

export interface UpdateContentPageRequest {
  title: string;
  html: string;
  seoTitle: string | null;
  seoDescription: string | null;
  rowVersion: string;
}
