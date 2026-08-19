import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, contentChild, input, TemplateRef } from '@angular/core';

const ROW_BASE = 'flex flex-col items-start justify-between gap-3';
const ACTIONS_BASE = 'flex flex-wrap gap-2 w-full mt-2';

@Component({
  selector: 'app-page-header',
  imports: [NgTemplateOutlet],
  templateUrl: './page-header.html',
})
export class PageHeader {
  readonly title = input.required<string>();
  readonly subtitle = input<string>();
  readonly actionsTemplate = contentChild<TemplateRef<unknown>>('actions');

  /**
   * Viewport at which the title and the actions stop sharing a row. `sm` (default) suits one or two
   * short actions. Pass `lg` when the action row is long enough that sharing a 640px row would squeeze
   * it — the actions then take their own full-width row until 1024px instead of being crushed.
   */
  readonly stackUntil = input<'sm' | 'lg'>('sm');

  /**
   * Only the responsive half varies, and every prefixed class name is written out whole: Tailwind scans
   * source text, so one assembled from a breakpoint variable (`${bp}:flex-row`) is never generated and
   * silently does nothing. The unprefixed half is shared, so the two variants cannot drift apart.
   */
  protected readonly rowClass = computed(
    () =>
      `${ROW_BASE} ${this.stackUntil() === 'lg' ? 'lg:flex-row lg:items-center' : 'sm:flex-row sm:items-center'}`,
  );

  protected readonly actionsClass = computed(
    () =>
      `${ACTIONS_BASE} ${this.stackUntil() === 'lg' ? 'lg:w-auto lg:mt-0' : 'sm:w-auto sm:mt-0'}`,
  );
}
