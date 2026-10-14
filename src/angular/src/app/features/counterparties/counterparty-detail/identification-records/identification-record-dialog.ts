import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { IdentificationService } from '@core/api/identification/identification.service';
import type { IdentityDetailsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { formatPhone } from '@shared/phone';
import { AppDialog, LoadError } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { purposeOf } from './identification-purpose';
import { IdentificationRecordFile } from './identification-record-file';

interface Pair {
  label: string;
  value: string;
}

/**
 * One identification record, as an auditor asks for it (md. 46: kept, and shown when asked): the identity as it was
 * checked that day — not as the card reads today — the signed form or signature it was checked with, and the ID
 * document's photos when the counter took them.
 *
 * Read only while open, so each opening shows the record as the server has it and none lingers. Each file is its own
 * `IdentificationRecordFile`, built when the record lands and gone with it.
 */
@Component({
  selector: 'app-identification-record-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    DatePipe,
    IdentificationRecordFile,
    LoadError,
    NgTemplateOutlet,
    Skeleton,
  ],
  templateUrl: './identification-record-dialog.html',
})
export class IdentificationRecordDialog {
  private readonly api = inject(IdentificationService);
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);
  readonly verificationId = input<number | null>(null);

  /**
   * Read while the dialog is open and kept until it has finished closing (`closed`, after the animation): the body does
   * not empty — to skeletons — in front of the user, and the pictures are let go of only once nobody can see them.
   */
  private readonly holding = linkedSignal<boolean, boolean>({
    source: this.visible,
    computation: (open, previous) => open || (previous?.value ?? false),
  });

  // Toast suppressed: the dialog says the failure itself, with its retry.
  private readonly recordResource = rxResource({
    params: () => (this.holding() ? (this.verificationId() ?? undefined) : undefined),
    stream: ({ params }) => this.api.getVerification(params, suppressErrors()),
  });

  // `valueOr`, not `value()`: reading an errored resource throws, and the template binds these.
  protected readonly record = valueOr(this.recordResource, undefined);
  protected readonly failed = computed(() => this.recordResource.status() === 'error');

  /** The fields that hold something. A blank form keeps the name and the number alone; the rest is not written. */
  protected readonly rows = computed<Pair[]>(() => {
    const record = this.record();
    if (!record) return [];

    const identity = record.identity;
    return [
      {
        label: this.t('identification.method.label'),
        value: this.t(`identification.method.${record.method}`),
      },
      // Which transaction it covers, so the open record names its own fiş to whoever it is shown to.
      { label: this.t('identification.record.purpose'), value: purposeOf(this.t, record) },
      ...this.pairs([
        [
          identity.type === 'Corporate'
            ? 'identification.field.companyName'
            : 'identification.field.fullName',
          identity.fullName,
        ],
        ['identification.field.nationalId', identity.nationalId],
        ['identification.field.taxNumber', identity.taxNumber],
        ['identification.field.taxOffice', identity.taxOffice],
        ['identification.field.tradeRegistryNumber', identity.tradeRegistryNumber],
        ['identification.field.activitySubject', identity.activitySubject],
        ['identification.field.address', identity.address],
        ['identification.field.city', identity.city],
        [
          'identification.field.phone',
          identity.phoneNumber ? formatPhone(identity.phoneNumber) : null,
        ],
        ...this.detailsOf(identity.details),
      ]),
    ];
  });

  /** The company's representative, as a person — only when the company's form named one. */
  protected readonly representativeRows = computed<Pair[]>(() => {
    const representative = this.record()?.identity.representative;
    if (!representative) return [];

    return this.pairs([
      ['identification.field.fullName', representative.fullName],
      ['identification.field.nationalId', representative.nationalId],
      ['identification.field.address', representative.address],
      ...this.detailsOf(representative.details),
    ]);
  });

  protected reload(): void {
    this.recordResource.reload();
  }

  /** The close animation has ended: the record, and with it every picture, can go. */
  protected onClosed(): void {
    this.holding.set(false);
  }

  private detailsOf(details: IdentityDetailsDto): [string, string | null][] {
    return [
      ['identification.field.birthDate', details.birthDate ? dayOf(details.birthDate) : null],
      ['identification.field.birthPlace', details.birthPlace],
      [
        'identification.field.nationality',
        details.nationality ??
          (details.isForeignNational ? this.t('identification.foreign') : null),
      ],
      ['identification.field.occupation', details.occupation],
      [
        'identification.field.documentType',
        details.documentType ? this.t(`identification.document.${details.documentType}`) : null,
      ],
      ['identification.field.documentNumber', details.documentNumber],
    ];
  }

  private pairs(fields: readonly (readonly [string, string | null])[]): Pair[] {
    return fields.flatMap(([key, value]) => (value ? [{ label: this.t(key), value }] : []));
  }
}

/** A date-only value (`2026-10-12`) as the day it names, whatever the browser's time zone. */
function dayOf(isoDate: string): string {
  return isoDate.split('-').reverse().join('.');
}
