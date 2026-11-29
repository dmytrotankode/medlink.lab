# Frontend — branch feedback

`src/MedLink.LIS.Web`, Quasar 1.15.3, Vue 2.

- `npm run dev` → http://localhost:8085. `main` used 8080. evomis still uses 8080, so both SPAs can run.
- OIDC boot: `src/boot/oidc.js`. Values: `config/envparser.js`.
- Lab HTTP: `services/labApiService.js`. Account HTTP: `services/accountApiService.js`.
- Menu rights: `utils/menuAccess.js`.
- Guide alias `@guide` → `src/MedLink.Guide.Web`.
- E2E: `tests/e2e`. Real API specs use `X-Test-User` and `npm run e2e:real`, not the browser login.

Do not point this dev server at evomis port 5051.
