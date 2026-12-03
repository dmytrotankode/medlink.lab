# Розгортання стенда /lab-v2 (гілка fb-login-modes)

Стенд: https://mis.med-one.avowiz.com/lab-v2/ і https://med-one.avowiz.com/lab-v2/. Служба `medlink-lab-v2` (127.0.0.1:5191), PostgreSQL-контейнер `medlink-lab-v2-pg` (127.0.0.1:5444, БД `lis`), каталог `/srv/medlink-lab-v2` (`app/`, `app.env`, `secrets.env`, `pgdata/`).

Документ описує порядок. Нічого з нього не виконується автоматично; пакет готується на ПК у `.deploy/` (у git не комітиться).

## 1. Пакет (збирається на ПК)

| Файл у `.deploy/` | Призначення |
|---|---|
| `v2-app.tgz` | `dotnet publish -r linux-x64 --self-contained false` разом із SPA у `wwwroot` (публічний шлях `/lab-v2/`) |
| `v2-migrations.sql` | ідемпотентний скрипт EF-міграцій 0001..0041 від порожньої БД |
| `stand-login.conf` | drop-in systemd: `Stand__LoginEnabled=true` |
| `lab-v2-subpath.patch` | довідково: зміни підпапки (PathBase у `Program.cs`, `publicPath` у `quasar.conf.js`), уже в гілці |

Збірка (для відтворення):

```bash
cd src/MedLink.LIS.Web
MSYS_NO_PATHCONV=1 MSYS2_ENV_CONV_EXCL="LIS_PUBLIC_PATH;API_BASE;ACCOUNT_API_BASE" \
LIS_PUBLIC_PATH=/lab-v2/ API_BASE=/lab-v2/api/v1/lab ACCOUNT_API_BASE=/lab-v2/api/account \
NODE_OPTIONS=--openssl-legacy-provider npx quasar build
git checkout -- .quasar/artifacts.json .quasar/client-entry.js
cd ../..
# dist/spa -> src/MedLink.LIS.Api/wwwroot (очистити, лишити .gitkeep); у index.html /statics/js/ -> /lab-v2/statics/js/
dotnet publish src/MedLink.LIS.Api/MedLink.LIS.Api.csproj -c Release -r linux-x64 --self-contained false -o .deploy/app
tar -czf .deploy/v2-app.tgz -C .deploy/app .
ConnectionStrings__MigratorConnection="Host=localhost;Database=x;Username=x;Password=x" \
dotnet ef migrations script --idempotent --project src/MedLink.LIS.Api --context LisDbContext \
  --output .deploy/v2-migrations.sql --configuration Release
```

### 1.1. Лише SPA (без перевикладки API)

SPA стенду збирається **тільки** з трьома змінними: `LIS_PUBLIC_PATH=/lab-v2/`, `API_BASE=/lab-v2/api/v1/lab`, `ACCOUNT_API_BASE=/lab-v2/api/account`
(без двох останніх запити йдуть на `/api/...` у корені домену, дають 404, вхід висне на «Не авторизовано»; інцидент 02.12.2026).
Скрипт `tools/deploy/build-spa-lab-v2.ps1` виставляє всі змінні, збирає `dist/spa`, префіксує `/statics/js/` і перевіряє бандли на голі API-шляхи.
Заливка: бекап `wwwroot` у `wwwroot.bak-<мітка>`, заміна лише статичних файлів SPA в `/srv/medlink-lab-v2/app/wwwroot` (dll, `app.env`, `wsi`, `connector*` не чіпати); перезапуск не потрібен.

## 2. Preflight (лише читання)

```bash
K=~/.ssh/medone_ed25519; H=root@94.130.180.117
sha256sum .deploy/v2-app.tgz .deploy/v2-migrations.sql .deploy/stand-login.conf   # звірити з відомими значеннями
ssh -i $K -o BatchMode=yes $H 'uptime; systemctl status medlink-lab-v2 --no-pager | head -5; ls -la /srv/medlink-lab-v2; df -h /srv /tmp | tail -2'
ssh -i $K $H 'docker exec medlink-lab-v2-pg psql -U postgres -d lis -c "select \"MigrationId\" from \"__EFMigrationsHistory\" order by 1 desc limit 5"'
ssh -i $K $H 'docker exec medlink-lab-v2-pg psql -U postgres -d lis -c "\dt" | head -20'
```

Важливо: станом на 2026-11-28 запит до `__EFMigrationsHistory` у БД `lis` повертає «relation does not exist». Скрипт `v2-migrations.sql` ідемпотентний лише відносно журналу міграцій, а не відносно вже наявних таблиць. Якщо `\dt` показує таблиці `lis`-схеми без журналу, застосовувати скрипт НЕ можна (упаде на `CREATE TABLE`); див. розділ «Схема без журналу».

## 3. Бекап

```bash
ssh -i $K $H 'set -e; TS=$(date +%Y%m%d-%H%M%S); mkdir -p /root/lab-v2-backup/$TS
  docker exec medlink-lab-v2-pg pg_dump -U postgres -d lis -Fc > /root/lab-v2-backup/$TS/lis.dump
  cp -a /srv/medlink-lab-v2/app /root/lab-v2-backup/$TS/app
  cp -a /srv/medlink-lab-v2/app.env /root/lab-v2-backup/$TS/app.env
  ls -l /root/lab-v2-backup/$TS; echo $TS > /root/lab-v2-backup/LAST'
```

Дамп і `app.env` містять секрети: права каталогу `0700`, не копіювати з сервера.

## 4. Завантаження пакета

```bash
scp -i $K .deploy/v2-app.tgz .deploy/v2-migrations.sql .deploy/stand-login.conf $H:/tmp/
ssh -i $K $H 'sha256sum /tmp/v2-app.tgz /tmp/v2-migrations.sql /tmp/stand-login.conf'   # збіг з ПК
```

## 5. Зупинка, міграції, розпакування

```bash
ssh -i $K $H 'set -e
  systemctl stop medlink-lab-v2
  docker exec -i medlink-lab-v2-pg psql -v ON_ERROR_STOP=1 -q -U postgres -d lis < /tmp/v2-migrations.sql
  docker exec medlink-lab-v2-pg psql -U postgres -d lis -c "select \"MigrationId\" from \"__EFMigrationsHistory\" order by 1 desc limit 1"   # очікується ..._0041_patient_app
  find /srv/medlink-lab-v2/app -mindepth 1 -delete
  tar -xzf /tmp/v2-app.tgz -C /srv/medlink-lab-v2/app
  chown -R medlinklab:medlinklab /srv/medlink-lab-v2/app'
```

Ролі `lab_app`/`lab_migrator`, права на схему та DEFAULT-и аудиту для `tn_*`/`id_membership*` (ALTER ... SET DEFAULT з `tools/deploy/medlink-lab-v2-install.sh`) уже створені під час першого встановлення стенда; для вже ініціалізованої БД повторювати не потрібно. Якщо БД створюється з нуля, використати розділ відповідного блоку цього скрипта до застосування міграцій і DEFAULT-блок після.

Файл `app.env` і службу не чіпаємо: у ньому вже є `PathBase=/lab-v2`, рядки підключення та секрети. nginx не змінюється.

## 6. Drop-in прямого входу і старт

Прямий вхід вмикається лише змінною середовища служби, не в `appsettings` і не в репозиторії.

```bash
ssh -i $K $H 'set -e
  mkdir -p /etc/systemd/system/medlink-lab-v2.service.d
  install -m 0644 /tmp/stand-login.conf /etc/systemd/system/medlink-lab-v2.service.d/stand-login.conf
  systemctl daemon-reload
  systemctl start medlink-lab-v2
  rm -f /tmp/v2-app.tgz /tmp/v2-migrations.sql /tmp/stand-login.conf'
```

Вміст `stand-login.conf`:

```ini
[Service]
Environment=Stand__LoginEnabled=true
```

Якщо `app.env` уже містить `Stand__LoginEnabled=true`, drop-in лишається безпечним дублем (перемагає `Environment=` у unit-файлі над `EnvironmentFile`).

## 7. Перевірка

```bash
ssh -i $K $H 'for i in $(seq 1 40); do curl -sf -m 3 http://127.0.0.1:5191/lab-v2/health >/dev/null && break; sleep 3; done
  curl -s -m 5 http://127.0.0.1:5191/lab-v2/health; echo
  curl -s -m 5 -o /dev/null -w "stand/users %{http_code}\n" http://127.0.0.1:5191/lab-v2/api/stand/users
  curl -s -m 5 http://127.0.0.1:5191/lab-v2/api/auth/config | head -c 300; echo
  systemctl is-active medlink-lab-v2; journalctl -u medlink-lab-v2 -n 30 --no-pager | grep -i "fail\|error\|exception" | head'
curl -s -o /dev/null -w "mis %{http_code}\n" https://mis.med-one.avowiz.com/lab-v2/
curl -s -o /dev/null -w "root %{http_code}\n" https://med-one.avowiz.com/lab-v2/
curl -s https://med-one.avowiz.com/lab-v2/api/stand/users | head -c 300
```

Очікування: `/health` 200, `/api/stand/users` 200 зі списком користувачів, `auth/config` зі `stubEnabled: true`, сторінка завантажує ресурси з `/lab-v2/`. Відкрити екран входу в браузері й увійти обраною роллю.

## 8. Відкат

Застосовується, якщо старт або перевірка не пройшли.

```bash
ssh -i $K $H 'set -e; TS=$(cat /root/lab-v2-backup/LAST); B=/root/lab-v2-backup/$TS
  systemctl stop medlink-lab-v2
  rm -f /etc/systemd/system/medlink-lab-v2.service.d/stand-login.conf; systemctl daemon-reload
  find /srv/medlink-lab-v2/app -mindepth 1 -delete
  cp -a $B/app/. /srv/medlink-lab-v2/app/
  chown -R medlinklab:medlinklab /srv/medlink-lab-v2/app'
# відновлення БД: лише якщо міграції вже застосовано і треба повернути стан
ssh -i $K $H 'set -e; TS=$(cat /root/lab-v2-backup/LAST); B=/root/lab-v2-backup/$TS
  docker exec medlink-lab-v2-pg psql -U postgres -d postgres -c "DROP DATABASE lis WITH (FORCE)" -c "CREATE DATABASE lis"
  docker exec -i medlink-lab-v2-pg pg_restore -U postgres -d lis --no-owner < $B/lis.dump
  systemctl start medlink-lab-v2'
```

Після `pg_restore` перевірити, що ролі `lab_app`/`lab_migrator` мають права на таблиці (при `--no-owner` власник стає `postgres`): `GRANT ... ON ALL TABLES IN SCHEMA public` за потреби, як у `medlink-lab-v2-install.sh`. Перевірити `/health` як у розділі 7.

## 9. Підсумок двох передеплоїв 03.12.2026 (R1–R4 і F1–F3)

Що з'ясувалось на практиці; джерело — журнал викладок `docs/analysis/STATE_2026-12-02/progress/DEPLOY.md`.

**База й міграції.**
- На стенді БД називається `lis_v3` (контейнер `medlink-lab-v2-pg`), а не `lis`; перед викладкою перевірити назву (`\l`) і підставити її в `pg_dump`/`pg_restore` розділів 3 і 8.
- Нові міграції: `0050_kpi_daily`, `0050_r3_duty_calls`, `0051_r1_clinic_type`, `0060_r4_registration_journals` (перша викладка) і `0052_f1_perf_indexes` (друга). Скрипт `v2-migrations.sql` будувати з зібраної (не `--no-build` зі старої збірки) версії: перший прогін `dotnet ef … --no-build` дав застарілий скрипт без 0052 — звіряти SHA-256 скрипта на ПК і на сервері та наявність `0052` у файлі.
- `0052` переписує `USING`/`WITH CHECK` політик RLS (`ALTER POLICY`, ідемпотентно); після накату перевірити ізоляцію: під `lab_app` без `app.tenant_id` — помилка, чужий тенант — 0 рядків.
- Права на нові таблиці для `lab_app` перевіряти після кожної міграції.

**Старт.** Сідери (`hokl.*`, у т. ч. `hokl.regjournals`, `hokl.f3.*`, історія KPI на 170 тис. рядків) виконуються до початку прослуховування: перший старт після міграцій — 3–7 хв до `/health` 200. Чекати до 10 хв, не перезапускати службу.

**Програми для приладів.** Каталог `Lab__InstallerDir` задається drop-in `/etc/systemd/system/medlink-lab-v2.service.d/installers.conf` (`/srv/medlink-lab-v2/installers`: `catalog.json` і файли пакетів; `sizeBytes` і SHA-256 звіряти з каталогом). Скрипт `tools/deploy/upload-connector-installers.sh` тепер бере файли за записами `catalog.json` і зупиняється, якщо файла немає або `scp` не вдався (раніше `|| true` мовчки пропускав `.tar.gz`, коли не було `.deb`, і викладався лише `.exe`).

**АТС (дзвінок черговому).** Емулятор `/pbx` входить у `tools/MedLink.ExternalSandbox`: після оновлення перезібрати й розгорнути sandbox (`/opt/medlink-external-sandbox`), у `/etc/medlink/external-sandbox.env` додати `Sandbox__Pbx__ApiKey` і `Sandbox__Pbx__RingSeconds`, в `app.env` ЛІС — `Lab__Integrations__Pbx__BaseUrl=http://127.0.0.1:5195/pbx/api/v1`, `Lab__Integrations__Pbx__ApiKey` (той самий ключ), `Lab__Integrations__Pbx__Extension=100`. Без цього `POST /calls/dial` з `method=PBX` повертає `TEL` і пояснення в `error`.

**Пам'ять служби.** Із сідерами ХОКЛ процес використовує ≈830–880 МБ при ліміті 1 ГБ у unit-файлі. Додати drop-in `/etc/systemd/system/medlink-lab-v2.service.d/memory.conf`:

```ini
[Service]
MemoryHigh=900M
MemoryMax=1536M
Environment=DOTNET_gcConcurrent=0
Environment=DOTNET_GCConserveMemory=5
```

`MemoryMax` у drop-in перекриває `MemoryMax=1G` з unit-файлу; перевірити `systemctl show medlink-lab-v2 -p MemoryHigh -p MemoryMax`.

**Підготовка до запису відео: `prepare`, а не `reset`.** Перед записом викликати `POST /stand-console/prepare` (`node tools/demo/hokl-prepare-stand.mjs prepare`, ≈2 с): видаляє тимчасові картки масового надходження, закриває застарілі замовлення, створює свіжі CITO й поточні замовлення, наповнює чергу й журнал за сьогодні. `reset` (повна перебудова історії ХОКЛ) довгий і для підготовки не потрібен; використовувати лише для повернення стенда у вихідний стан.

**Перевірка після викладки.** `/health`; `GET /connector-installers` (2 записи); `GET /duty/current`; `GET /registration-journals`; `GET /analytics/kpi/trends`; час відповіді `GET /orders/{id}` до 0,8 с, `portal/{id}/orders?envelope=1&limit=20` до 1,5 с, `analytics/kpi` ≈2 с (з кешем G1 — менше); лічильник «Критичні» в шапці не більший за 10.

**Відомі відкриті пункти.** Роль «Завідувач лабораторії» не бачить «Аналізатори та коннектори» (матриця прав); дзвінок через АТС з інтерфейсу на стенді не запускався (перевірено лише ендпоїнт sandbox).

## Схема без журналу

Коли БД стенда містить таблиці, а `__EFMigrationsHistory` немає (стан на 2026-11-28), варіанти (рішення за власником стенда):

1. Перестворити БД `lis` із нуля (демо-дані; `DROP DATABASE`, ролі зберігаються) і застосувати `v2-migrations.sql`; потім сід виконує сама служба (`Demo__SeedData`). Дамп з розділу 3 лишається як резерв.
2. Зіставити наявну схему з міграціями, вручну створити журнал і внести записи до останньої фактично застосованої міграції, після чого виконати той самий ідемпотентний скрипт.

Без одного з цих кроків не запускати скрипт на БД з даними.
