import { ComponentFixture, TestBed } from '@angular/core/testing';
import { isEditorLink, RichTextEditor } from './rich-text-editor';

describe('isEditorLink', () => {
  it('allows the links the server keeps', () => {
    expect(isEditorLink('https://example.com')).toBe(true);
    expect(isEditorLink('/page/terms')).toBe(true);
    expect(isEditorLink('mailto:shop@example.com')).toBe(true);
    expect(isEditorLink('tel:031234567')).toBe(true);
    expect(isEditorLink('javascript:alert(1)')).toBe(false);
    expect(isEditorLink('//evil.example.com')).toBe(false);
  });
});

describe('RichTextEditor', () => {
  let fixture: ComponentFixture<RichTextEditor>;
  let commands: [string, string | undefined][];
  let emitted: string[];
  const host = () => fixture.nativeElement as HTMLElement;
  const area = () => host().querySelector<HTMLElement>('[role="textbox"]')!;
  const tool = (label: string) => host().querySelector<HTMLButtonElement>(`[aria-label^="${label}"]`)!;
  const doc = document as Document & { execCommand?: unknown };
  const original = doc.execCommand;

  beforeEach(async () => {
    commands = [];
    emitted = [];
    doc.execCommand = (command: string, _ui: boolean, value?: string) => {
      commands.push([command, value]);
      return true;
    };
    fixture = TestBed.createComponent(RichTextEditor);
    fixture.componentRef.setInput('html', '<p>שלום</p>');
    fixture.componentInstance.htmlChange.subscribe((h) => emitted.push(h));
    await fixture.whenStable();
  });

  afterEach(() => {
    doc.execCommand = original;
    vi.restoreAllMocks();
  });

  it('fills the area from outside and keeps her typing in place when the same text comes back', async () => {
    expect(area().innerHTML).toBe('<p>שלום</p>');
    area().innerHTML = '<p>שלום עולם</p>';
    const typed = area().firstChild;
    area().dispatchEvent(new Event('input'));
    fixture.componentRef.setInput('html', '<p>שלום עולם</p>');
    await fixture.whenStable();
    expect(emitted).toEqual(['<p>שלום עולם</p>']);
    // Not rewritten: the same node is still there (the cursor would be lost otherwise).
    expect(area().firstChild).toBe(typed);

    fixture.componentRef.setInput('html', '<h2>חדש</h2>');
    await fixture.whenStable();
    expect(area().innerHTML).toBe('<h2>חדש</h2>');
  });

  it('cleans HTML from outside before showing it', async () => {
    fixture.componentRef.setInput('html', '<p>א</p><img src="x" onerror="alert(1)"><a href="javascript:alert(1)">ב</a>');
    await fixture.whenStable();

    expect(area().innerHTML).not.toContain('onerror');
    expect(area().innerHTML).not.toContain('href="javascript:');
    expect(area().innerHTML).toContain('<p>א</p>');
  });

  it('runs the toolbar commands and asks for paragraphs on Enter', () => {
    tool('כותרת').click();
    tool('מודגש').click();

    expect(commands).toContainEqual(['defaultParagraphSeparator', 'p']);
    expect(commands).toContainEqual(['formatBlock', '<h2>']);
    expect(commands).toContainEqual(['bold', undefined]);
    expect(tool('מודגש').getAttribute('aria-pressed')).toBe('false');
    expect(tool('כותרת').hasAttribute('aria-pressed')).toBe(false);
  });

  it('is one Tab stop, moved through with the arrows (left = next), Home and End', async () => {
    const toolbar = host().querySelector<HTMLElement>('[role="toolbar"]')!;
    const tabbable = () => [...toolbar.querySelectorAll('button')].filter((b) => b.tabIndex === 0).map((b) => b.getAttribute('aria-label'));
    expect(tabbable()).toEqual(['כותרת']);

    toolbar.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft' }));
    await fixture.whenStable();
    expect(tabbable()).toEqual(['כותרת משנה']);
    expect(document.activeElement?.getAttribute('aria-label')).toBe('כותרת משנה');

    toolbar.dispatchEvent(new KeyboardEvent('keydown', { key: 'End' }));
    await fixture.whenStable();
    expect(tabbable()).toEqual(['הסרת קישור']);
    toolbar.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft' }));
    await fixture.whenStable();
    expect(tabbable()).toEqual(['כותרת']);
    toolbar.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    await fixture.whenStable();
    expect(tabbable()).toEqual(['הסרת קישור']);
  });

  it('adds only a safe link', () => {
    const prompt = vi.spyOn(window, 'prompt').mockReturnValueOnce('javascript:alert(1)').mockReturnValueOnce('/page/terms');
    vi.spyOn(window, 'alert').mockImplementation(() => {});
    tool('קישור').click();
    tool('קישור').click();

    expect(prompt).toHaveBeenCalledTimes(2);
    expect(commands.filter((c) => c[0] === 'createLink')).toEqual([['createLink', '/page/terms']]);
  });

  it('pastes plain text only', () => {
    const event = new Event('paste', { cancelable: true }) as ClipboardEvent;
    Object.defineProperty(event, 'clipboardData', { value: { getData: () => 'טקסט מ-Word' } });
    area().dispatchEvent(event);

    expect(event.defaultPrevented).toBe(true);
    expect(commands).toContainEqual(['insertText', 'טקסט מ-Word']);
  });
});
