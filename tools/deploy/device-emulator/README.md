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
- періодично надсилає контроль якості за лотами контрольних матеріалів стенду (результати потрапляють у ВКЯ);
- періодично надсилає стан приладу з рівнями реагентів (HL7 ESU^U01 з EQU/ISD/INV, ASTM — записи `M|n|DEVSTAT` / `M|n|REAGENT`),
  стан оновлює технічний стан у паспорті обладнання.

Навантаження мале: одна проба на 30 с, контроль раз на 2 год, стан раз на 15 хв; служба обмежена `CPUQuota=10%`, `MemoryMax=128M`.

## Встановлення (координатор, на сервері стенду)

Потрібні: заголовок авторизації адміністратора ЛІС у змінній `LIS_AUTH_HEADER` (не друкується), dotnet SDK 8 для збирання.

```bash
cd <repo>/tools/deploy/device-emulator
REPO=<repo> bash stand-setup.sh publish                         # коннектор linux-x64 → /srv/medlink-lab-v2/connector
LIS_AUTH_HEADER='Authorization: Bearer …' bash stand-setup.sh register    # POST /connectors → installKey → setup
LIS_AUTH_HEADER='Authorization: Bearer …' bash stand-setup.sh analyzers   # прилади → коннектор, 127.0.0.1:47101–47104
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
3. **services** — встановлює й запускає служби.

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
- ВКЯ: нові точки Леві-Дженнінгса за лотами `XN1-24091`, `CCM1-5581`, `CN-P-0521`, `PCU1-21-04`.
- Обладнання → паспорт приладу: технічний стан і рівні реагентів; попередження «Reagent low» у журналі подій.
