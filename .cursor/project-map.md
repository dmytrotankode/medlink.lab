# Map — branch feedback

| Path | Role |
|---|---|
| `src/MedLink.LIS.Api/Program.cs` | Host, Npgsql, auth, `/health` |
| `src/MedLink.LIS.Api/Configuration/AuthenticationExtensions.cs` | JWT + reference tokens |
| `src/MedLink.LIS.Api/Tenancy` | Tenant and division |
| `src/MedLink.LIS.Api/Data/LisDbContext.cs` | EF context |
| `src/MedLink.LIS.Api/Migrations` | Schema. Read `Up`/`Down` only |
| `src/MedLink.LIS.Api/Controllers` | REST |
| `src/MedLink.LIS.Core` | Rules and protocols, no EF |
| `src/MedLink.Guide` | In-app guide |
| `src/MedLink.LabConnector` | Analyzer worker, port 5088 |
| `src/MedLink.LIS.Web` | SPA, port 8085, OIDC |
| `src/MedLink.LIS.Web/config/envparser.js` | Authority, client, redirect |
| `docker-compose.yml` | identity, redis, lab-db |
| `db/seed` | Embedded catalogs |
| `tests/MedLink.LIS.Tests` | xUnit, `X-Test-User` |
| `README.md` | How to run |

Ports together: LIS API 5055, LIS SPA 8085, identity 5001, Redis 6390, LIS Postgres 5434, evomis API 5051, evomis SPA 8080, connector 5088.
