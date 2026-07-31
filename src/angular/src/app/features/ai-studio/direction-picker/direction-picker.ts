import { Component, input, model } from '@angular/core';
import { DirectionDto } from '@core/api/api-client';
import { TooltipModule } from 'primeng/tooltip';

/**
 * The creative-direction GALLERY — the visual heart of the create page (design spec §3/§4): 8 loose
 * "worlds" (Clean Studio, Dark Luxury, …), not frozen scene tiles — the model reinterprets the chosen
 * direction fresh on every render, so this picker only fixes the WORLD, never a concrete look. Flat, tab-less
 * grid (unlike the retired 26-tile scene picker, 8 directions show whole with no shelving needed): a clean
 * cover photo with the name below it; the description rides in a tooltip (supplementary, not load-bearing —
 * the name + photo already say what the world is). No light chips, no category filter, no channel-recommended
 * bias — those axes don't exist in the new engine.
 *
 * The selected key is a two-way `model`; leaving it `undefined` is a first-class state, not a pending choice —
 * it means "auto" (the backend safe-picks a direction for the product), so this picker supports toggling a
 * tile back off instead of forcing the user through a separate "clear" affordance.
 */
@Component({
  selector: 'app-direction-picker',
  imports: [TooltipModule],
  templateUrl: './direction-picker.html',
})
export class DirectionPicker {
  readonly directions = input.required<DirectionDto[]>();
  readonly selectedKey = model<string | undefined>(undefined);

  protected select(direction: DirectionDto): void {
    this.selectedKey.set(this.selectedKey() === direction.key ? undefined : direction.key);
  }
}
