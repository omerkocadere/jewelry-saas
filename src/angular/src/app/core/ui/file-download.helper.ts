import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';

/**
 * Triggers a browser "save to device" for an in-memory blob.
 *
 * Centralizes the object-URL + temporary-anchor dance that was previously copy-pasted across every
 * download/export call site (AI Studio library, product export, label PDF) with subtly different
 * revoke timings and DOM access. Keeping it here makes the behavior consistent and SSR-safe (the DOM
 * is reached through the {@link DOCUMENT} token rather than the global `document`).
 *
 * Single responsibility: given a `Blob` and a file name, save it. Fetching the blob (HttpClient, the
 * NSwag `FileResponse`, etc.), loading state, and post-download UX stay with the caller.
 *
 * The method is named `saveAs` (not `download`) because by this point the bytes are already in memory —
 * the network download is done, we're only writing them to disk. It also matches the de-facto
 * FileSaver.js `saveAs(blob, fileName)` API that frontend devs recognize.
 */
@Injectable({ providedIn: 'root' })
export class FileDownloadHelper {
  private readonly document = inject(DOCUMENT);

  saveAs(blob: Blob, fileName: string): void {
    const objectUrl = URL.createObjectURL(blob);
    const anchor = this.document.createElement('a');
    anchor.href = objectUrl;
    anchor.download = fileName;
    // The anchor must be attached to the document for the click to dispatch a download in Firefox.
    this.document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    // Defer the revoke by a macrotask: revoking the object URL on the same synchronous tick as click()
    // can abort the download before the browser has read the blob (Firefox/Safari).
    setTimeout(() => URL.revokeObjectURL(objectUrl), 0);
  }
}
