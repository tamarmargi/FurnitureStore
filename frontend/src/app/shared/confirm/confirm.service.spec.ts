import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ConfirmHost } from './confirm-host';
import { ConfirmService } from './confirm.service';

/** A page with the confirm window on it, like the admin layout. */
@Component({ imports: [ConfirmHost], template: '<button id="opener">פעולה</button><app-confirm-host />' })
class Page {}

describe('ConfirmService', () => {
  const original = { showModal: HTMLDialogElement.prototype.showModal, close: HTMLDialogElement.prototype.close };

  beforeEach(() => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
      this.open = false;
    };
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original.showModal;
    HTMLDialogElement.prototype.close = original.close;
    vi.restoreAllMocks();
  });

  it("without a window on the page, the browser's confirm answers", async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    await expect(TestBed.inject(ConfirmService).ask('למחוק?')).resolves.toBe(true);
    expect(window.confirm).toHaveBeenCalledWith('למחוק?');
  });

  it('asks in the page: the question and the buttons, the focus on cancel, and the answer comes back', async () => {
    const confirm = vi.spyOn(window, 'confirm');
    const fixture = TestBed.createComponent(Page);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    el.querySelector<HTMLButtonElement>('#opener')!.focus();
    const service = TestBed.inject(ConfirmService);

    const answer = service.ask('להסיר את ההרשאה?', { confirmLabel: 'הסרה', danger: true });
    await fixture.whenStable();
    const dialog = el.querySelector('dialog')!;
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('להסיר את ההרשאה?');
    const [yes, cancel] = [...dialog.querySelectorAll('button')];
    expect((yes.textContent ?? '').trim()).toBe('הסרה');
    expect(yes.classList.contains('danger')).toBe(true);
    expect(document.activeElement).toBe(cancel);

    yes.click();
    await expect(answer).resolves.toBe(true);
    await fixture.whenStable();
    expect(dialog.open).toBe(false);
    expect(document.activeElement?.id).toBe('opener');
    expect(confirm).not.toHaveBeenCalled();
  });

  it('cancel, Escape, a close by the browser and a new question all answer no', async () => {
    const fixture = TestBed.createComponent(Page);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    const service = TestBed.inject(ConfirmService);

    const first = service.ask('ראשונה?');
    await fixture.whenStable();
    el.querySelector<HTMLButtonElement>('dialog .cancel')!.click();
    await expect(first).resolves.toBe(false);

    const second = service.ask('שנייה?');
    await fixture.whenStable();
    el.querySelector('dialog')!.dispatchEvent(new Event('cancel', { cancelable: true }));
    await expect(second).resolves.toBe(false);

    const closed = service.ask('נסגרה?');
    await fixture.whenStable();
    const dialog = el.querySelector('dialog')!;
    dialog.open = false;
    dialog.dispatchEvent(new Event('close'));
    await expect(closed).resolves.toBe(false);

    const third = service.ask('שלישית?');
    const fourth = service.ask('רביעית?');
    await expect(third).resolves.toBe(false);
    service.answer(true);
    await expect(fourth).resolves.toBe(true);
  });
});
