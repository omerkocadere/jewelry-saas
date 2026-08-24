import { Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';

/**
 * "We could not load this, here is how to try again."
 *
 * <p>Twenty-eight screens each wrote their own `&lt;p-message severity="error"&gt;` and stopped there,
 * so a failed load left the jeweler with a red sentence and a page they had to reload by hand. The
 * failure is nearly always transient — a tunnel blip, a cold backend — and the fix is one tap, which
 * is why the retry is part of the shape rather than an option on it.</p>
 *
 * <p><b>{@link retry} is required, not optional.</b> A caller with nothing to retry does not have a
 * load error; it has a message, and `&lt;p-message&gt;` already draws those. Making the way out part
 * of the contract is what stops this from drifting back into a red sentence.</p>
 */
@Component({
  selector: 'app-load-error',
  imports: [Message, ButtonDirective],
  template: `
    <p-message severity="error" class="w-full">
      <!-- Wraps rather than truncates: the sentence names what failed, and on a 375px screen the
           button drops to its own line instead of squeezing the message out of view. -->
      <div class="flex w-full flex-wrap items-center justify-between gap-x-4 gap-y-2">
        <span>{{ message() }}</span>

        <button
          pButton
          type="button"
          size="small"
          severity="danger"
          [text]="true"
          (click)="retry.emit()"
        >
          <i class="pi pi-refresh" aria-hidden="true"></i>
          {{ t('common.retry') }}
        </button>
      </div>
    </p-message>
  `,
})
export class LoadError {
  /** What failed, in the caller's words — "Kasalar yüklenemedi", not "Bir hata oluştu". */
  readonly message = input.required<string>();

  /** Reload whatever the screen just failed to fetch. */
  readonly retry = output<void>();

  protected readonly t = injectT();
}
