/**
 * Holds a screen wake lock for as long as a board is up; the returned function lets it go.
 *
 * <p>The browser drops the lock whenever the page is hidden, so it is taken again each time the page is
 * shown. A refusal — battery saver, an older TV browser — leaves the device's own sleep setting in
 * charge, which is all a page can do.</p>
 */
export function keepScreenAwake(document: Document): () => void {
  const wakeLock = document.defaultView?.navigator.wakeLock;
  let sentinel: WakeLockSentinel | null = null;
  let released = false;

  const take = async (): Promise<void> => {
    if (!wakeLock || released || document.visibilityState !== 'visible') return;
    try {
      const taken = await wakeLock.request('screen');
      // Let go while the request was in flight: the lock arrives to nobody, so hand it straight back.
      if (released) void taken.release();
      else sentinel = taken;
    } catch {
      sentinel = null;
    }
  };

  void take();
  const onVisibility = (): void => void take();
  document.addEventListener('visibilitychange', onVisibility);

  return () => {
    released = true;
    document.removeEventListener('visibilitychange', onVisibility);
    void sentinel?.release();
  };
}
