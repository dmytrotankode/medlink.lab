# Medlink-LAB — Лабораторна інформаційна система MedLink (LIS 4.0)

> ТОВ «МедЛінк» (MedLink LLC) © 2026. Модуль «Лабораторія» для веб-МІС MedLink (evomis) та автономний ЛІС-продукт.

Технологічний стек повторює MedLink: **.NET 8 Web API + EF Core**, **Quasar v1.15.3 + Vue 2**, база **SQLite** (схема у стилі evomis, готова до перенесення на PostgreSQL), крос-платформний **коннектор аналізаторів** (.NET 8 Worker Service: ASTM E1394 / HL7 v2 MLLP / текстові протоколи 65 моделей приладів). Вхід користувачів — сервер ідентифікації evomis (`identity-server`, OIDC, клієнт `MisFront`), токен `Authorization: Bearer` і вибір профілю безпеки (`/api/account/*`).

## Склад репозиторію

| Шлях                     | Що це                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| ---------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `src/MedLink.LIS.Core`     | Спільна бібліотека: клінічні правила (каскад норм Simplex, прапорці, delta-check, автоверифікація, reflex, Вестгард, EUCAST, TAT), штрихкоди (Simplex EAN-8, Code128, ZPL, QR), протоколи аналізаторів (ASTM, HL7, текстові), побудовники замовлень для приладів, каталог 64 типів аналізаторів, DTO протоколу коннектора |
| `src/MedLink.LIS.Api`      | REST API ЛІС (ASP.NET Core 8, EF Core SQLite, Swagger), віддає зібраний фронтенд із `wwwroot`                                                                                                                                                                                                                                                                                                                                                                                         |
| `src/MedLink.LIS.Web`      | Фронтенд Quasar CLI v1 + Vue 2 у структурі `evomis/src/App.View`                                                                                                                                                                                                                                                                                                                                                                                                                               |
| `src/MedLink.LabConnector` | Коннектор аналізаторів (служба Windows / systemd), CLI `setup`, локальна сторінка статусу `http://localhost:5088`                                                                                                                                                                                                                                                                                                                                            |
| `installers/labconnector`  | Inno Setup, PowerShell, Linux systemd/deb, Docker, скрипти публікації                                                                                                                                                                                                                                                                                                                                                                                                                             |
| `tests/MedLink.LIS.Tests`  | xUnit: клінічні правила, протоколи, API                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| `tests/protocol_samples`   | Зразки повідомлень ASTM/HL7/FHIR                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| `db/`                      | DDL PostgreSQL для перенесення, довідники, зразкова БД прототипу                                                                                                                                                                                                                                                                                                                                                                                                         |
| `docs/`                    | **ТЗ v4**, реєстр задач, контракт API; `docs/analysis` — архів етапу аналізу (ТЗ v2 замовника, майстер-спека v3, прототипи, скріншоти)                                                                                                                                                                                                                                                                                     |
| `legacy/`                  | Delphi-коннектор AConnectAstm та дамп MySQL Simplex (норми, типи аналізаторів, процедури)                                                                                                                                                                                                                                                                                                                                                                             |
| `tools/legacy_scripts`     | Python-скрипти етапу аналізу (генерація прототипів/документів)                                                                                                                                                                                                                                                                                                                                                                                                     |

## Швидкий старт

```bash
# 0. Сервер ідентифікації, Redis, MailHog, lab-db (docker, лише локально) — див. «Вхід користувачів локально»
docker compose up -d

# 1. Бекенд (створює App_Data/medlink_lis*.db і сідить довідники при першому запуску)
./run.sh            # Windows: .\run.cmd
#    Swagger: http://localhost:5055/swagger   Health: http://localhost:5055/health

# 2. Фронтенд (dev-режим на http://localhost:8082 із проксі /api → :5055)
cd src/MedLink.LIS.Web && npm ci && npm run dev
#    або зібрати в wwwroot API: ./build.sh (Windows: .\build.ps1) → http://localhost:5055

# 3. Тести
dotnet test MedLink.LIS.sln

# 4. Коннектор аналізаторів (на ПК біля приладу)
#    У веб-інтерфейсі: Інтеграції → Аналізатори та коннектори → «Додати коннектор» → ключ інсталяції
dotnet run --project src/MedLink.LabConnector -- setup --server http://lis-server:5055 --install-key <КЛЮЧ>
dotnet run --project src/MedLink.LabConnector -- run
```

Детальні інструкції: `src/MedLink.LIS.Api/README.md`, `src/MedLink.LIS.Web/README.md`, `installers/labconnector/README_UA.md`.

## Вхід користувачів локально

SPA входить через сервер ідентифікації (`oidc-client` 1.7.1, клієнт `MisFront`, `response_type=code` + PKCE,
скоуп `MisFrontScope IdentityApiScope MisApiScope openid offline_access`), після входу `POST /api/account/try-authenticate/`
(один профіль — обирається одразу, кілька — екран вибору → `POST /api/account/authenticate/`). API ЛІС перевіряє
reference-токен через Redis `IDS:*` або introspection клієнтом `MisApiScope`.

Локальна інфраструктура — `docker-compose.yml` (проєкт `medlink-lab`), запуск: `docker compose up -d` у `laboratory/`:

| Сервіс         | Призначення                                                                                                                          |
| -------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| `identity-server`  | сервер ідентифікації, https://localhost:5001                                                                                 |
| `identity-db`      | Postgres сервера ідентифікації                                                                                              |
| `identity-redis`   | Redis, localhost:6390: активні токени `IDS:ACTIVE_TOKEN:*` / `IDS:TOKEN_BY_HASH:*` і кеш користувача API ЛІС |
| `identity-mailhog` | пошта сервера ідентифікації (MailHog)                                                                                  |
| `lab-db`           | Postgres ЛІС (БД `medlink_lis`)                                                                                                          |

Локальна конфігурація сервера ідентифікації — у `docker-compose.yml` (`configs: identity-server-appsettings`). HTTPS-сертифікат
монтується з `${HOME}/.aspnet/https`; перед першим запуском: `dotnet dev-certs https -ep ${HOME}/.aspnet/https/aspnetapp.pfx -p identity-local-cert`.

ЛІС: `./run.sh` → http://localhost:5055; фронтенд у dev-режимі: `npm run dev` → http://localhost:8082.

## Віддалена робота

- **Claude Code (хмара або локально)**: репозиторій містить `CLAUDE.md` і SessionStart-хук `.claude/hooks/session-start.sh`, який ставить .NET 8 та залежності фронтенду; достатньо відкрити сесію на гілці.
- **Docker**: `docker-compose.yml` у корені — лише локальна інфраструктура: вхід (див. вище) і `lab-db` (Postgres 16, порт 5434, БД `medlink_lis`; застосунок ЛІС поки працює на SQLite). API ЛІС запускається `./run.sh`. Коннектор на ПК лабораторії підключається до сервера через `setup --server http://<host>:5055`.

## Документація

- `docs/ТЗ_ЛІС_MedLink_v4.md` — детальне технічне завдання v4 (вимоги, модель даних, API, коннектор, інсталяція, приймання).
- `docs/РЕЄСТР_ЗАДАЧ.md` — задачі, поставлені власником продукту, та їхній статус.
- `docs/API_CONTRACT.md` — контракт REST API, доменної моделі та протоколу коннектора.
