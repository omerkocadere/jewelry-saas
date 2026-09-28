import { DOCUMENT } from '@angular/common';
import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { Component, computed, DestroyRef, inject, input, output, signal } from '@angular/core';
import type { PairingTicket } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { injectT, LanguageManager, type SupportedLang } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { LanguageSelect } from '@shared/ui';
import { firstValueFrom } from 'rxjs';

/** How often the TV asks whether a phone has claimed its code. */
const POLL_MS = 4_000;

/**
 * How long a code is shown, counted on the TV's own clock from the moment it arrived rather than
 * against the server's `expiresAt`: a TV's clock is often minutes out, and a code judged against it
 * would expire early or never. A little under the server's ten minutes, so the TV moves on first.
 */
const SHOW_CODE_MS = 9.5 * 60_000;

/**
 * The unpaired TV: a code large enough to read across the shop, and the one sentence that says what to
 * do with it.
 *
 * <p>It asks every four seconds whether the code was claimed. A 404 — expired, or collected by
 * another tab — is answered with a fresh code, as is the code's own time running out; a network
 * failure is answered with nothing, since the next poll asks again.</p>
 */
@Component({
  selector: 'app-tv-pairing',
  imports: [LanguageSelect],
  templateUrl: './tv-pairing.html',
})
export class TvPairing {
  /** The connection's one-second tick, for the countdown. */
  readonly now = input.required<number>();
  readonly paired = output<void>();

  private readonly api = inject(PriceScreensService);
  private readonly language = inject(LanguageManager);
  protected readonly t = injectT();

  protected readonly address = `${inject(DOCUMENT).location.origin}/tv`;

  private readonly ticket = signal<PairingTicket | null>(null);
  private readonly shownAt = signal(0);

  /** "482913" → "482 913": six digits read as two groups of three from across a room. */
  protected readonly code = computed(() => {
    const code = this.ticket()?.code;
    return code ? `${code.slice(0, 3)} ${code.slice(3)}` : null;
  });

  protected readonly minutesLeft = computed(() =>
    Math.max(1, Math.ceil((this.shownAt() + SHOW_CODE_MS - this.now()) / 60_000)),
  );

  constructor() {
    void this.open();
    const poll = setInterval(() => void this.poll(), POLL_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(poll));
  }

  protected switchLanguage(lang: SupportedLang): void {
    this.language.setLanguage(lang);
  }

  private async open(): Promise<void> {
    try {
      const ticket = await firstValueFrom(this.api.openPriceScreenPairing(suppressErrors('all')));
      this.ticket.set(ticket);
      this.shownAt.set(Date.now());
    } catch {
      // Busy or unreachable: the next poll opens again.
      this.ticket.set(null);
    }
  }

  private async poll(): Promise<void> {
    const ticket = this.ticket();

    if (!ticket || Date.now() - this.shownAt() > SHOW_CODE_MS) {
      await this.open();
      return;
    }

    try {
      const status = await firstValueFrom(
        this.api.completePriceScreenPairing(
          { code: ticket.code, secret: ticket.secret },
          suppressErrors('all'),
        ),
      );
      if (status.paired) this.paired.emit();
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound)
        await this.open();
    }
  }
}
