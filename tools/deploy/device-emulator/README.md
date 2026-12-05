# Емулятори приладів і коннектор на стенді ЛІС /lab-v2

Обмін на стенді йде тим самим шляхом, що й у лабораторії: **прилад → коннектор → ЛІС**. Замість живого приладу працює
емулятор — команда коннектора `simulate-device`. Він говорить справжнім протоколом по TCP:

| Профіль | Прилад | Протокол | Замовлення | Прилад на стенді |
|---|---|---|---|---|
| `sysmex-xn` | Sysmex XN-1000 (гематологія) | ASTM E1381/E1394 | запит за штрихкодом (Q → O-26=Q) | `SYSMEX-XN-1` |
| `mindray-bs` | Mindray BS-240 (біохімія) | HL7 2.3.1 / MLLP | запит QRY^Q02 → QCK^Q02 + DSR^Q03 | `MINDRAY_BS240` |
| `coag-ca600` | коагулометр (Sysmex CA-600 / Zonci XL1000e) | ASTM | пакет замовлень від ЛІС | `ZONCI_XL1000E` |
| `cobas-e411` | Roche cobas e 411 (імунохімія) | ASTM | пакет замовлень від ЛІС | `COBAS_E411` |

Що робить емулятор:
- приймає замовлення (запит за штрихкодом або пакет від ЛІС) і повертає правдоподібні результати за каналами приладу
  (здебільшого в межах норми, зрідка з прапорцями L/H);
- проводить контроль якості лотами, зареєстрованими в ЛІС для цього приладу (`--qc-lots lis`, `GET /connector/qc/materials`),
  у години лабораторії (`--qc-at 07:40,13:40`, Europe/Kyiv); один прилад організації на добу (ротація `--qc-fail-rota I/K`)
  навмисно провалює ранковий контроль (1_3s, ±3,6 SD) — прилад блокується до розбору;
- розрахункові індекси гематології (MCV, MCH, MCHC) не надсилає — їх рахує ЛІС (`--send-derived` — як справжній XN);
- періодично надсилає стан приладу з рівнями реагентів (HL7 ESU^U01 з EQU/ISD/INV, ASTM — записи `M|n|DEVSTAT` / `M|n|REAGENT`),
  стан оновлює технічний стан у паспорті обладнання.

Навантаження мале: одна проба на 30 с, контроль двічі на добу, стан раз на 15 хв; служба обмежена `CPUQuota=10%`, `MemoryMax=128M`.

## Встановлення (координатор, на сервері стенду)

Потрібні: заголовок авторизації адміністратора ЛІС у змінній `LIS_AUTH_HEADER` (не друкується), dotnet SDK 8 для збирання.

```bash
cd <repo>/tools/deploy/device-emulator
REPO=<repo> bash stand-setup.sh publish                         # коннектор linux-x64 → /srv/medlink-lab-v2/connector
LIS_AUTH_HEADER='Authorization: Bearer …' bash stand-setup.sh register    # POST /connectors → installKey → setup
LIS_AUTH_HEADER='Authorization: Bearer …' bash stand-setup.sh analyzers   # прилади → коннектор, 127.0.0.1:47101–47104
bash stand-setup.sh emuenv                                       # аргументи емуляторів: id приладу з бази, лоти ВКЯ з ЛІС, розклад, файл команд
bash stand-setup.sh services                                     # systemd: medlink-lab-connector-v2, medlink-device-emulator@<профіль>
bash stand-setup.sh status
```

Сторінка стану коннектора — `127.0.0.1:$STATUS_PORT` (типово 5196; 5193 на сервері стенду зайнятий іншою службою).
Тіло запиту `PUT /analyzers/{id}` формує `analyzer_req.py` (окремий файл: JSON відповіді `GET /analyzers` іде йому в stdin).

### Демо-організація ХОКЛ

Окремий коннектор (засіяна PENDING-інсталяція «Коннектор ургентної лабораторії») і три емулятори: OKL-HEMA ← `sysmex-xn` (47111),
OKL-COAG ← `coag-ca600` (47113), OKL-COBAS-E402 ← `cobas-e411` (47114); сторінка стану — 5197. Карти каналів засіває сідер ХОКЛ.

```bash
LIS_AUTH_HEADER='…адміністратор ХОКЛ…' bash stand-setup-hokl.sh register    # ключ інсталяції з бази → setup, дані в connector-data-hokl
LIS_AUTH_HEADER='…адміністратор ХОКЛ…' bash stand-setup-hokl.sh analyzers
bash stand-setup-hokl.sh emuenv        # як у КДЛ, прилади ХОКЛ за tenant_id; файли команд hokl-<профіль>.cmd
bash stand-setup-hokl.sh services      # medlink-lab-connector-v2-hokl, medlink-device-emulator-hokl@<профіль>
bash stand-setup-hokl.sh status
```

Що відбувається на кроках:
1. **register** — створює інсталяцію коннектора `POST /api/v1/lab/connectors` (відповідь містить `installKey`) і виконує
   `MedLink.LabConnector setup --server http://127.0.0.1:5191/lab-v2 --install-key <installKey>`. Коннектор отримує ключ API
   (`X-MedLink-ApiKey`), який зберігається лише у `/srv/medlink-lab-v2/connector-data/appsettings.local.json` (0600).
   Замість нової інсталяції можна взяти наявну демо-інсталяцію зі статусом PENDING (ключ видно в розділі «Аналізатори → Коннектори»).
2. **analyzers** — для кожного профілю `PUT /api/v1/lab/analyzers/{id}`: `connectorId` = цей коннектор, `connectionMode=TCP`,
   `tcpHost=127.0.0.1`, `tcpPort=4710x`, `isTcpServer=false` (емулятор слухає, коннектор підключається), `autoQueryOrders`
   = `true` для профілів із запитом і `false` для пакетного завантаження (тоді коннектор сам вичитує чергу `connector/orders/pending`).
   Пише `/etc/medlink/device-emulator-<профіль>.env`.
3. **emuenv** — переписує `EMU_ARGS` у env-файлах: `--lis-feed`/`--lis-data` з даними коннектора, `--analyzer-id` (з бази
   через `docker exec $PG_CONTAINER psql`), `--qc-lots lis`, `--qc-at $QC_AT --qc-tz Europe/Kyiv`, `--qc-fail-rota i/n`,
   `--control-file $CONTROL_DIR/<організація>-<профіль>.cmd`. Після кроку — перезапуск служб емуляторів.
4. **services** — встановлює й запускає служби.

### Файл команд емулятора

Каталог `/var/lib/medlink-device-emulator` (створює `emuenv`). Рядок у файлі `<організація>-<профіль>.cmd` виконується після
збереження файлу (емулятор перевіряє час зміни раз на 2 с; вміст на момент запуску служби ігнорується):

| Команда | Дія |
|---|---|
| `qc-now` | контроль усіх рівнів зараз |
| `qc-fail` | наступний контроль — провал 1_3s |
| `offline [хв]` | прилад без зв'язку (типово 10 хв) |
| `online` | повернути на зв'язок |
| `sample-error [N]` | N наступних проб — помилка (згусток), без результатів |
| `status-error [текст]` | стан приладу — помилка |

```bash
echo "offline 15" | sudo tee /var/lib/medlink-device-emulator/hokl-sysmex-xn.cmd
```

Профілі із запитом за штрихкодом беруть «завантажені пробірки» з черги ЛІС (`--lis-feed <data-dir коннектора> --analyzer-id <id>`,
лише штрихкоди; склад замовлення прилад отримує протоколом від коннектора).

## Ручний запуск (для налагодження)

```bash
MedLink.LabConnector simulate-device --profile sysmex-xn --listen 47101 --barcodes 1026004819,1026004820 --run-sec 5
MedLink.LabConnector simulate-device --profile mindray-bs --connect 127.0.0.1:5600 --qc-min 1 --status-min 1
```

## Що перевірити на стенді

- «Аналізатори»: прилади з коннектором — «На зв'язку», решта — «Не на зв'язку»; журнал обміну приладу заповнюється.
- Картка коннектора → «Журнал»: записи сесій приладів і відправки результатів.
- Робочий лист: результати від приладу (фільтр `resultSource=ANALYZER`), автоверифікація в журналі аудиту з `source=ANALYZER`.
- ВКЯ: нові точки Леві-Дженнінгса за лотами організації (КДЛ — `XN1-24091`, `CCM1-5581`, `CN-P-0521`, `PCU1-21-04`;
  ХОКЛ — `HM1-26111`, `CG1-26111`, `IM1-26111` тощо), без відхилень «Лот ВКЯ не знайдено»; у добу провалу — блокування приладу.
- Обладнання → паспорт приладу: технічний стан і рівні реагентів; попередження «Reagent low» у журналі подій.
