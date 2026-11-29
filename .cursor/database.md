# Database — branch feedback

LIS uses PostgreSQL database `lis` on `localhost:5434`. The connection string is `ConnectionStrings:DefaultConnection` in `src/MedLink.LIS.Api/appsettings.json`. Migrator uses `MigratorConnection`. Docker service `lab-db` creates that server.

Do not look for `App_Data/medlink_lis.db`. That file belonged to `main`.

Schema changes are EF migrations in `src/MedLink.LIS.Api/Migrations`. Designer files and `LisDbContextModelSnapshot.cs` are indexes: search, then read the short `Up` method.

Shared evomis test and prod passwords stay in `.cursor/db-connections.md`. They are not the connection for this API.
