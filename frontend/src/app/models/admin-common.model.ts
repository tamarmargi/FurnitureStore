/** A page of a list (PagedResult on the server). */
export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
  hasMore: boolean;
}

/** The answer to a bulk action: a result per item (R8, partial success). */
export interface BulkUpdateResult {
  updated: number;
  failed: number;
  results: BulkItemResult[];
}

export interface BulkItemResult {
  id: number;
  result: string;
  rowVersion: string | null;
  currentStatus: string | null;
  error: string | null;
}
