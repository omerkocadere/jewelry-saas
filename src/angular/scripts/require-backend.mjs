/**
 * Fails `npm run api` while the backend is down, before Orval can touch anything.
 *
 * Orval's `generateSpec` runs the `clean: true` wipe *before* it fetches the OpenAPI
 * document, so a run against a stopped backend deletes every file under
 * `src/app/core/api/` and then errors out — leaving the workspace with no API client
 * at all. npm runs this as the `preapi` hook, which turns that into an early exit.
 *
 * Keep the URL in sync with `input.target` in `orval.config.ts`.
 */
const target = 'http://localhost:5122/openapi/v1.json';

try {
  const response = await fetch(target, { signal: AbortSignal.timeout(5000) });
  if (!response.ok) throw new Error(`HTTP ${response.status}`);
} catch (error) {
  console.error(`\n  \u2716 ${target} did not answer (${error.message}).`);
  console.error('    Start the backend first: cd src/backend/Api && dotnet run');
  console.error('    Aborting so Orval does not wipe src/app/core/api/.\n');
  process.exit(1);
}
