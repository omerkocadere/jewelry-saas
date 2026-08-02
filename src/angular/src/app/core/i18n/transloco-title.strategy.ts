import { inject, Service } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';

/**
 * Custom Title Strategy that translates route titles using Transloco.
 *
 * Route title values are translation keys (e.g. 'login', 'home', 'products').
 * The strategy looks them up under the 'routes.*' namespace.
 * Falls back to the raw key if no translation is found.
 *
 * NOTE: We use TranslocoService directly here (not injectT()) because
 * TitleStrategy.updateTitle() is called imperatively by the Router —
 * not during template evaluation of a reactive context. injectT() would
 * add a signal dependency that has no consumer context here.
 *
 * Registration: { provide: TitleStrategy, useClass: TranslocoTitleStrategy }
 */
@Service({ autoProvided: false })
export class TranslocoTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly transloco = inject(TranslocoService);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const titleKey = this.buildTitle(snapshot);
    if (titleKey) {
      const translationKey = `routes.${titleKey}`;
      const translated = this.transloco.translate(translationKey);
      // If translation not found, Transloco returns the key itself — still readable
      this.title.setTitle(`${translated} | KuyumSmart`);
    } else {
      this.title.setTitle('KuyumSmart');
    }
  }
}
