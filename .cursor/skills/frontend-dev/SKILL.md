---
name: frontend-dev
description: >-
  MedLink LIS SPA conventions: Quasar 1.15.3, Vue 2, dev server on port 8085,
  Ukrainian text from uk.json through $t(), OIDC via MisFront.
---

# Frontend

- App: `src/MedLink.LIS.Web`. Dev server: `http://localhost:8085`. Do not use port 8080.
- Vue 2 and Quasar 1.15.3 stay. Do not introduce Vue 3.
- Ukrainian UI text lives in `src/i18n/locales/uk.json` and is read as `$t('Area.Key')` in a template or `t('Area.Key', params)` in a script. The module is ours (`src/i18n/index.js`, boot file `i18n`); do not add `vue-i18n` or another npm i18n package.
- The key is a literal, never built from a variable. A Ukrainian literal in a component is a review finding.
- No comments in the template, `<script>`, or `<style>`. No `<!-- -->` blocks and no commented-out markup. Remove the plain comments in a component you are already editing.
- API base is the lab API (`/api/v1/lab`) proxied to `http://localhost:5055`. Account calls use `/api/account`.
- Sign-in is OIDC, authority `https://localhost:5001`, client `MisFront`. Do not restore a header that switches the employee without a token.
- Do not `npm run build` unless the user asked. If `npm run dev` is already running, read that terminal for compile errors.
- Node 22 is required. Node 24 fails in `websocket-driver` (`http_parser`).
