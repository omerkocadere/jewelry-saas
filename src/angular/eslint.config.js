// @ts-check
const eslint = require('@eslint/js');
const { defineConfig } = require('eslint/config');
const tseslint = require('typescript-eslint');
const angular = require('angular-eslint');

module.exports = defineConfig([
  {
    // Generated from the backend's OpenAPI document and rewritten wholesale on every contract
    // change. Style rules have nothing to enforce in code nobody edits.
    ignores: ['src/app/core/api/**'],
  },
  {
    files: ['**/*.ts'],
    extends: [
      eslint.configs.recommended,
      tseslint.configs.recommended,
      tseslint.configs.stylistic,
      angular.configs.tsRecommended,
    ],
    processor: angular.processInlineTemplates,
    // Type information, for `no-deprecated` alone: it is the only rule here that needs it.
    languageOptions: {
      parserOptions: { projectService: true, tsconfigRootDir: __dirname },
    },
    rules: {
      // A library marks what it is about to remove with `@deprecated`, and nothing else reads that tag
      // — the build compiles a deprecated import without a word. PrimeNG 22 deprecated MultiSelect
      // and it sat in two screens until someone went looking. Templates are out of this rule's reach:
      // a deprecated *input* such as `pButton [loading]` still needs a reviewer.
      '@typescript-eslint/no-deprecated': 'error',
      // `resource.value()` THROWS while the resource is in an error state — Angular 22 raises
      // `ResourceValueError` from inside the value computed, so a `??` or `?.` after it is dead code
      // and the throw lands in change detection, taking the whole view down rather than one cell.
      // `defaultValue` does not save it either; only `hasValue()` and `snapshot()` are safe reads.
      //
      // Sixteen call sites in this repo got this wrong while thirty got it right, with the rule
      // written out in a comment in five of them. It is not a knowledge problem: nothing at the call
      // site says `value()` can throw, because every other signal read in Angular is total. So the
      // reminder goes here, where it fires before the code is ever run.
      //
      // Signal Forms also has a `.value()`, and its shape (`field().value() ?? {}`) does not match
      // either selector — measured, zero false positives across the app.
      'no-restricted-syntax': [
        'error',
        {
          selector:
            "LogicalExpression[operator='??'] > CallExpression.left[callee.property.name='value']",
          message:
            'resource.value() throws in the error state, so this ?? never runs. Use valueOr(resource, fallback) from @core/utils/resource-value, or guard with hasValue().',
        },
        {
          // `maybeResource()?.value() ?? x` — the same dead fallback behind an optional chain, which
          // the selector above cannot see because `??`'s left is then a ChainExpression.
          selector:
            "LogicalExpression[operator='??'] > ChainExpression.left CallExpression[callee.property.name='value']",
          message:
            'resource.value() throws in the error state, so this ?? never runs. Use valueOr(resource, fallback) from @core/utils/resource-value, or guard with hasValue().',
        },
        {
          selector:
            "MemberExpression[optional=true][object.type='CallExpression'][object.callee.property.name='value']",
          message:
            'resource.value() throws in the error state, so this ?. never runs. Use valueOr(resource, fallback) from @core/utils/resource-value, or guard with hasValue().',
        },
      ],
      // Orval (8.31+) writes `core/api/index.ts`, re-exporting every generated service, and cannot be
      // told not to: `indexFiles: false` also drops `core/api/models/index.ts`, which every type import
      // goes through. One `import { X } from '@core/api'` pulls all of them into that chunk — the barrel
      // landmine in .claude/rules/frontend.md, which no build or type check reports.
      'no-restricted-imports': [
        'error',
        {
          paths: ['@core/api', '@core/api/index'].map((name) => ({
            name,
            message:
              'This barrel re-exports every generated service. Import the service from @core/api/{tag}/{tag}.service and types from @core/api/models.',
          })),
        },
      ],
      // The tenant has one name: the jeweler's business is a tenant, its branch a store, and no name
      // calls the tenant a shop — `shopId` beside `storeId` reads as a mix-up even when it is not one.
      // What never meant the tenant passes: ikas's web shop (`IkasShop…`, `webShop`), a workshop card
      // (atölye) and shopping. Quoted names (an i18n key in a spec) are text, not names. The backend's
      // half is `TenantVocabularyTests`.
      '@typescript-eslint/naming-convention': [
        'error',
        {
          selector: 'default',
          format: null,
          custom: {
            regex:
              '(?<![Ww][Oo][Rr][Kk]|[Ww][Ee][Bb]|[Ii][Kk][Aa][Ss])[Ss][Hh][Oo][Pp](?![Pp][Ii][Nn][Gg])',
            match: false,
          },
        },
        { selector: 'default', modifiers: ['requiresQuotes'], format: null },
      ],
      '@angular-eslint/directive-selector': [
        'error',
        {
          type: 'attribute',
          prefix: 'app',
          style: 'camelCase',
        },
      ],
      '@angular-eslint/component-selector': [
        'error',
        {
          type: 'element',
          prefix: 'app',
          style: 'kebab-case',
        },
      ],
    },
  },
  {
    files: ['**/*.html'],
    extends: [angular.configs.templateRecommended, angular.configs.templateAccessibility],
    rules: {
      // A page list's table is fitted to the screen (`appViewportFit`, `@core/ui`) so its sideways
      // scrollbar stays in reach; one inside a drawer, a tab or a widget says why it is not, in
      // `data-no-viewport-fit="…"`. Without a rule a new list would quietly be the one that is not.
      'no-restricted-syntax': [
        'error',
        {
          selector:
            "Element[name='p-table']:has(BoundAttribute[name='appTableState']):not(:has(BoundAttribute[name='appViewportFit'])):not(:has(TextAttribute[name='data-no-viewport-fit']))",
          message:
            'A p-table with appTableState takes appViewportFit (see .claude/rules/frontend.md), or data-no-viewport-fit="why this table is not a page list".',
        },
      ],
    },
  },
]);
