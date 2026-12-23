import { ChangeDetectionStrategy, Component, ElementRef, inject, Injector, signal } from '@angular/core';
import { ToastService } from '../../../../../core/toast/toast.service';
import { TopBar, TopBarMessage } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { moveItem } from '../../../../../shared/move-item';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { formatDateTime } from '../../../orders/order-labels';
import { conflictCurrent, DraftForm, errorMessage, focusMoved, isSafeUrl, orNull } from '../../../admin-forms';

/** The most messages the server keeps, and the longest message. */
export const MAX_TOP_BAR_MESSAGES = 10;
export const MAX_TOP_BAR_TEXT = 150;

/** A message in the form (the link as typed, empty = no link). */
export interface MessageDraft {
  text: string;
  linkUrl: string;
  isActive: boolean;
}

/** הטופס מתוך ההודעות כפי שהשרת החזיר. */
export function toMessageDrafts(bar: TopBar): MessageDraft[] {
  return bar.messages.map((m) => ({ text: m.text, linkUrl: m.linkUrl ?? '', isActive: m.isActive }));
}

/** ההודעות לשמירה: טקסט וקישור בלי רווחים מסביב, וקישור ריק = בלי קישור. */
export function toMessages(drafts: readonly MessageDraft[]): TopBarMessage[] {
  return drafts.map((m) => ({ text: m.text.trim(), linkUrl: orNull(m.linkUrl), isActive: m.isActive }));
}

/** בדיקות לפני שליחה: טקסט לכל הודעה וקישור תקין. מחזיר את הבעיה הראשונה, או null. */
export function checkMessages(drafts: readonly MessageDraft[]): string | null {
  for (const [i, m] of drafts.entries()) {
    if (!m.text.trim()) return `חסר טקסט בהודעה ${i + 1}.`;
    const link = m.linkUrl.trim();
    if (link && !isSafeUrl(link)) return `הקישור בהודעה ${i + 1} חייב להתחיל ב-https:// או ב-/.`;
  }
  return null;
}

/**
 * The top bar, /admin/content/top-bar (T-46 client, F28, D35, D64): the short messages that rotate above the site's
 * header, in order (arrows), each with an optional link and hidden or shown. All messages are saved together; no
 * messages (or none shown) = no bar. A 409 keeps her changes on screen and offers loading the current version.
 */
@Component({
  selector: 'app-top-bar-tab',
  templateUrl: './top-bar-tab.html',
  styleUrls: ['../../content-forms.scss', './top-bar-tab.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TopBarTab implements HasUnsavedChanges {
  private readonly api = inject(AdminContentApiService);
  private readonly toast = inject(ToastService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly formatDateTime = formatDateTime;
  protected readonly max = MAX_TOP_BAR_MESSAGES;
  protected readonly maxText = MAX_TOP_BAR_TEXT;

  protected readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly saved = signal<TopBar | null>(null);
  protected readonly form = new DraftForm<{ messages: MessageDraft[] }>({ messages: [] });
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly conflict = signal<TopBar | null>(null);

  /** טוען את ההודעות. */
  constructor() {
    this.load();
  }

  /** טוען (או טוען שוב אחרי כישלון). */
  protected load(): void {
    this.status.set('loading');
    this.api.getTopBar().subscribe({
      next: (bar) => {
        this.adopt(bar);
        this.status.set('ready');
      },
      error: () => this.status.set('error'),
    });
  }

  /** האם אפשר לצאת (Guard היציאה). */
  canLeave(): Promise<boolean> {
    return this.form.canLeave();
  }

  /** משנה הודעה אחת. */
  protected setMessage(index: number, changes: Partial<MessageDraft>): void {
    this.form.patch({ messages: this.form.draft().messages.map((m, i) => (i === index ? { ...m, ...changes } : m)) });
  }

  /** מוסיף הודעה ריקה בסוף. */
  protected add(): void {
    if (this.form.draft().messages.length >= MAX_TOP_BAR_MESSAGES) return;
    this.form.patch({ messages: [...this.form.draft().messages, { text: '', linkUrl: '', isActive: true }] });
  }

  /** מסיר הודעה (היא יורדת מהאתר רק בשמירה). */
  protected remove(index: number): void {
    this.form.patch({ messages: this.form.draft().messages.filter((_, i) => i !== index) });
  }

  /** מזיז הודעה מקום אחד למעלה או למטה, והפוקוס עובר איתה. */
  protected move(index: number, by: -1 | 1): void {
    this.form.patch({ messages: moveItem(this.form.draft().messages, index, index + by) });
    focusMoved(this.host.nativeElement, this.injector, index + by, by);
  }

  /** בודק ושומר את כל ההודעות; בהתנגשות השינויים נשארים במסך. */
  protected save(): void {
    const messages = this.form.draft().messages;
    const problem = checkMessages(messages);
    if (problem) {
      this.error.set(problem);
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.api.updateTopBar({ messages: toMessages(messages), rowVersion: this.saved()?.rowVersion ?? null }).subscribe({
      next: (bar) => {
        this.saving.set(false);
        this.adopt(bar);
        this.toast.show('הפס העליון נשמר.');
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = conflictCurrent<TopBar>(e);
        if (current) this.conflict.set(current);
        else this.error.set(errorMessage(e, 'השמירה נכשלה.'));
      },
    });
  }

  /** טוען את הגרסה העדכנית אחרי התנגשות (השינויים שלא נשמרו נמחקים). */
  protected loadCurrent(): void {
    const current = this.conflict();
    if (current) this.adopt(current);
  }

  /** מכניס את ההודעות מהשרת לטופס. */
  private adopt(bar: TopBar): void {
    this.saved.set(bar);
    this.form.reset({ messages: toMessageDrafts(bar) });
    this.conflict.set(null);
  }
}
