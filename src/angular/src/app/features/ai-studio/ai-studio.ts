import { DecimalPipe } from '@angular/common';
import { HttpContext, HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  input,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import type {
  AiStudioAssetDto,
  AiStudioChannel,
  AiStudioChannelDto,
  ProductImageDto,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import type { ApiProblem } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import {
  compressImageToWebp,
  IMAGE_MAX_COUNT,
  validateImageFile,
} from '@shared/utils/image-compression';
import { MenuItem } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { CheckboxModule } from 'primeng/checkbox';
import { Menu } from 'primeng/menu';
import { ArrowsH } from '@primeicons/angular/arrows-h';
import { CompareModule } from 'primeng/compare';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import { Tooltip } from 'primeng/tooltip';
import { lastValueFrom } from 'rxjs';
import { AiStudioGuide } from './ai-studio-guide/ai-studio-guide';
import { AiStudioStore, SubmitRenderInput } from './ai-studio.store';
import { ChannelPicker } from './channel-picker/channel-picker';
import { DirectionPicker } from './direction-picker/direction-picker';
import { DownloadMenu } from './download-menu/download-menu';
import { ImageTilePicker } from './image-tile-picker/image-tile-picker';
import { ModeBanner } from './mode-banner/mode-banner';
import { productDisplayLabel } from './product-label';
import { ShowcaseDismissedFlag } from './showcase-dismissed-flag';
import { AppDialog, ImagePreview, PageHeader } from '@shared/ui';

/** A single variation by default — cheapest first render; the picker offers up to four for a full set. */
const DEFAULT_VARIATIONS = 1;
const VARIATION_OPTIONS = [1, 2, 3, 4];

/**
 * One-click "regenerate from this result" presets (spec §3/§6/§7). Each is a canned EDIT instruction sent
 * through the existing identity-locked edit pipeline — never user-visible, so they live here in English (the
 * model's strongest language) rather than i18n. Every one reasserts the identity lock so a style/angle nudge
 * can't redraw the product. Kept ≤500 chars to fit the edit-instruction column.
 */
const VARIATION_PRESETS = {
  similar:
    'Generate a fresh alternative of this jewelry photo: keep the piece itself pixel-faithful (same metal colour, stones, prongs, proportions and engravings), but re-imagine the background, props, lighting mood and composition for a distinct yet equally premium result.',
  bolder:
    'Re-render this jewelry photo with a bolder, more dramatic editorial mood — richer or more contrasting colours, stronger lighting and a more striking background — while keeping the piece itself completely unchanged (same metal colour, stones, prongs, proportions and engravings).',
  simpler:
    'Re-render this jewelry photo in a cleaner, more minimal style — a simpler, calmer background, softer palette and generous negative space — while keeping the piece itself completely unchanged (same metal colour, stones, prongs, proportions and engravings).',
  angle:
    "Show the same jewelry piece from a slightly different viewing angle for variety, keeping its exact shape, proportions, stones, prongs and details unchanged; if a faithful new angle isn't clear, keep the closest faithful view. Do not distort or invent geometry.",
} as const;

/** Builds a transparent SVG placeholder data-URI in the given pixel shape. */
function channelSpacerUri(width: number, height: number): string {
  const svg = `<svg xmlns='http://www.w3.org/2000/svg' width='${width}' height='${height}' viewBox='0 0 ${width} ${height}'/>`;
  return `data:image/svg+xml,${encodeURIComponent(svg)}`;
}

/** 1×1 fallback spacer, used before the channel catalog resolves (or for an unknown channel). */
const SQUARE_SPACER = channelSpacerUri(1, 1);

/** Fixed keys in the public `kuyumsmart-public` S3 bucket — a full admin-screen stack was overkill for 2
 *  images that change once a year. Swapping them is a manual `aws s3 cp`, no code change. See
 *  AI-STUDIO-SYSTEM.md §5.8. */
const SHOWCASE_SAMPLE = {
  beforeUrl: 'https://kuyumsmart-public.s3.eu-north-1.amazonaws.com/showcase/before.webp',
  afterUrl: 'https://kuyumsmart-public.s3.eu-north-1.amazonaws.com/showcase/after.webp',
} as const;

/** Parses a query-param-carried id (`?editFrom=`, `?productId=`, `?recipeFrom=`) into a positive integer,
 * or null when absent/invalid — the shared shape behind every "which entity does this URL point at" mode flag. */
function parsePositiveId(raw: string | undefined): number | null {
  const id = Number(raw);
  return Number.isInteger(id) && id > 0 ? id : null;
}

/**
 * AI Studio "create & view" page — gallery-first layout. The left rail collects the simple inputs (source
 * photo, format, variation count, optional free-text sentence — the jewelry type is derived server-side, never
 * asked for); the right stage is the
 * creative-direction gallery pre-render (swaps to variation-numbered result cards while a job runs) — one of the
 * catalog's loose directions (design spec §4), or none at all ("auto": the backend safe-picks one). Composes three
 * optional modes on the base flow: product ("üründen üret"), iterate-edit ("Düzenle"), and recipe-reuse.
 * Library, exports and product-linking search live in the library page.
 */
@Component({
  selector: 'app-ai-studio',
  imports: [
    AppDialog,
    RouterLink,
    FormsModule,
    DecimalPipe,
    PageHeader,
    ButtonModule,
    Card,
    CheckboxModule,
    Menu,
    CompareModule,
    ArrowsH,
    ImagePreview,
    Message,
    SelectButton,
    Skeleton,
    Tag,
    Textarea,
    Tooltip,
    AiStudioGuide,
    ChannelPicker,
    DirectionPicker,
    DownloadMenu,
    ImageTilePicker,
    ModeBanner,
    ProductDetail,
  ],
  providers: [AiStudioStore],
  templateUrl: './ai-studio.html',
})
export class AiStudio {
  // ══════════════════════════════════════════════════════════════════════
  // ─── Dependencies ───────────────────────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  protected readonly store = inject(AiStudioStore);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly aiClient = inject(AiStudioService);
  private readonly productsClient = inject(ProductsService);
  private readonly showcaseFlag = inject(ShowcaseDismissedFlag);
  private readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  // ══════════════════════════════════════════════════════════════════════
  // ─── "App view" height (page never scrolls; each pane scrolls internally) ───
  // ══════════════════════════════════════════════════════════════════════
  /**
   * Height of the AI Studio app-view: it fills the space below the topbar so the PAGE itself never scrolls —
   * the settings rail and the result stage each scroll inside themselves instead. Tracks the shared compact-mode
   * toggle: topbar hidden (the default) ⇒ subtract only the 2rem page padding; shown ⇒ 6rem (incl. the 4rem bar).
   * Exposed as the `--page-h` custom property, consumed by `lg:h-(--page-h)` so it applies only at the desktop
   * breakpoint — on mobile the layout falls back to natural single-column page flow.
   */
  protected readonly pageHeight = computed(() =>
    this.nav.topbarHidden() ? 'calc(100dvh - 2rem)' : 'calc(100dvh - 6rem)',
  );

  /** Flipped by {@link destroyRef} — checked by async continuations (e.g. {@link handleFile}'s compression
   *  step) that can resume after the user has already navigated away, so they don't act on a torn-down page. */
  private destroyed = false;

  constructor() {
    // The source thumbnail rides along in navigation state (best-effort, for the banner). Reading it once at
    // construction is enough — the component is recreated on each navigation into the create page.
    this.recipeThumb.set((history.state?.['recipeThumb'] as string | undefined) ?? null);
    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      this.revokePreview();
    });

    // Auto-open hook: a plain one-time check, not a reactive effect (Angular's own guidance: don't use
    // effect() to propagate state into another signal). showcaseDontShowAgain's field initializer already
    // read the persisted flag (field initializers all run before this constructor body), so reuse it here
    // instead of hitting localStorage a second time for the same answer.
    if (!this.showcaseDontShowAgain()) {
      this.showcaseVisible.set(true);
    }
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Route-bound mode inputs ────────────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  /**
   * Recipe-reuse: set when the user arrives from the library's "use this style" action. Carries the source
   * asset id whose recipe is reproduced on the chosen render source — normally a freshly uploaded photo, or
   * (if product mode `?productId=` is also active) a picked product-gallery image; the backend accepts the
   * recipe with either source. No in-app action sets both params today, but the composition is well-defined.
   * Bound from the `?recipeFrom=` query param via withComponentInputBinding, so it survives a page refresh.
   */
  readonly recipeFrom = input<string>();

  /**
   * Gallery reproduce ("bunun gibi üret"): set when the user arrives from the inspiration gallery.
   * Carries the curated inspiration id whose recipe is reproduced on the chosen render source. The
   * tenant half of {@link recipeFrom} — same banner, same submit shape — but resolved against the
   * platform-owned gallery, so no cross-tenant asset is ever looked up or named. Mutually exclusive
   * with `recipeFrom`; the backend validator rejects a request carrying both, and nothing in the app
   * sets both. Bound from `?inspirationFrom=` so it survives a refresh.
   */
  readonly inspirationFrom = input<string>();

  /**
   * Product path ("üründen üret"): set when the user arrives from a product's AI Studio action. Bound from
   * the `?productId=` query param (survives refresh). In product mode the source is picked from the product's
   * gallery (copied server-side — no re-upload), the jewelry type auto-fills from the category, and each
   * finished variation gets a one-click "add to product" action.
   */
  readonly productId = input<string>();

  /**
   * Iterate-edit ("Düzenle"): set when the user picks a finished variation to change. Bound from the
   * `?editFrom=` query param (survives refresh — the asset summary is re-resolved server-side from the id).
   * In edit mode the whole left panel collapses to ONE instruction box: channel, type and cost are inherited
   * from the source asset. Composes with product mode (`?productId=` stays, so the edited result keeps its
   * one-click "add to product" action).
   */
  readonly editFrom = input<string>();

  // ══════════════════════════════════════════════════════════════════════
  // ─── Shared submit gate ─────────────────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  /** Shared by every "can submit a new job" gate: no job in flight, and no lost-poll state forcing a
   * "start over" (the prior render may have succeeded server-side — a blind re-submit would double-charge). */
  private readonly canSubmitBase = computed(() => !this.store.busy() && !this.store.pollLost());

  /**
   * Navigates within the create page, preserving whichever of the OTHER mode params (`productId`/`recipeFrom`/
   * `editFrom`) are currently active — every mode-transition action below shares this so entering/exiting one
   * mode never silently drops another that's still active (composing modes via URL — e.g. product + recipe-
   * reuse — is documented as valid). Pass `null` for the one param this specific action is clearing/setting.
   */
  private navigateToStudio(
    overrides: {
      editFrom?: number | null;
      productId?: string | null;
      recipeFrom?: string | null;
      inspirationFrom?: string | null;
    } = {},
  ): void {
    const merged = {
      editFrom: this.editFrom(),
      productId: this.productId(),
      recipeFrom: this.recipeFrom(),
      inspirationFrom: this.inspirationFrom(),
      ...overrides,
    };
    const queryParams = Object.fromEntries(Object.entries(merged).filter(([, v]) => v != null));
    this.router.navigate(['/ai-studio'], { queryParams });
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Recipe-reuse mode ──────────────────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  protected readonly recipeFromAssetId = computed(() => parsePositiveId(this.recipeFrom()));
  protected readonly inspirationFromId = computed(() => parsePositiveId(this.inspirationFrom()));

  /** Either recipe source puts the page in reproduce mode — same banner, same collapsed direction
   *  picker, same submit shape. Only which id rides along on the command differs. */
  protected readonly isReproducing = computed(
    () => this.recipeFromAssetId() != null || this.inspirationFromId() != null,
  );

  /** Distinguishes the two banners: a jeweler reusing their own look vs one taken from the gallery. */
  protected readonly isReproducingFromInspiration = computed(
    () => this.inspirationFromId() != null,
  );

  /** Best-effort source thumbnail for the banner (passed via navigation state; absent after a hard refresh). */
  protected readonly recipeThumb = signal<string | null>(null);

  /** Exit reproduce mode: drop whichever recipe param is set so the page returns to the normal
   *  create flow. Clearing both is safe — only one is ever active. */
  protected clearReproduce(): void {
    this.navigateToStudio({ recipeFrom: null, inspirationFrom: null });
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Product mode ("üründen üret") ──────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  protected readonly productContextId = computed(() => parsePositiveId(this.productId()));
  protected readonly isProductMode = computed(() => this.productContextId() != null);

  /** The target product — its gallery feeds the source picker and receives the one-click links. Toast
   *  suppressed because the rail renders this failure inline off {@link productError}; without it one
   *  failed request hits the user twice. */
  private readonly productResource = rxResource({
    params: () => this.productContextId() ?? undefined,
    stream: ({ params }) =>
      this.productsClient.getProductById(params, {
        context: new HttpContext().set(SUPPRESS_ERRORS, 'all'),
      }),
  });

  protected readonly product = computed(() =>
    this.productResource.hasValue() ? this.productResource.value() : null,
  );
  protected readonly productLoading = computed(() => this.productResource.isLoading());
  protected readonly productError = computed(() => this.productResource.error() != null);

  /** Banner label: "CODE — name" (name optional). */
  protected readonly productLabel = computed(() => {
    const p = this.product();
    return p ? productDisplayLabel(p) : '';
  });

  /** Stable array reference for the replace dialog's picker — avoids handing it a fresh `[]` literal on
   * every change-detection check while the product hasn't resolved yet. */
  protected readonly productImages = computed(() => this.product()?.images ?? []);

  /** Product mode: the picked gallery image that becomes the render source. */
  protected readonly sourceImageId = signal<number | null>(null);

  protected readonly selectedProductImage = computed(
    () => this.product()?.images.find((img) => img.id === this.sourceImageId()) ?? null,
  );

  /** Gallery capacity, surfaced for the replace-dialog copy. */
  protected readonly imageMaxCount = IMAGE_MAX_COUNT;

  // ── One-click link / replace ("değiştir") state ──
  /** Asset currently being linked (blocks double submits); null when idle. */
  protected readonly linkingAssetId = signal<number | null>(null);
  /** Assets already copied into the product's gallery this session — their button turns into a check. */
  protected readonly linkedAssetIds = signal<ReadonlySet<number>>(new Set());
  protected readonly replaceDialogVisible = signal(false);
  /** The rendered variation waiting for a replace target while the dialog is open. */
  private readonly replaceSourceAsset = signal<AiStudioAssetDto | null>(null);
  /** The gallery image picked as the replace target (confirmed via the dialog footer). */
  protected readonly replaceTargetImageId = signal<number | null>(null);
  protected readonly replacing = signal(false);
  /** Images already reported as "product came out wrong" this session — blocks a second round-trip and flips
   *  the menu item to an already-reported state. */
  protected readonly productChangedAssetIds = signal<ReadonlySet<number>>(new Set());

  /** Shows the linked product's detail as a drawer, without leaving the AI Studio session. It also gates the
   *  drawer's `@defer (when …)` in the template — first open code-loads + mounts `<app-product-detail>`, and
   *  `@defer` keeps it mounted thereafter (so the close animation plays and reopening is instant). */
  protected readonly productDrawerVisible = signal(false);

  // ── Actions ──
  /** Refresh this page's own product copy (banner label + source gallery) after the user edits the product
   *  from inside the drawer, so it doesn't lag behind the change they just made. */
  protected reloadProductContext(): void {
    this.productResource.reload();
  }

  /** Exit product mode: drop the ?productId query param so the page returns to the upload flow. */
  protected exitProductMode(): void {
    this.navigateToStudio({ productId: null });
  }

  /**
   * One-click "add to product": copies the rendered variation into the target product's gallery (0 credits).
   * A full gallery opens the replace picker instead — the system NEVER auto-deletes; the user always picks
   * which photo gives up its slot.
   */
  protected async linkToProduct(asset: AiStudioAssetDto): Promise<void> {
    const productId = this.productContextId();
    if (productId == null || this.linkingAssetId() != null) return;

    if ((this.product()?.images.length ?? 0) >= IMAGE_MAX_COUNT) {
      this.openReplaceDialog(asset);
      return;
    }

    this.linkingAssetId.set(asset.id);
    // Only the request sits in the try. `onLinked` runs after it, outside — this catch answers exactly one
    // HTTP code and silently drops everything else, so a throw from the success path (a `.value()` read on an
    // errored resource, say) would vanish with no toast and no console entry.
    let images: ProductImageDto[];
    try {
      images = await lastValueFrom(this.aiClient.linkAssetToProduct(asset.id, { productId }));
    } catch (err: unknown) {
      // The local count was stale (an image landed from another tab) — the backend 409 is authoritative:
      // refresh the gallery and fall into the replace flow. Other errors are toasted by the interceptor.
      // `code` sits at the top of the problem body (`CustomResults.BuildExtensions`), not under
      // `errors` — that key only exists on validator failures, and is an object, never an array.
      if (
        err instanceof HttpErrorResponse &&
        (err.error as ApiProblem | null)?.code === 'AiStudio.Link.ProductImageLimitReached'
      ) {
        this.productResource.reload();
        this.openReplaceDialog(asset);
      }
      return;
    } finally {
      this.linkingAssetId.set(null);
    }

    this.onLinked(asset.id, this.t('aiStudio.product.linked'), images);
  }

  private openReplaceDialog(asset: AiStudioAssetDto): void {
    this.replaceSourceAsset.set(asset);
    this.replaceTargetImageId.set(null);
    this.replaceDialogVisible.set(true);
  }

  /** Shared success path for both link flows: mark the variation linked, toast, and patch the product's
   * local image list from the endpoint's own response — no round-trip through the full `getProductById`
   * (price calc, exchange rates, category localization) just to learn the gallery changed. */
  private onLinked(assetId: number, message: string, images: ProductImageDto[]): void {
    this.linkedAssetIds.update((ids) => new Set(ids).add(assetId));
    this.toast.success(message);
    this.productResource.update((current) => (current ? { ...current, images } : current));
  }

  /** Toggle-select the gallery image that will give up its slot. */
  protected pickReplaceTarget(imageId: number | null): void {
    if (imageId == null) return;
    this.replaceTargetImageId.update((current) => (current === imageId ? null : imageId));
  }

  /** Confirmed replace: the new variation takes the chosen image's slot (same order); the old one is removed. */
  protected async confirmReplace(): Promise<void> {
    const asset = this.replaceSourceAsset();
    const productId = this.productContextId();
    const targetImageId = this.replaceTargetImageId();
    if (!asset || productId == null || targetImageId == null || this.replacing()) return;

    this.replacing.set(true);
    // Request only — the close + `onLinked` run after, so a throw from either can't be eaten by this catch.
    let images: ProductImageDto[];
    try {
      images = await lastValueFrom(
        this.aiClient.linkAssetToProduct(asset.id, {
          productId,
          replaceProductImageId: targetImageId,
        }),
      );
    } catch {
      // Toasted by the global interceptor; the dialog stays open on its picked target so the user can retry.
      return;
    } finally {
      this.replacing.set(false);
    }

    this.replaceDialogVisible.set(false);
    this.onLinked(asset.id, this.t('aiStudio.product.replaceSuccess'), images);
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Iterate-edit ("Düzenle") mode ──────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  private readonly editFromAssetId = computed(() => parsePositiveId(this.editFrom()));
  /**
   * The edit-source id — the synchronous truth behind edit mode. `linkedSignal` seeded from the route param
   * ({@link editFromAssetId}): it recomputes to the route value whenever the route genuinely changes (refresh,
   * back button), but our own transitions {@link editResult}/{@link exitEditMode} `.set()` it in the SAME tick
   * as the store change. `editFrom` (a route input) updates a tick AFTER router.navigate resolves, so keying
   * edit mode off it directly lags on BOTH transitions — entering, the store is already reset while the route
   * is still null (flashes the direction gallery); exiting, the results are already restored while the route is
   * still set (leaves the edit banner over them → a transient scrollbar). Owning the value locally closes both
   * gaps; the route stays in sync only as a side effect (for refresh-survival).
   */
  protected readonly editAssetId = linkedSignal<number | null>(() => this.editFromAssetId());
  protected readonly isEditing = computed(() => this.editAssetId() != null);

  /** The asset we already hold when entering edit mode from a result — shows its image instantly (from cache,
   *  same URL) so the stage never waits on the {@link editAssetResource} `getAsset` round-trip, which only
   *  exists to re-resolve the asset after a hard refresh (where no seed survives). */
  private readonly editSeedAsset = signal<AiStudioAssetDto | null>(null);

  /** Re-resolves the asset ONLY when we don't already hold it — i.e. after a hard refresh, where `?editFrom=`
   *  survives but the in-hand seed is gone. Skipping it for in-app edits avoids a pointless round trip AND keeps
   *  the image cached: getAsset hands back a freshly-signed CloudFront URL (new Signature/Expires each call), and
   *  swapping that into the <img> would re-download a photo the browser already has under the grid's URL. */
  private readonly editAssetResource = rxResource({
    params: () => (this.editSeedAsset() ? undefined : (this.editAssetId() ?? undefined)),
    // Suppressed for the same reason as the others here: the stage renders this failure inline off
    // {@link editAssetError}.
    stream: ({ params }) =>
      this.aiClient.getAsset(params, { context: new HttpContext().set(SUPPRESS_ERRORS, 'all') }),
  });

  /** Prefer the in-hand seed (its URL is already cached); the resource only backs the refresh path. */
  protected readonly editAsset = computed(
    () =>
      this.editSeedAsset() ??
      (this.editAssetResource.hasValue() ? this.editAssetResource.value() : null),
  );
  /** Only a real spinner state: loading with nothing to show yet. With a seed the image is already up, so the
   *  background `getAsset` refetch stays invisible. */
  protected readonly editAssetLoading = computed(
    () => this.editAssetResource.isLoading() && this.editAsset() == null,
  );
  protected readonly editAssetError = computed(() => this.editAssetResource.error() != null);

  /** The ONE instructed change — cleared whenever the source asset changes (chained edits). */
  protected readonly editInstruction = linkedSignal<number | null, string>({
    source: this.editAssetId,
    computation: () => '',
  });

  /** The source asset's channel definition — the edit inherits its aspect, tier and per-variation cost. */
  private readonly editChannelDef = computed(() => {
    const asset = this.editAsset();
    return asset ? (this.channelsByKey().get(asset.channel) ?? null) : null;
  });

  /** An edit always costs exactly one variation on the inherited channel; 0 until the asset resolves. */
  protected readonly editCost = computed(() => this.editChannelDef()?.creditCost ?? 0);

  protected readonly canEdit = computed(
    () =>
      this.editAsset() != null &&
      this.editInstruction().trim().length > 0 &&
      this.editCost() > 0 &&
      this.hasEnoughCreditsFor(this.editCost()) &&
      this.canSubmitBase(),
  );

  // ── Actions ──
  /** Queues the single-variation edit job. Cost/channel/type are inherited server-side from the source asset.
   *  Deliberately NOT torn down on destroy: this spends a credit, so leaving the page must not cancel a
   *  request already on the wire and leave the server state unknown. The store restores the canvas on failure. */
  protected async submitEditJob(): Promise<void> {
    const assetId = this.editAssetId();
    if (assetId == null || !this.canEdit()) return;

    try {
      await lastValueFrom(
        this.store.submitEdit(assetId, this.editInstruction().trim(), this.editAsset()!.channel),
      );
    } catch {
      // Toasted by the global interceptor.
    }
  }

  /**
   * Chain an edit from a rendered result: the NEW image becomes the edit source (one instruction per hop —
   * the anti-drift contract; instructions never accumulate). Keeps `?productId=` so product-mode actions
   * survive, and clears the finished job so the canvas restarts clean for the new source.
   */
  protected editResult(asset: AiStudioAssetDto): void {
    // Flip edit mode on synchronously and seed the asset we already hold — the image shows instantly (cached,
    // same URL) with no direction-gallery flash and no getAsset wait; the route param below only backs a refresh.
    this.editSeedAsset.set(asset);
    this.editAssetId.set(asset.id);
    // Park the finished job (not a full reset() — entering edit spends nothing, so the balance must not reload)
    // so the edit-source view owns the canvas; exitEditMode restores it if no new edit is submitted.
    this.store.suspendJob();
    this.navigateToStudio({ editFrom: asset.id });
  }

  /** Exit edit mode: drop ?editFrom (keeping ?productId, if any) so the page returns to the create flow.
   *  If no edit was ever submitted in this session, restores the job that was showing beforehand instead
   *  of leaving the canvas blank. */
  protected exitEditMode(): void {
    // Restore the job parked on entry (unless a submitted edit already replaced it) so the canvas returns to
    // the results the user was looking at instead of going blank.
    this.store.resumeJob();
    this.editSeedAsset.set(null);
    // Flip edit mode off synchronously so the banner leaves in the SAME tick the results are restored — the
    // route param (which lags a tick behind the navigate below) can no longer keep the banner over the results
    // for a frame, which is what produced the transient scrollbar on exit.
    this.editAssetId.set(null);
    this.navigateToStudio({ editFrom: null });
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── User inputs — base create flow ─────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  protected readonly selectedFile = signal<File | null>(null);
  protected readonly previewUrl = signal<string | null>(null);
  protected readonly channel = signal<AiStudioChannel | null>(null);
  /** The chosen creative-direction tile key; undefined = "auto" (the backend safe-picks a direction). */
  protected readonly creativeDirectionKey = signal<string | undefined>(undefined);
  protected readonly variationCount = signal(DEFAULT_VARIATIONS);
  protected readonly userDirection = signal('');
  /** True while the selected file is being compressed to WebP — blocks generate and drives a spinner. */
  protected readonly processing = signal(false);

  // ══════════════════════════════════════════════════════════════════════
  // ─── Source dropzone (click, drag & drop) + hidden native input ─────────
  // ══════════════════════════════════════════════════════════════════════
  protected readonly dragOver = signal(false);
  private readonly sourceInput = viewChild.required<ElementRef<HTMLInputElement>>('sourceInput');

  protected openFilePicker(): void {
    this.sourceInput().nativeElement.click();
  }

  protected onInputChange(event: Event): void {
    const inputEl = event.target as HTMLInputElement;
    const file = inputEl.files?.[0];
    inputEl.value = ''; // allow re-picking the same file
    if (file) void this.handleFile(file);
  }

  protected onDragOver(event: DragEvent): void {
    event.preventDefault(); // required — without it the browser navigates to the dropped file
    this.dragOver.set(true);
  }

  protected onDragLeave(): void {
    this.dragOver.set(false);
  }

  protected onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragOver.set(false);
    const file = event.dataTransfer?.files?.[0];
    if (file) void this.handleFile(file);
  }

  private async handleFile(file: File): Promise<void> {
    // Validate the original before compression — reject oversized/wrong-format input immediately.
    const error = validateImageFile(file);
    if (error === 'tooLarge') {
      this.toast.error(this.t('aiStudio.fileTooLarge'));
      return;
    }
    if (error === 'invalidFormat') {
      this.toast.error(this.t('aiStudio.invalidFormat'));
      return;
    }

    // Compress to WebP in the browser before upload. Falls back to the original if compression fails.
    this.processing.set(true);
    let compressed: File;
    try {
      compressed = await compressImageToWebp(file);
    } catch {
      compressed = file;
    } finally {
      this.processing.set(false);
    }

    // The user may have navigated away while compression was in flight — the component (and its
    // component-scoped store) is already torn down, so stop here rather than act on a dead page.
    if (this.destroyed) return;

    // Picking a new source photo starts a fresh take: drop any finished result — or a poll that gave up
    // without ever resolving (pollLost with no job) — still blocking the canvas, so a leftover render from
    // the previous photo can't read as "it generated the wrong product". Guarded on !busy so re-picking
    // during an in-flight render never tears down the live poll.
    if ((this.store.job() || this.store.pollLost()) && !this.store.busy()) {
      this.store.reset();
    }

    this.revokePreview();
    this.selectedFile.set(compressed);
    this.previewUrl.set(URL.createObjectURL(compressed));
  }

  private revokePreview(): void {
    const url = this.previewUrl();
    if (url) URL.revokeObjectURL(url);
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Option lists (SelectButton adapters; i18n-reactive ones recompute on language change) ───
  // ══════════════════════════════════════════════════════════════════════
  /** Segmented 1–4 picker options — numerals need no i18n, so a plain constant (not a computed) suffices. */
  protected readonly variationCountOptions = VARIATION_OPTIONS.map((n) => ({
    label: `${n}`,
    value: n,
  }));

  // ══════════════════════════════════════════════════════════════════════
  // ─── Derived state (shared across modes) ────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  /** Channel catalog indexed by channel key — O(1) lookup shared by every place that needs a channel's
   *  cost/aspect ({@link channelDef}, {@link editChannelDef}), instead of each hand-rolling its own `.find()`
   *  scan over the same array. */
  private readonly channelsByKey = computed(() => {
    const map = new Map<AiStudioChannel, AiStudioChannelDto>();
    for (const def of this.store.channels()) map.set(def.channel, def);
    return map;
  });

  /** The chosen channel's catalog definition (aspect/tier/cost), or null until a channel is picked. */
  protected readonly channelDef = computed(() => {
    const ch = this.channel();
    return ch != null ? (this.channelsByKey().get(ch) ?? null) : null;
  });

  /** Skeleton-card count while a job is in flight: the finished job's own count once known, else the count
   * the store just dispatched, else the picker's current value before the first submit. */
  protected readonly pendingSlots = computed(() => {
    const count =
      this.store.job()?.variationCount ?? this.store.lastSubmittedCount() ?? this.variationCount();
    return Array.from({ length: count }, (_, i) => i);
  });

  /** Total credits = variations × the channel's per-variation cost (Premium costs more). 0 until a channel is set. */
  protected readonly creditCost = computed(() => {
    const def = this.channelDef();
    return def ? this.variationCount() * def.creditCost : 0;
  });

  /** Shared "can the tenant afford this" check — used for the base create flow and, via {@link canEdit}, for
   *  a single-variation edit's (different) cost, so the two gates can't drift on what "enough" means. */
  private hasEnoughCreditsFor(cost: number): boolean {
    return this.store.totalCredits() >= cost;
  }

  protected readonly hasEnoughCredits = computed(() => this.hasEnoughCreditsFor(this.creditCost()));

  /** A render source is chosen: an uploaded file, or (product mode) a picked gallery image. */
  private readonly hasSource = computed(() =>
    this.isProductMode() ? this.sourceImageId() != null : this.selectedFile() != null,
  );

  protected readonly canGenerate = computed(
    () =>
      this.hasSource() &&
      this.channel() != null &&
      // No direction requirement: leaving the picker untouched is a first-class "auto" choice (design spec
      // §4), not a pending one — same as recipe-reuse, which derives the direction from the source asset.
      this.creditCost() > 0 &&
      this.hasEnoughCredits() &&
      !this.processing() &&
      this.canSubmitBase(),
  );

  /** Result/skeleton grid sized to the set: single column on narrow screens, two columns from xl up — never
   * more, so each photo stays wide enough for its hover actions (a four-across row starves them). Staying
   * one-per-row on smaller screens does the same. Each slot then hugs its own photo, so the column width is
   * only an upper bound, never a fixed frame. */
  protected resultGridClass(count: number): string {
    if (count <= 1) return 'mx-auto grid w-full max-w-xl grid-cols-1 gap-4';
    if (count === 2) return 'mx-auto grid w-full max-w-3xl grid-cols-1 gap-4 xl:grid-cols-2';
    return 'grid grid-cols-1 gap-4 xl:grid-cols-2';
  }

  /** The channel the in-flight job renders to, for the loading skeleton's shape. Reads
   * {@link AiStudioStore.lastSubmittedChannel}, set by submitRender/submitEdit/submitUpscale before `busy`
   * goes true — falls back to the picker only pre-submit, when the skeleton isn't shown yet. */
  protected readonly pendingChannel = computed<AiStudioChannel | null>(
    () => this.store.lastSubmittedChannel() ?? this.channel(),
  );

  /** Per-channel spacer data-URIs, rebuilt only when the channel catalog changes. The SVG is deterministic
   * per channel and never changes, so it is encoded once here rather than on every change-detection pass for
   * every result card (this template re-runs CD often — hover, linking, etc.). */
  private readonly channelSpacers = computed(() => {
    const map = new Map<AiStudioChannel, string>();
    for (const def of this.store.channels())
      map.set(def.channel, channelSpacerUri(def.width, def.height));
    return map;
  });

  /** A transparent placeholder image in the channel's exact pixel shape (e.g. 1080×1920), as a data-URI SVG.
   * The loading skeleton renders it with the SAME sizing as the real photo (`max-height` cap + `max-width` +
   * `width:auto`), so the ghost fits within the height cap AND its column exactly like the photo will. A bare
   * `aspect-ratio` div with a fixed height instead turns portrait in a narrow column — wrong for a square or
   * landscape channel. Reads the prebuilt {@link channelSpacers} map (O(1)); a null/unknown channel falls back
   * to a 1×1 square. */
  protected channelSpacer(channel: AiStudioChannel | null): string {
    return (channel != null && this.channelSpacers().get(channel)) || SQUARE_SPACER;
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Generate flow ──────────────────────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  protected async generate(): Promise<void> {
    if (!this.canGenerate()) return;
    await this.submit(this.variationCount());
  }

  private async submit(count: number): Promise<void> {
    // store.submitRender() owns the full lifecycle (busy flag + polling chain + lastSubmittedCount/isUpscaleJob).
    // Not torn down on destroy — see submitEditJob: a paid request already on the wire must not be cancelled.
    try {
      await lastValueFrom(this.store.submitRender(this.buildRenderPayload(count)));
    } catch {
      // Toasted by the global interceptor.
    }
  }

  /**
   * The render request for the current inputs. Three mutually exclusive direction sources, tried in
   * precedence order — `DirectionSelection` makes that exclusivity a type rule rather than a convention,
   * and the backend validator rejects a request carrying two anyway.
   *
   * Both reproduce paths omit the direction entirely: it is derived server-side from the pinned recipe.
   * On the plain path an unset direction rides as undefined so the backend resolves "auto" (in product
   * mode an omitted jewelry type is auto-filled from the product's category server-side).
   */
  private buildRenderPayload(count: number): SubmitRenderInput {
    // The source rides along on every path: an uploaded file, or (product mode) a gallery image copied
    // server-side.
    const source = this.isProductMode()
      ? { sourceProductImageId: this.sourceImageId()! }
      : { file: this.selectedFile()! };
    const base = { ...source, channel: this.channel()!, variationCount: count };

    const inspirationId = this.inspirationFromId();
    if (inspirationId) return { ...base, sourceInspirationId: inspirationId };

    const recipeAssetId = this.recipeFromAssetId();
    if (recipeAssetId) return { ...base, sourceRecipeAssetId: recipeAssetId };

    return {
      ...base,
      creativeDirectionKey: this.creativeDirectionKey(),
      userDirection: this.userDirection().trim() || undefined,
    };
  }

  /** Clears the finished job, the chosen source, and the per-render inputs (variation count → default, free-text
   *  direction cleared) so the user starts a truly fresh render. Keeps channel/direction — the deliberate
   *  convenience, so the style choice never has to be re-picked. */
  protected startOver(): void {
    this.store.reset();
    this.revokePreview();
    this.selectedFile.set(null);
    this.previewUrl.set(null);
    this.sourceImageId.set(null);
    this.variationCount.set(DEFAULT_VARIATIONS);
    this.userDirection.set('');
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Partial success (some variations failed; their credits were auto-refunded) ───
  // ══════════════════════════════════════════════════════════════════════
  /** Non-null when the finished job delivered fewer variations than requested. Surfaces as a warn banner
   * that also names the manual follow-up (count = 1 + pinned image type). A one-click "retry the missing"
   * was removed: a fresh job restarts the set's variation sequence from the first slot, so it regenerates
   * the FIRST variation again instead of the missing one — the manual path is the only correct one today. */
  protected readonly partial = computed(() => {
    const job = this.store.job();
    if (job?.status !== 'Completed' || job.assets.length >= job.variationCount) return null;
    return { produced: job.assets.length, total: job.variationCount };
  });

  // ══════════════════════════════════════════════════════════════════════
  // ─── Upscale (Print/4K) — mode-agnostic, triggered from any finished asset ───
  // ══════════════════════════════════════════════════════════════════════
  /**
   * Print/4K from a rendered result: the SAME image pixel-upscaled to a print-grade master (never a
   * regeneration — the approved image is preserved exactly). One click charges a flat credit, so it goes
   * through the confirm dialog; on accept the canvas restarts with a single skeleton and polls like any job.
   */
  protected upscaleResult(asset: AiStudioAssetDto): void {
    // Guard against firing while another job is already in flight — dispatch() unconditionally tears down
    // the current poll, which would silently orphan a render that's still processing server-side.
    if (!this.canSubmitBase()) return;
    this.confirm.confirmAction(() => this.store.submitUpscale(asset.id, asset.channel), {
      header: this.t('aiStudio.upscale.confirmTitle'),
      message: this.t('aiStudio.upscale.confirmMessage'),
      severity: 'info',
      acceptLabel: this.t('aiStudio.upscale.action'),
      acceptIcon: 'pi pi-expand',
      successMessage: this.t('aiStudio.upscale.queued'),
    });
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Regenerate-from-result presets + "product changed" signal ──────────
  // ══════════════════════════════════════════════════════════════════════
  /** One shared "Yeniden üret" popup menu for the whole result grid (like the download popup) — opened against
   *  the hovered card's asset, whose id every menu command then acts on. */
  protected readonly variationMenu = viewChild.required<Menu>('variationMenuEl');
  /** The asset the currently-open variation menu / product-changed action targets. */
  private readonly menuAsset = signal<AiStudioAssetDto | null>(null);

  /** Menu model rebuilt for the active card: four one-click "regenerate with a twist" presets (each a paid,
   *  identity-locked edit — §3/§6/§7) plus the separate "product came out wrong" analytics signal (§10). */
  protected readonly variationMenuItems = computed<MenuItem[]>(() => {
    const asset = this.menuAsset();
    if (!asset) return [];
    const reported = this.productChangedAssetIds().has(asset.id);
    return [
      {
        label: this.t('aiStudio.regenerate.similar'),
        icon: 'pi pi-clone',
        command: () => this.regenerateFromAsset(asset, VARIATION_PRESETS.similar),
      },
      {
        label: this.t('aiStudio.regenerate.bolder'),
        icon: 'pi pi-bolt',
        command: () => this.regenerateFromAsset(asset, VARIATION_PRESETS.bolder),
      },
      {
        label: this.t('aiStudio.regenerate.simpler'),
        icon: 'pi pi-minus-circle',
        command: () => this.regenerateFromAsset(asset, VARIATION_PRESETS.simpler),
      },
      {
        label: this.t('aiStudio.regenerate.angle'),
        icon: 'pi pi-sync',
        command: () => this.regenerateFromAsset(asset, VARIATION_PRESETS.angle),
      },
      { separator: true },
      reported
        ? {
            label: this.t('aiStudio.regenerate.productChangedAlready'),
            icon: 'pi pi-check',
            disabled: true,
          }
        : {
            label: this.t('aiStudio.regenerate.productChanged'),
            icon: 'pi pi-flag',
            command: () => this.reportProductChanged(asset),
          },
    ];
  });

  /** Open the shared variation menu against a specific result card. */
  protected openVariationMenu(event: Event, asset: AiStudioAssetDto): void {
    this.menuAsset.set(asset);
    this.variationMenu().toggle(event);
  }

  /** One-click paid re-render of a finished result with a canned twist — routed through the edit pipeline
   *  (identity-locked, one instruction), so the product is preserved while background/style/angle shift.
   *  Confirms first (it charges a credit); blocks when a job is in flight or credits are short. */
  private regenerateFromAsset(asset: AiStudioAssetDto, instruction: string): void {
    if (!this.canSubmitBase()) return;
    const cost = this.channelsByKey().get(asset.channel)?.creditCost ?? 0;
    if (cost <= 0 || this.store.totalCredits() < cost) {
      this.toast.error(this.t('aiStudio.insufficientCredits'));
      return;
    }
    this.confirm.confirmAction(() => this.store.submitEdit(asset.id, instruction, asset.channel), {
      header: this.t('aiStudio.regenerate.confirmTitle'),
      message: this.t('aiStudio.regenerate.confirmMessage', { cost }),
      severity: 'info',
      acceptLabel: this.t('aiStudio.regenerate.action'),
      acceptIcon: 'pi pi-sparkles',
      successMessage: this.t('aiStudio.regenerate.queued'),
    });
  }

  /** "The product came out wrong" — records an analytics-only signal (spec §10); NO free re-render. A toast
   *  confirms the report was logged; the jeweler re-generates at normal cost like any other render.
   *
   *  Armed SYNCHRONOUSLY before dispatch: the menu item stays clickable while the request is in flight, so
   *  without this guard a double-click appends a second event row for the same image. The stats query counts
   *  distinct flagged assets so duplicates can't skew the break rate, but there is no reason to spend the
   *  round-trip — and re-reporting the same image should read as already-done, not as a fresh thank-you. */
  protected async reportProductChanged(asset: AiStudioAssetDto): Promise<void> {
    if (this.productChangedAssetIds().has(asset.id)) {
      this.toast.info(this.t('aiStudio.regenerate.productChangedAlready'));
      return;
    }
    this.productChangedAssetIds.update((ids) => new Set(ids).add(asset.id));
    try {
      await lastValueFrom(this.aiClient.recordAssetProductChanged(asset.id));
      this.toast.success(this.t('aiStudio.regenerate.productChangedThanks'));
    } catch {
      // Let the jeweler try again — the signal is only worth having if a transient failure isn't final.
      this.productChangedAssetIds.update((ids) => {
        const next = new Set(ids);
        next.delete(asset.id);
        return next;
      });
    }
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Before/after showcase — opens on visit until dismissed ─────────────
  // ══════════════════════════════════════════════════════════════════════
  protected readonly showcaseSample = SHOWCASE_SAMPLE;

  protected readonly showcaseVisible = signal(false);

  /** "Don't show again" checkbox in the showcase footer — the single source of truth for whether the modal
   *  auto-opens. Ticking it and closing persists the opt-out via {@link ShowcaseDismissedFlag}. There is no
   *  longer a header button to re-open it, so ticking this is a one-way door. */
  protected readonly showcaseDontShowAgain = signal(this.showcaseFlag.isDismissed());

  /** Single close path for every exit AppDialog offers — the header X, Escape and browser Back — syncing the
   *  persisted flag to the checkbox both ways, so unchecking it undoes a prior opt-out. There is no backdrop
   *  dismiss: AppDialog leaves `dismissableMask` off on purpose. */
  protected closeShowcase(): void {
    this.showcaseVisible.set(false);
    if (this.showcaseDontShowAgain()) {
      this.showcaseFlag.dismiss();
    } else {
      this.showcaseFlag.restore();
    }
  }

  // ══════════════════════════════════════════════════════════════════════
  // ─── Help drawer ────────────────────────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  protected readonly guideVisible = signal(false);

  // ══════════════════════════════════════════════════════════════════════
  // ─── Download popup ─────────────────────────────────────────────────────
  // ══════════════════════════════════════════════════════════════════════
  /** One shared download popup for all results — not one per result card. All cards use the same popup: downloadMenu().open($event, asset.id). */
  protected readonly downloadMenu = viewChild.required<DownloadMenu>('downloadMenuEl');
}
