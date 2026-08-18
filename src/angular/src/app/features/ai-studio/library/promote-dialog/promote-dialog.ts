import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import { AiStudioInspirationsService } from '@core/api/ai-studio-inspirations/ai-studio-inspirations.service';
import type { AiStudioLibraryItemDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';

/**
 * SuperAdmin-only: promote a library variation into the platform's inspiration gallery.
 *
 * The reason this is a dialog rather than a one-click action is the free-text direction field. The
 * source variation's recipe carries the original jeweler's own words, and reproduce deliberately
 * replays them onto whoever renders from this look next — so a brand name, a store name or a
 * campaign line typed by one tenant would end up in every other tenant's prompts. It is an indirect
 * disclosure nothing downstream can catch, because it never appears in a response.
 *
 * <b>The field opens blank on purpose, and blank is the safe answer</b>: the command overwrites the
 * promoted copy's direction with whatever this dialog sends, so leaving it empty strips the source
 * jeweler's words entirely. The curator types direction text only when this look actually needs it —
 * in their own words, never inherited.
 *
 * Lives beside the library rather than in `shared/`: it has exactly one consumer.
 */
@Component({
  selector: 'app-promote-dialog',
  imports: [AppDialog, SIGNAL_FORM, InputTextModule, TextareaModule, FloatLabelModule],
  templateUrl: './promote-dialog.html',
})
export class PromoteDialog {
  private readonly client = inject(AiStudioInspirationsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();

  /** The variation being promoted. Null while the dialog is closed. */
  readonly asset = input<AiStudioLibraryItemDto | null>(null);

  readonly promoted = output<void>();

  /** Re-seeded on every open so the last promotion's text never greets the next asset. `linkedSignal`
   *  rather than an effect — Angular asks outright to avoid effects for state propagation. */
  private readonly model = linkedSignal({
    source: this.visible,
    computation: () => ({ title: '', note: '', userDirection: '' }),
  });

  protected readonly promoteForm = form(
    this.model,
    (path) => {
      // Nothing here is required. What is being promoted is a picture, and a picture the curator
      // liked enough to promote does not need a name typed over it to be worth showing.
      maxLength(path.title, 128);
      maxLength(path.note, 512);
      maxLength(path.userDirection, 500);
    },
    {
      submission: {
        action: async (field) => {
          const target = this.asset();
          if (!target) return undefined;

          const { title, note, userDirection } = this.model();
          const failure = await submitToApi(field, (o) =>
            this.client.promoteAsset(
              {
                sourceAssetId: target.id,
                title: title.trim() || undefined,
                note: note.trim() || undefined,
                // Empty clears it — the curator decided this look travels without the original words.
                userDirection: userDirection.trim() || undefined,
              },
              o,
            ),
          );
          if (failure) return failure;

          this.toast.success(this.t('aiStudio.library.promoteSuccess'));
          this.visible.set(false);
          this.promoted.emit();
          return undefined;
        },
      },
    },
  );

  protected readonly busy = computed(() => this.promoteForm().submitting());
}
