import { HttpContext } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  ApiException,
  ShortCodesClient,
  DecodeShortCodeCommand,
  EncodeShortCodeCommand,
  ProblemDetails,
} from '@core/api/api-client';
import { SUPPRESS_ERROR_TOAST } from '@core/interceptors/error/error.interceptor';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services/toast.helper';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { TooltipModule } from 'primeng/tooltip';
import { catchError, debounceTime, distinctUntilChanged, finalize, map, of, startWith } from 'rxjs';

@Component({
  selector: 'app-shortcode-utility',
  templateUrl: './shortcode-utility.html',
  imports: [
    ReactiveFormsModule,
    PageHeaderComponent,
    CardModule,
    InputTextModule,
    ButtonModule,
    FloatLabelModule,
    MessageModule,
    TooltipModule,
  ],
})
export class ShortCodeUtility {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly client = inject(ShortCodesClient);
  private readonly messageHelper = inject(ToastHelper);
  protected readonly t = injectT();

  // Decode Section
  readonly decodeForm = this.fb.group({
    shortCode: ['', [Validators.required, Validators.minLength(10)]],
  });

  readonly decodeLoading = signal(false);
  readonly decodedResult = signal<{ tenantId: number; productId: number } | null>(null);
  readonly decodeError = signal<string | null>(null);

  // Encode Section
  readonly encodeForm = this.fb.group({
    tenantId: [
      null as number | null,
      [Validators.required, Validators.min(1), Validators.max(10000000)],
    ],
    productId: [
      null as number | null,
      [Validators.required, Validators.min(1), Validators.max(100000)],
    ],
  });

  readonly encodeLoading = signal(false);
  readonly encodedResult = signal<string | null>(null);
  readonly encodeError = signal<string | null>(null);

  // Form validation signals - bridging reactive forms with signals
  readonly canEncode = toSignal(
    this.encodeForm.statusChanges.pipe(
      map(() => this.encodeForm.valid),
      startWith(this.encodeForm.valid),
    ),
    { initialValue: false },
  );

  constructor() {
    // Auto-decode on input (debounced)
    this.decodeForm.controls.shortCode.valueChanges
      .pipe(debounceTime(500), distinctUntilChanged())
      .subscribe((shortCode) => {
        if (shortCode && shortCode.length >= 10) {
          this.decode();
        } else {
          this.decodedResult.set(null);
          this.decodeError.set(null);
        }
      });

    // Auto-encode on valid input (debounced)
    this.encodeForm.valueChanges.pipe(debounceTime(500), distinctUntilChanged()).subscribe(() => {
      if (this.canEncode()) {
        this.encode();
      } else {
        this.encodedResult.set(null);
        this.encodeError.set(null);
      }
    });
  }

  decode(): void {
    const shortCode = this.decodeForm.controls.shortCode.value;
    if (!shortCode || shortCode.length < 10) return;

    this.decodeLoading.set(true);
    this.decodeError.set(null);

    const command: DecodeShortCodeCommand = { shortCode };

    this.client
      .decodeShortCode(command, new HttpContext().set(SUPPRESS_ERROR_TOAST, true))
      .pipe(
        finalize(() => this.decodeLoading.set(false)),
        catchError(({ result }: ApiException & { result: ProblemDetails }) => {
          this.decodeError.set(this.t('shortcode.decodeError'));
          this.decodedResult.set(null);
          return of();
        }),
      )
      .subscribe((result) => {
        this.decodedResult.set(result);
        this.decodeError.set(null);
      });
  }

  encode(): void {
    const tenantId = this.encodeForm.controls.tenantId.value;
    const productId = this.encodeForm.controls.productId.value;

    if (!tenantId || !productId) return;

    this.encodeLoading.set(true);
    this.encodeError.set(null);

    const command: EncodeShortCodeCommand = { tenantId, productId };

    this.client
      .encodeShortCode(command)
      .pipe(
        finalize(() => this.encodeLoading.set(false)),
        catchError((error: ApiException) => {
          this.encodeError.set(error.message || this.t('shortcode.encodeError'));
          this.encodedResult.set(null);
          return of();
        }),
      )
      .subscribe((result) => {
        this.encodedResult.set(result);
        this.encodeError.set(null);
      });
  }

  copyToClipboard(text: string): void {
    navigator.clipboard.writeText(text).then(
      () => this.messageHelper.success(this.t('shortcode.copied')),
      () => this.messageHelper.error(this.t('shortcode.copyFailed')),
    );
  }
}
