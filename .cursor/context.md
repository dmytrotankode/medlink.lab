# MedLink LIS — branch feedback

The laboratory app now has its own PostgreSQL database and its own login. evomis remains the MIS next door. identity-server remains the token issuer. This branch runs a local copy of that issuer in Docker.

## Run
- `docker compose up -d` — identity `https://localhost:5001`, Redis `localhost:6390`, Postgres `lis` on `localhost:5434`.
- `./run.sh` or `.\run.cmd` — API `http://localhost:5055`.
- `cd src/MedLink.LIS.Web && npm run dev` — SPA `http://localhost:8085`.
- `dotnet test MedLink.LIS.sln`.

## Auth
SPA: oidc-client, client `MisFront`, code + PKCE. API: Bearer token, Redis keys `IDS:ACTIVE_TOKEN:*` and `IDS:TOKEN_BY_HASH:*`, introspection client `MisApiScope`. After login the SPA calls `POST /api/account/try-authenticate/`. The tenant comes from the selected employee (`Tenancy/TenantResolutionMiddleware`).

## Data
`LisDbContext` uses Npgsql. Migrations are `src/MedLink.LIS.Api/Migrations/0001` … `0028`. Seed JSON is under `db/seed` and embedded in the API project. `record_state` 2/4 matches evomis.

## Do not follow
`CLAUDE.md` on this branch still says the module has no users and uses a document that is not in the tree. `README.md` and the code are the source for how this branch runs.
