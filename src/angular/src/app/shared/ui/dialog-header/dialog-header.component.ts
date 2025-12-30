import { Component, input, computed } from '@angular/core';

@Component({
  selector: 'app-dialog-header',
  standalone: true,
  imports: [],
  templateUrl: './dialog-header.component.html',
})
export class DialogHeaderComponent {
  // Required
  title = input.required<string>();

  // Optional - Auto icon logic
  editMode = input<boolean>(false);
  icon = input<string>(); // Override için

  // Optional - Subtitle for extra context
  subtitle = input<string>();

  // Optional - Icon styling
  iconClass = input<string>('text-primary-500');

  // Computed: Auto icon based on editMode, overridable
  readonly finalIcon = computed(() => this.icon() || (this.editMode() ? 'pi-pencil' : 'pi-plus'));
}
