import { defineConfig } from 'orval';

/**
 * Generates the API client from the running backend's OpenAPI document.
 *
 * Run `npm run api` with the backend listening on http://localhost:5122.
 *
 * - `tags-split` gives one service per endpoint group (`ProductsService`, `UsersService`, ...),
 *   so a lazy route only pulls in the operations it uses.
 * - `retrievalClient: 'httpClient'` emits one shape per operation: a service method returning an
 *   `Observable`, which reads wrap in `rxResource`. The `httpResource` alternative is deliberately
 *   not emitted — see `docs/API-CLIENT.md` § "Why no generated `httpResource`".
 */
export default defineConfig({
  kuyumsmart: {
    input: {
      target: 'http://localhost:5122/openapi/v1.json',
    },
    output: {
      mode: 'tags-split',
      target: './src/app/core/api/api.ts',
      schemas: './src/app/core/api/models',
      client: 'angular',
      // `clean` wipes the whole target folder, and the retired `api-client.ts` still lives there
      // while its last call sites are being moved over. Turn it on the day that file goes, so
      // stale generated files can't linger.
      clean: false,
      formatter: 'prettier',
      override: {
        angular: {
          retrievalClient: 'httpClient',
        },
      },
    },
  },
});
