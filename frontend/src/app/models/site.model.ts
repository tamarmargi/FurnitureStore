/** GET /api/site: what every page shows (F28). Fields the owner has not filled yet arrive empty. */
export interface SiteInfo {
  storeName: string;
  address: string;
  phone: string;
  /** Free text in several lines (D35). */
  openingHours: string;
  showroomImages: string[];
  /** Active top-bar messages only, in display order. */
  topBar: TopBarMessage[];
}

export interface TopBarMessage {
  text: string;
  linkUrl: string | null;
}
