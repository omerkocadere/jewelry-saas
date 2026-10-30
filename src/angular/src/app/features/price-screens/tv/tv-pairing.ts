import { DOCUMENT } from '@angular/common';
import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { Component, computed, DestroyRef, inject, input, output, signal } from '@angular/core';
import type { PairingTicket } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { injectT, LanguageManager, type SupportedLang } from '@core/i18n';
import { LanguageSelect } from '@shared/ui';
import { lastValueFrom, timeout } from 'rxjs';
import { screenRequest } from './screen-request';

/** How often the TV asks whether a phone has claimed its code. */
const POLL_MS = 4_000;

/**
 * How long one question may go unanswered before it is dropped and the next poll asks again. Questions are
 * asked one at a time, so a question that never came back would otherwise stop the TV asking at all.
 */
const ASK_TIMEOUT_MS = 10_000;

/**
 * How long the server keeps a code, for the countdown only — counted on the TV's own clock from the
 * moment the code arrived, since a TV's clock is often minutes out of `expiresAt`. The TV never retires
 * a code on it: the server's 404 does, because a code the TV dropped while the server still took claims
 * for it paired a screen nobody collected.
 */
const CODE_LIFE_MS = 10 * 60_000;

/** Half an hour — three codes — and then an unpaired TV stops asking until someone touches it. */
const GIVE_UP_MS = 30 * 60_000;

/**
 * The unpaired TV: a code large enough to read across the tenant, and the one sentence that says what to
 * do with it.
 *
 * <p>It asks every four seconds whether the code was claimed — which is also what keeps the code
 * claimable, since the server takes a claim only for a code its TV is still asking about. A 404 —
 * expired, or collected by another tab — is answered with a fresh code; a network failure with
 * nothing, since the next poll asks again.</p>
 *
 * <p><b>One question at a time.</b> A poll that falls due while the last question is still out waits for
 * it, so a slow network cannot open two codes and swap the one on screen while someone is typing it.</p>
 *
 * <p><b>A pairing is passed on once.</b> The server repeats its "paired" answer for a minute, in case one
 * is lost on the way; the page hears it once per code, so a slow first board is not asked for again on
 * every poll. The TV keeps asking meanwhile: if the board is then refused, the code expires on the server
 * and a fresh round begins.</p>
 *
 * <p>A TV nobody ever pairs — removed from a wall, or its setup abandoned — must not keep asking the
 * server forever: once half an hour has passed, the next code it would have opened is not opened — it
 * falls quiet and waits for a touch or a key. Decided when a code is gone rather than on a timer, so the
 * TV never goes dark on a code someone may be typing.</p>
 */
@Component({
  selector: 'app-tv-pairing',
  imports: [LanguageSelect],
  templateUrl: './tv-pairing.html',
  host: {
    '(document:keydown)': 'wake()',
    '(document:pointerdown)': 'wake()',
  },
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

  /** Half an hour unpaired: the TV has stopped asking and is waiting for a touch or a key. */
  protected readonly asleep = signal(false);

  private poll?: ReturnType<typeof setInterval>;

  /** When this round of codes began: at first, and again at every wake. */
  private roundStartedAt = 0;

  /** A question is out; the next poll waits for it. */
  private asking = false;

  /** The code whose pairing was already passed on. */
  private reported: string | null = null;

  /** "482913" → "482 913": six digits read as two groups of three from across a room. */
  protected readonly code = computed(() => {
    const code = this.ticket()?.code;
    return code ? `${code.slice(0, 3)} ${code.slice(3)}` : null;
  });

  protected readonly minutesLeft = computed(() =>
    Math.max(1, Math.ceil((this.shownAt() + CODE_LIFE_MS - this.now()) / 60_000)),
  );

  constructor() {
    this.begin();
    inject(DestroyRef).onDestroy(() => clearInterval(this.poll));
  }

  protected switchLanguage(lang: SupportedLang): void {
    this.language.setLanguage(lang);
  }

  /** A touch or a key wakes a sleeping TV and starts a fresh round of codes. */
  protected wake(): void {
    if (!this.asleep()) return;
    this.asleep.set(false);
    this.begin();
  }

  private begin(): void {
    this.roundStartedAt = Date.now();
    void this.ask();
    this.poll = setInterval(() => void this.ask(), POLL_MS);
  }

  private async ask(): Promise<void> {
    if (this.asking) return;
    this.asking = true;

    try {
      const ticket = this.ticket();
      if (ticket) await this.askAbout(ticket);
      else await this.next();
    } finally {
      this.asking = false;
    }
  }

  private async askAbout(ticket: PairingTicket): Promise<void> {
    try {
      const status = await lastValueFrom(
        this.api
          .completePriceScreenPairing({ code: ticket.code, secret: ticket.secret }, screenRequest())
          .pipe(timeout(ASK_TIMEOUT_MS)),
      );
      if (status.paired && this.reported !== ticket.code) {
        this.reported = ticket.code;
        this.paired.emit();
      }
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound)
        await this.next();
    }
  }

  /** A fresh code — unless the round has run its half hour, when the TV falls quiet instead. */
  private async next(): Promise<void> {
    if (Date.now() - this.roundStartedAt >= GIVE_UP_MS) {
      clearInterval(this.poll);
      this.ticket.set(null);
      this.asleep.set(true);
      return;
    }

    try {
      const ticket = await lastValueFrom(
        this.api.openPriceScreenPairing(screenRequest()).pipe(timeout(ASK_TIMEOUT_MS)),
      );
      this.ticket.set(ticket);
      this.shownAt.set(Date.now());
    } catch {
      // Busy or unreachable: the next poll opens again.
      this.ticket.set(null);
    }
  }
}
