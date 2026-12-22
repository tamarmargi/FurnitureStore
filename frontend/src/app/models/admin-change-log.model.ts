/** A change in one field: before and after as shown (null = empty or not there). */
export interface ChangeLogChange {
  field: string;
  before: string | null;
  after: string | null;
}

/**
 * An entry in the admin change log (R7, D70): what was changed, on which item (its name at the time; may be missing on
 * old product entries), by whom and when. Product fields are English keys (as in the product's history tab); the
 * other kinds have Hebrew labels.
 */
export interface ChangeLogEntry {
  id: number;
  entityType: string;
  entityId: number;
  entityName: string | null;
  action: string;
  changedBy: string;
  changedAt: string;
  /** The item was deleted since (there is nowhere to link to). */
  itemDeleted: boolean;
  changes: ChangeLogChange[];
}

/** The list's filters: kind, part of the item's name, Israel dates (yyyy-MM-dd), page. */
export interface ChangeLogQuery {
  type?: string | null;
  q?: string | null;
  from?: string | null;
  to?: string | null;
  page?: number;
  pageSize?: number;
}
