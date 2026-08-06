import { Component, computed, input } from '@angular/core';

/** Left-aligned header for form dialogs. `AlertDialog` is the centred one, for the global alerts. */
@Component({
  selector: 'app-dialog-header',
  templateUrl: './dialog-header.html',
})
export class DialogHeader {
  readonly title = input.required<string>();
  readonly subtitle = input<string>();

  /** Picks the icon when none is given: a pencil for edit, a plus for create. */
  readonly editMode = input(false);

  /** Overrides what `editMode` would pick. */
  readonly icon = input<string>();

  protected readonly finalIcon = computed(
    () => this.icon() ?? (this.editMode() ? 'pi-pencil' : 'pi-plus'),
  );
}
