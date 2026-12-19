import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** A thin bar at the very top while API calls are running. It appears only after a short delay, so fast calls do not flicker. */
@Component({
  selector: 'app-loading-bar',
  template: `<div
    class="bar"
    [class.on]="active()"
    role="progressbar"
    aria-label="טוען"
    [attr.aria-hidden]="!active()"
  ></div>`,
  styles: `
    .bar {
      position: fixed;
      inset-inline: 0;
      top: 0;
      z-index: 100;
      height: 3px;
      background: var(--au5);
      transform-origin: right;
      transform: scaleX(0);
      opacity: 0;
    }
    .bar.on {
      opacity: 1;
      transform: scaleX(0.8);
      transition:
        transform 2s ease-out 0.2s,
        opacity 0s 0.2s;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoadingBar {
  readonly active = input(false);
}
