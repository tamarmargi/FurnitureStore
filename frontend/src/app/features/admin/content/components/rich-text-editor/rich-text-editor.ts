import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  output,
  Renderer2,
  SecurityContext,
  signal,
  viewChild,
} from '@angular/core';
import { DomSanitizer } from '@angular/platform-browser';
import { isSafeUrl } from '../../../admin-forms';

/** A toolbar button: a formatting command, a block type to turn the current paragraph into, or a link action. */
export interface EditorTool {
  label: string;
  /** What the button shows (a letter or a sign). */
  face: string;
  command: string;
  value?: string;
  /** Bold, italic and underline are on or off for the selection (aria-pressed). */
  toggle?: boolean;
}

/** The tools, matching what the server keeps (D35): headings, paragraph, bold/italic/underline, lists, quote, links. */
export const EDITOR_TOOLS: readonly EditorTool[] = [
  { label: 'כותרת', face: 'כ', command: 'formatBlock', value: 'h2' },
  { label: 'כותרת משנה', face: 'כ2', command: 'formatBlock', value: 'h3' },
  { label: 'פסקה רגילה', face: '¶', command: 'formatBlock', value: 'p' },
  { label: 'מודגש (Ctrl+B)', face: 'B', command: 'bold', toggle: true },
  { label: 'נטוי (Ctrl+I)', face: 'I', command: 'italic', toggle: true },
  { label: 'קו תחתון (Ctrl+U)', face: 'U', command: 'underline', toggle: true },
  { label: 'רשימה', face: '•', command: 'insertUnorderedList' },
  { label: 'רשימה ממוספרת', face: '1.', command: 'insertOrderedList' },
  { label: 'ציטוט', face: '❝', command: 'formatBlock', value: 'blockquote' },
  { label: 'קישור', face: '🔗', command: 'link' },
  { label: 'הסרת קישור', face: '🔗✕', command: 'unlink' },
];

/** קישור שהשרת משאיר: https, נתיב באתר, mailto או tel. */
export function isEditorLink(url: string): boolean {
  return isSafeUrl(url) || /^(mailto|tel):[^\s\\]+$/i.test(url);
}

/**
 * A simple rich-text editor for the content pages (T-46 client, D35, D64): a toolbar (headings, paragraph, bold,
 * italic, underline, lists, quote, link) over an editable area, so the owner never sees HTML. The toolbar is one Tab
 * stop, moved through with the arrow keys (left = next in RTL), Home and End. Pasting keeps the text only (no fonts or
 * colours from Word or other sites). The area is filled from `html` when it changes from outside (loading a page), not
 * while she types, so the cursor stays put; that HTML goes through Angular's sanitizer first (the server cleans it on
 * save, but a page could reach the database another way), and the server cleans it again on save.
 */
@Component({
  selector: 'app-rich-text-editor',
  templateUrl: './rich-text-editor.html',
  styleUrl: './rich-text-editor.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RichTextEditor {
  private readonly document = inject(DOCUMENT);
  private readonly renderer = inject(Renderer2);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly destroyRef = inject(DestroyRef);
  readonly html = input('');
  readonly label = input('תוכן העמוד');
  readonly disabled = input(false);
  readonly htmlChange = output<string>();
  protected readonly tools = EDITOR_TOOLS;
  /** The toolbar button that takes the Tab stop. */
  protected readonly active = signal(0);
  /** The bold/italic/underline commands on for the current selection. */
  protected readonly pressed = signal<ReadonlySet<string>>(new Set());
  private readonly area = viewChild.required<ElementRef<HTMLElement>>('area');
  private readonly toolbar = viewChild.required<ElementRef<HTMLElement>>('toolbar');

  /** ממלא את האזור מבחוץ (טעינת עמוד) אחרי ניקוי, ומבקש פסקאות <p> במקום <div> ב-Enter. */
  constructor() {
    effect(() => {
      const html = this.html();
      const area = this.area().nativeElement;
      if (html !== area.innerHTML) {
        this.renderer.setProperty(area, 'innerHTML', this.sanitizer.sanitize(SecurityContext.HTML, html) ?? '');
      }
    });
    afterNextRender(() => {
      this.exec('defaultParagraphSeparator', 'p');
      const onSelection = () => this.updatePressed();
      this.document.addEventListener('selectionchange', onSelection);
      this.destroyRef.onDestroy(() => this.document.removeEventListener('selectionchange', onSelection));
    });
  }

  /** מפעיל כלי מהסרגל על הבחירה. */
  protected apply(tool: EditorTool, index: number): void {
    this.active.set(index);
    if (tool.command === 'link') this.addLink();
    else if (tool.command === 'unlink') this.exec('unlink');
    // formatBlock wants the tag in angle brackets in some browsers.
    else this.exec(tool.command, tool.value ? `<${tool.value}>` : undefined);
  }

  /** ניווט בסרגל במקלדת: חץ שמאלה = הבא (מימין לשמאל), חץ ימינה = הקודם, Home/End = הראשון/האחרון. */
  protected onToolbarKey(event: KeyboardEvent): void {
    const last = this.tools.length - 1;
    const now = this.active();
    const next =
      event.key === 'ArrowLeft' ? (now === last ? 0 : now + 1)
      : event.key === 'ArrowRight' ? (now === 0 ? last : now - 1)
      : event.key === 'Home' ? 0
      : event.key === 'End' ? last
      : null;
    if (next === null) return;
    event.preventDefault();
    this.active.set(next);
    this.toolbar().nativeElement.querySelectorAll<HTMLButtonElement>('button')[next]?.focus();
  }

  /** האם כלי מסוג הפעלה/כיבוי פעיל על הבחירה (ל-aria-pressed); null לכלים אחרים. */
  protected isPressed(tool: EditorTool): boolean | null {
    return tool.toggle ? this.pressed().has(tool.command) : null;
  }

  /** שולח את ה-HTML אחרי כל שינוי באזור. */
  protected onInput(): void {
    this.htmlChange.emit(this.area().nativeElement.innerHTML);
  }

  /** הדבקה כטקסט בלבד. */
  protected onPaste(event: ClipboardEvent): void {
    const text = event.clipboardData?.getData('text/plain');
    if (text === undefined) return;
    event.preventDefault();
    this.exec('insertText', text);
  }

  /** מוסיף קישור לטקסט שנבחר, אחרי שאלה על הכתובת; כתובת לא מותרת לא נכנסת. */
  private addLink(): void {
    const window = this.document.defaultView;
    const url = window?.prompt('כתובת הקישור (https://…, /עמוד באתר, mailto: או tel:)')?.trim();
    if (!url) return;
    if (!isEditorLink(url)) {
      window?.alert('הקישור חייב להתחיל ב-https://, ב-/, ב-mailto: או ב-tel:.');
      return;
    }
    this.exec('createLink', url);
  }

  /** בודק אילו מהכלים מודגש/נטוי/קו תחתון פעילים, כשהבחירה בתוך האזור. */
  private updatePressed(): void {
    const area = this.area().nativeElement;
    const selection = this.document.getSelection();
    const doc = this.document as Document & { queryCommandState?: (c: string) => boolean };
    if (!selection?.anchorNode || !area.contains(selection.anchorNode) || typeof doc.queryCommandState !== 'function') return;
    this.pressed.set(new Set(this.tools.filter((t) => t.toggle && doc.queryCommandState!(t.command)).map((t) => t.command)));
  }

  /** מריץ פקודת עריכה על האזור (ושולח את התוצאה); בלי תמיכה בדפדפן — לא עושה כלום. */
  private exec(command: string, value?: string): void {
    if (this.disabled()) return;
    const doc = this.document as Document & { execCommand?: (c: string, ui: boolean, v?: string) => boolean };
    if (typeof doc.execCommand !== 'function') return;
    if (command === 'defaultParagraphSeparator') {
      doc.execCommand(command, false, value);
      return;
    }
    this.area().nativeElement.focus();
    doc.execCommand(command, false, value);
    this.onInput();
    this.updatePressed();
  }
}
