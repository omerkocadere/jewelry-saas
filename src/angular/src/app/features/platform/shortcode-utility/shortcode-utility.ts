import { HttpContext } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { debounce, form, max, maxLength, min, minLength } from '@angular/forms/signals';
import type { DecodeShortCodeCommand, EncodeShortCodeCommand } from '@core/api/models';
import { ShortCodesService } from '@core/api/short-codes/short-codes.service';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched } from '@shared/forms';
import { PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Tooltip } from 'primeng/tooltip';

/** `ShortCodeOptions.MinLength` and `DecodeShortCodeCommandValidator`'s `MaximumLength(50)`. */
const SHORT_CODE_MIN_LENGTH = 5;
const SHORT_CODE_MAX_LENGTH = 50;

/**
 * Both ids bind to a C# `int`. `EncodeShortCodeCommandValidator` only says `GreaterThan(0)`, so the
 * ceiling is the type itself — without it a pasted twelve-digit number comes back as a bare 400.
 */
const MAX_ID = 2_147_483_647;

/**
 * Both panels look things up while the user is still typing, so a code that does not resolve is the
 * answer rather than a fault: `'all'` keeps the global interceptor from raising a dialog over every
 * half-typed value. The message is rendered in the panel instead.
 */
const lookupOptions = () => ({ context: new HttpContext().set(SUPPRESS_ERRORS, 'all') });

@Component({
  selector: 'app-shortcode-utility',
  templateUrl: './shortcode-utility.html',
  imports: [
    SIGNAL_FORM,
    PageHeader,
    Card,
    InputText,
    ButtonDirective,
    FloatLabel,
    Message,
    Tooltip,
  ],
})
export class ShortCodeUtility {
  private readonly api = inject(ShortCodesService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  private readonly toDecode = signal({ shortCode: '' });

  protected readonly decodeForm = form(this.toDecode, (path) => {
    requiredWhenTouched(path.shortCode);
    minLength(path.shortCode, SHORT_CODE_MIN_LENGTH);
    maxLength(path.shortCode, SHORT_CODE_MAX_LENGTH);
    // The lookup below reads the model, so the model is what waits for the typist to stop.
    debounce(path.shortCode, 300);
  });

  private readonly toEncode = signal({
    tenantId: null as number | null,
    productId: null as number | null,
  });

  protected readonly encodeForm = form(this.toEncode, (path) => {
    requiredWhenTouched(path.tenantId);
    min(path.tenantId, 1);
    max(path.tenantId, MAX_ID);
    debounce(path.tenantId, 300);

    requiredWhenTouched(path.productId);
    min(path.productId, 1);
    max(path.productId, MAX_ID);
    debounce(path.productId, 300);
  });

  /**
   * `undefined` params, and only that, is how a resource is told to ask for nothing yet — `null` is a
   * value the request would go out with, and faking it inside `stream` would report `resolved` for a
   * code that was never sent.
   */
  protected readonly decoded = rxResource({
    params: (): DecodeShortCodeCommand | undefined => {
      const { shortCode } = this.toDecode();
      return shortCode !== '' && this.decodeForm.shortCode().valid() ? { shortCode } : undefined;
    },
    stream: ({ params }) => this.api.decodeShortCode(params, lookupOptions()),
  });

  protected readonly encoded = rxResource({
    params: (): EncodeShortCodeCommand | undefined => {
      const { tenantId, productId } = this.toEncode();
      return tenantId !== null && productId !== null && this.encodeForm().valid()
        ? { tenantId, productId }
        : undefined;
    },
    stream: ({ params }) => this.api.encodeShortCode(params, lookupOptions()),
  });

  // `hasValue()` guard on both: reading `value()` of an errored resource THROWS (ResourceValueError).
  protected readonly decodedIds = computed(() =>
    this.decoded.hasValue() ? this.decoded.value() : null,
  );
  protected readonly encodedShortCode = computed(() =>
    this.encoded.hasValue() ? this.encoded.value() : null,
  );

  protected copyToClipboard(text: string): void {
    navigator.clipboard.writeText(text).then(
      () => this.toast.success(this.t('shortcode.copied')),
      () => this.toast.error(this.t('shortcode.copyFailed')),
    );
  }
}
