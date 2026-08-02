import { Component, computed, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { injectT } from '@core/i18n';
import { THEME_ICONS, ThemeManager, ThemePreference } from '@core/theme';
import { SelectButton } from 'primeng/selectbutton';
import { Tooltip } from 'primeng/tooltip';

/** One segment of the switch. `label` doubles as the screen-reader name and the tooltip. */
interface ThemeOption {
  readonly value: ThemePreference;
  readonly icon: string;
  readonly label: string;
}

const PREFERENCES: readonly ThemePreference[] = ['light', 'dark', 'system'];

/**
 * Segmented light/dark/system switch, currently rendered in the user avatar menu's `#start` slot.
 *
 * All three options stay on screen rather than cycling through one button: cycling hides which
 * choices exist and makes "follow the OS" a guessing game. {@link ThemeManager.cycle} is kept for
 * the kiosk, which has no room for three controls in its top bar.
 */
@Component({
  selector: 'app-theme-switcher',
  imports: [FormsModule, SelectButton, Tooltip],
  templateUrl: './theme-switcher.html',
})
export class ThemeSwitcher {
  protected readonly theme = inject(ThemeManager);
  protected readonly t = injectT();

  /** Rebuilt on language change — `t()` is reactive, so the labels follow the active locale. */
  protected readonly options = computed<ThemeOption[]>(() =>
    PREFERENCES.map((value) => ({
      value,
      icon: THEME_ICONS[value],
      label: this.t(`theme.${value}`),
    })),
  );
}
