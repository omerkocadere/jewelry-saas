import { booleanAttribute, Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { Trash } from '@primeicons/angular/trash';
import { Tooltip } from 'primeng/tooltip';

/**
 * A person's name, with a marker when the account behind it has been deleted.
 *
 * Users are soft-deleted, and every audit column, participant tag and seller row that named them
 * resolved the name through a query the soft-delete filter applied to — so deleting one member of
 * staff turned their whole history into a column of dashes. The backend now reports the name plus an
 * `isDeleted` flag; this renders both.
 *
 * **`deleted` and "no name" are different states.** An id that resolves to nothing — hard-deleted,
 * another tenant — arrives as a null name with `deleted` false and renders {@link fallback}, because
 * a trash icon with nothing beside it says less than nothing. The same reason the icon is suppressed
 * when `deleted` is true but the name is blank.
 */
@Component({
  selector: 'app-user-name',
  imports: [Tooltip, Trash],
  templateUrl: './user-name.html',
})
export class UserName {
  protected readonly t = injectT();

  readonly name = input<string | null | undefined>();

  /** The account has been deleted. Ignored when there is no name to mark. */
  readonly deleted = input(false, { transform: booleanAttribute });

  /** Shown in place of a missing name. Pass `''` where the caller already handles the empty case. */
  readonly fallback = input('—');

  protected readonly text = computed(() => this.name()?.trim() || null);
}
