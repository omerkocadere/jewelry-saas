import { DOCUMENT } from '@angular/common';
import {
  booleanAttribute,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { Refresh } from '@primeicons/angular/refresh';
import { Replay } from '@primeicons/angular/replay';
import { SearchMinus } from '@primeicons/angular/search-minus';
import { SearchPlus } from '@primeicons/angular/search-plus';
import { Times } from '@primeicons/angular/times';
import { GalleryModule } from 'primeng/gallery';

/**
 * Thumbnail that opens its full-size image in a fullscreen viewer.
 *
 * Replaces `p-image`, which v22 deprecated in favour of Gallery (`primeng-image.mjs`:
 * `@deprecated Use Gallery component instead`). Gallery is a compound API — PrimeNG's own
 * single-image demo is forty lines of markup — so the assembly lives here once rather than at each
 * of the seven call sites that used to be a single `<p-image>` tag.
 *
 * Gallery brings zoom and rotate, which `p-image`'s preview did not have; useful for inspecting
 * jewellery photos.
 *
 * **No `pGalleryDownload` button.** Gallery downloads by setting `download` on an anchor
 * (`primeng-gallery.mjs`), and browsers ignore that attribute cross-origin — our images are served
 * from CloudFront, so the anchor's `target="_blank"` took over and it merely opened a tab. Fetching
 * the bytes to save them ourselves fails too: CloudFront sends no CORS headers, so `fetch` throws.
 * A working download needs a same-origin backend endpoint that streams the object with
 * `Content-Disposition: attachment`, the way the Excel exports already do.
 */
@Component({
  selector: 'app-image-preview',
  imports: [GalleryModule, Replay, Refresh, SearchPlus, SearchMinus, Times],
  template: `
    <button type="button" [class]="triggerCls()" [attr.aria-label]="alt()" (click)="open.set(true)">
      <img [src]="src()" [alt]="alt()" [class]="imgClass()" [attr.loading]="loading()" />
      <!-- The eye p-image showed on hover, which the move to Gallery dropped. Tailwind compiles
           group-hover: inside a (hover: hover) media query, so this stays invisible on a touch
           screen rather than sitting permanently over the photo — and there it is not needed,
           since a tap opens the viewer directly. -->
      <span
        class="pointer-events-none absolute inset-0 flex items-center justify-center rounded bg-black/25 opacity-0 transition-opacity duration-200 group-hover/preview:opacity-100"
        aria-hidden="true"
      >
        <i class="pi pi-eye text-white drop-shadow-md"></i>
      </span>
    </button>

    @if (open()) {
      <p-gallery [fullscreen]="true" (onFullscreenChange)="open.set($event)">
        <p-gallery-backdrop />
        <p-gallery-header class="justify-end gap-0.5">
          <button pGalleryRotateLeft><svg data-p-icon="replay"></svg></button>
          <button pGalleryRotateRight><svg data-p-icon="refresh"></svg></button>
          <button pGalleryZoomIn><svg data-p-icon="search-plus"></svg></button>
          <button pGalleryZoomOut><svg data-p-icon="search-minus"></svg></button>
          <button class="p-gallery-action" (click)="open.set(false)">
            <svg data-p-icon="times"></svg>
          </button>
        </p-gallery-header>
        <p-gallery-content>
          <p-gallery-item>
            <img [src]="previewSrc() || src()" [alt]="alt()" />
          </p-gallery-item>
        </p-gallery-content>
      </p-gallery>
    }
  `,
})
export class ImagePreview {
  /** Thumbnail source. */
  readonly src = input.required<string>();
  /** Full-size source for the viewer; falls back to `src` when the thumbnail is already full size. */
  readonly previewSrc = input<string | null>(null);

  /**
   * Names the thumbnail *and* the button around it. Required, because it defaulted to `''` and three
   * of six call sites then shipped `aria-label=""` — a button a screen reader announces as "button"
   * and nothing more. The product code is what the callers had, and what the grid view already used.
   */
  readonly alt = input.required<string>();
  /** Classes for the `<img>` itself — sizing and fit. */
  readonly imageClass = input('');

  /**
   * The call site's classes plus the hover affordance every one of these tiles wants: they are
   * click-to-zoom triggers, and without it nothing marks them as interactive.
   *
   * `hover:opacity-75`, as it was before f759745a removed it. That commit dropped it because the
   * fade reveals the near-white tile behind the photo; asked to weigh that against having no hover
   * cue at all, the call was to take the fade back.
   *
   * **`transition-[opacity,transform]!`, and the `!` is load-bearing.** Two call sites already pass
   * `transition-transform duration-300` to animate a `group-hover:scale-105`, and two
   * `transition-property` declarations on one element do not add up — Tailwind resolves them by
   * stylesheet order, not attribute order. Measured: with the plain utility the grid tiles computed
   * `transition-property: transform, translate, scale, rotate`, no `opacity`, so the fade snapped;
   * the caller's utility sorts after the arbitrary one, so the component cannot win on order alone.
   * `!important` is the only thing that settles it from in here, and it is deliberate: this property
   * is the component's to own, because it is the component that adds the fade.
   */
  protected readonly imgClass = computed(
    () => `${this.imageClass()} transition-[opacity,transform]! duration-200 hover:opacity-75`,
  );
  /**
   * Fill the parent tile rather than shrink-wrapping the thumbnail.
   *
   * The two layouts this component serves, said out loud instead of inferred:
   * - **off** (default) — a thumbnail in a table cell or a flex row. The trigger is `relative` and
   *   takes the image's own size, so the overlay lands exactly on the photo.
   * - **on** — a photo tile that already reserves its box. The trigger is `absolute inset-0`, and
   *   the caller's `h-full w-full` image resolves against it.
   *
   * The caller used to express this by passing `absolute inset-0` through {@link triggerClass} and
   * the component matched that string with a regex to decide whether to add `relative`. Two
   * `position` utilities of equal specificity would otherwise both apply and Tailwind's output order
   * would pick the winner — so the sniffing was load-bearing, and silently wrong for anything it did
   * not spell (`sticky`, `md:absolute`, a bare `top-*`/`left-*`). A boolean cannot be misspelled.
   */
  readonly fill = input(false, { transform: booleanAttribute });

  /**
   * Extra classes for the clickable wrapper — a z-index, a flex hint. **Not positioning**: that is
   * {@link fill}'s job, and passing `absolute` here would fight it.
   */
  readonly triggerClass = input('');

  /**
   * The trigger owns the hover group and the containing block for the eye overlay.
   *
   * Exactly one `position` utility is emitted, chosen by {@link fill} — never two competing ones.
   *
   * The group is **named**, and must stay that way. Plain `group-hover:` matches on *any* ancestor
   * carrying `group`, and the AI Studio cards are themselves groups — hovering anywhere on a card
   * lit up the eye on both the variation photo and the source thumbnail inside it. Naming scopes the
   * hover to this trigger, so the cue only ever appears on the image a click would actually open.
   */
  protected readonly triggerCls = computed(
    () =>
      `group/preview block cursor-pointer ${this.fill() ? 'absolute inset-0' : 'relative'} ${this.triggerClass()}`,
  );
  readonly loading = input<'lazy' | 'eager' | null>(null);

  protected readonly open = signal(false);

  /**
   * One Escape closes the viewer and nothing behind it.
   *
   * The focus stays on the thumbnail that opened the viewer, so Escape never reaches Gallery's own
   * handler: it goes up to the document, where a Drawer or Dialog around the thumbnail listens for it
   * and closes — taking the viewer, which lives inside it, along. So while the viewer is open the key
   * is taken on the way down (capture phase, before the document's own listeners) and used here.
   */
  constructor() {
    const document = inject(DOCUMENT);
    effect((onCleanup) => {
      if (!this.open()) return;
      const closeOnEscape = (event: KeyboardEvent) => {
        if (event.key !== 'Escape') return;
        event.stopPropagation();
        this.open.set(false);
      };
      document.addEventListener('keydown', closeOnEscape, { capture: true });
      onCleanup(() => document.removeEventListener('keydown', closeOnEscape, { capture: true }));
    });
  }
}
