# MedLink LIS 4.0 — Контракт API, доменна модель та протокол коннектора

Цей документ є єдиним джерелом правди для паралельної розробки бекенду (`src/MedLink.LIS.Api`),
коннектора (`src/MedLink.LabConnector`) та фронтенду (`src/MedLink.LIS.Web`). Усі команди
працюють строго за ним. Зміни контракту вносяться лише сюди.

> **Лінія `fb-integration` (28.11.2026).** Розд. 0–16 описують `claude/rb-wave-merge`; для `fb-integration` чинний розд. 17 цього файлу: права `lab.*` → ключі `ApplicationOperations`, міграції `0029`–`0041`, ендпоїнти, яких немає, і нові таблиці; застосунок пацієнта (PIS), етап B — п. 17.8.

## 0. Загальні угоди

| Тема | Рішення |
|---|---|
| Базовий URL | `/api/v1/lab` (REST, JSON, camelCase) |
| Автентифікація користувачів | Лише токен сервера ідентифікації MedLink: `Authorization: Bearer <токен>` (JWT або reference-токен, перевірка через Redis `IDS:ACTIVE_TOKEN:*`/`IDS:TOKEN_BY_HASH:*` або introspection клієнтом `MisApiScope`), далі вибір профілю безпеки: `POST /api/account/try-authenticate/` (один профіль — обирається одразу), `POST /api/account/authenticate/`, `GET /api/account/info`, `GET /api/account/logout/`. Поточний співробітник — співробітник обраного профілю. Без токена — 401, без профілю — 403 (ProblemDetails українською). Заголовок `X-MedLink-Employee-Id`, співробітник за замовчуванням і режими без входу не підтримуються |
| Способи входу | Задаються конфігурацією сервера (розд. «Способи входу `/api/auth/*`»): MedLink OIDC (`Oidc:Enabled`, клієнт `MisFront`, код авторизації + PKCE) і заглушка стенда (`Stand:LoginEnabled=true`, лише стенд; токен видає сам застосунок). Публічні: `/health`, `/verify/*`, `/api/auth/config`, `/api/auth/config.js`, `/connector/*` (ключ коннектора), `/portal/*` (кабінет — за кодом доступу, розд. 2.10), `/partner/*` (ключ порталу), `/queue/public/*` (кіоск і табло) |
| Безпека за замовчуванням | Усі ендпоінти, крім публічних, вимагають токена і профілю. CORS — лише джерела з `Cors:AllowedOrigins`; порожній перелік поза Development — крос-доменні запити заборонені (SPA з того самого домену CORS не потребує). Відкриті заголовки: `Content-Disposition` та ін. Змінні стенда — README, розд. «Безпечна конфігурація стенда» |
| `GET /api/auth/config` | Публічно, без секретів: `basePath`, `stubEnabled`, `medlink { enabled, authority, clientId, scope }`, `bridgeEnabled`, `shellHints` (підписи умовної оболонки МедЛінк; вимкнення `LIS_SHELL_HINTS=0` або `Lab:ShellHints=false`) (розд. «Способи входу `/api/auth/*`»); `config.js` — те саме для SPA до старту |
| Автентифікація коннектора | Заголовок `X-MedLink-ApiKey: <apiKey>` (технічний ключ інсталяції, видається при реєстрації; це не користувацька авторизація, а ідентифікація пристрою) |
| Права і ролі | Права — операції (`ApplicationOperations`) профілю безпеки MedLink (`sys_profile`, `sys_user_profile`; сід `db/seed/security.json`, каталог `PermissionCatalog`); перевірка — `[OperationRight]` / `RolePolicy.Require` → 403 українською. Ролі лабораторії `LAB_ADMIN`, `LAB_DOCTOR`, `LAB_TECHNICIAN`, `PATHOLOGIST`, `HISTOTECHNICIAN`, `SENIOR_NURSE`, `COURIER`, `LOGISTICS_MAN`, `PATHOLOGY_REGISTRAR`, `FINANCIER`, `PHLEBOTOMIST`, `REGISTRAR`, `LAB_HEAD`, `QUALITY_MANAGER`, `BACTERIOLOGIST`, `AUDITOR` (16 ролей `labRoles`) — для UI й аудиту; співробітнику призначаються з профілю (`Integrations:MedLink:ProfileRoles`). Де нижче перелічено ролі, яким дозволено дію, — це набір операцій відповідних профілів. Читання (GET) дії з `[OperationRight]` вирішують лише права профілю; для дій без права операції діє рольова політика `[LabRead]` (за роллю ЛІС співробітника) |
| Мультитенантність | Тенант ЛІС = організація MedLink (`tn_tenant.id = org_organization.id`), визначається обраним профілем. Таблиці ЛІС містять `tenant_id`; ізоляція рядків — RLS PostgreSQL за `app.tenant_id` (встановлює `TenantSessionInterceptor`); застосунок працює під роллю `lab_app`, міграції — під `lab_migrator`. Деталі — `docs/TENANCY_PLAN.md`, `docs/ДРУГА_ВЕРСІЯ.md` |
| Ідентифікатори | GUID у вигляді рядка (`"018f4a12-..."`). Довідники з `int` id |
| Дати | ISO 8601 UTC (`2026-10-07T08:15:00Z`) |
| Пагінація | `?page=1&pageSize=50&sort=field&dir=asc` → `{ "items": [...], "total": 1234, "page": 1, "pageSize": 50 }` |
| Помилки | RFC 7807 ProblemDetails: `{ "type", "title", "status", "detail", "errors": {field: [..]}, "lang" }`. Мова повідомлень (FR-TND-011) — за заголовком `Accept-Language` (`en`, `en-US,en;q=0.9` → англійська; усе інше, зокрема відсутній заголовок, → українська). Для англійської відомі повідомлення (основні помилки валідації, «не знайдено», конфлікти, помилки БД) перекладаються, а український оригінал лишається в `titleUk`/`detailUk` для техперсоналу; повідомлення без перекладу залишаються українською. Веб-клієнт підставляє `Accept-Language` з мови інтерфейсу |
| Мова фіксованих текстів у даних | Той самий `Accept-Language` діє на тексти, які формує сервер у тілі успішних відповідей (ТЗ 37.3): `GET/POST /fleet/checks*` — `items[].recommendation`, типова й демо-назва звірки, `report.csv`, `/fleet/passport` (бланк en); `GET /local-users` і `/api/auth/local/policy` — `policy.rules`; повідомлення `/api/auth/local/login\|change-password`; `GET /ehealth/session` — `label`, `detail`; `GET /gateway/status` — `label`; `GET /migration/terralab/catalog` — `title/source/target/notMigrated`, звіт міграції — `report[].reason`; `GET /support/bots` — `channels[].hint`. Коди (`status`, `state`, `action`) не змінюються; збережені в БД тексти лишаються українськими й перекладаються лише у відповіді; дані користувача (назви приладів, примітки) не перекладаються **У лінії `fb-integration` (пакет 3.11) переклад даних не реалізовано** — діє лише рядок «Помилки» (`ApiMessages`, `ApiMessagesExtra`; ТЗ 37.5) |
| Аудит | Кожна мутація пише `lab_audit_log` (userId, action, entity, entityId, before, after, at, ip) |
| Локаль | Усі тексти UI українською. Серверні повідомлення помилок українською |
| БД | EF Core 8 + **PostgreSQL** (єдина СУБД; схеми `lab` — таблиці ЛІС, `guide` — «Інструкції», `public` — evomis, лише читання). Схема — лише міграції EF Core (`src/MedLink.LIS.Api/Migrations`, `dotnet-ef database update`); сід — з `db/seed/*.json`. Тести — на PostgreSQL (у т.ч. `bash tools/deploy/pg-test-on-server.sh`). Іменування та службові колонки — як в evomis: `snake_case`, ключі `uuid`, `created_on`, `created_by uuid`, `modified_on`, `modified_by uuid`, `record_state` (2 — активний, 4 — видалений). DDL PostgreSQL генерується з моделі: `db/postgres/medlink_lis_schema.sql` (ТЗ, розд. 20.2.7) |
| Сутності MedLink | Мінімальна підмножина таблиць evomis у тій самій структурі ([MedLink]): `cmn_enum_record`, `cmn_person`, `org_organization`, `org_department`, `org_employee`, `mis_patient_card` ([MedLink+]: латинізація ПІБ), `ehe_service_catalog_service`, `org_organization_service`, `ehe_incoming_medical_referral`, `mis_diagnostic_report`. Лабораторні атрибути — у [ЛІС] `lab_employee_settings`, `lab_department_settings`. Відповідність сутностей — ТЗ, розд. 20.2.3 |
| Статика | API віддає зібраний фронтенд із `wwwroot/` та SPA fallback на `index.html` для не-`/api` шляхів |
| Swagger | `/swagger` |
| Health | `GET /health` → `{status:"Healthy", db:"ok", version:"4.0.0"}` |

## 1. Доменна модель (сутності та статуси)

### 1.1. Довідники
- `LabBiomaterialType {id:int, code, name, defaultContainer?, stabilityHours, temperatureRegime, isActive}`
- `LabTubeType {id:int, code, name, colorCode(#hex), anticoagulant?, volumeMl, orderOfDrawIndex, inversionsCount, isActive}`
- `LabMethodType {id:int, code, name, isActive}` — 46 методик із Simplex
- `LabAnalyzerType {id:int, code, name, manufacturer?, category(HEMATOLOGY|BIOCHEM|IMMUNO|COAG|URINE|BLOODGAS|OTHER), exchType(ASTM|ASTM_ASK|ASTM2|HL7|TEXT|HUMA5L|UC1000|CYAN|JUNIOR|IRIS|RAPID|FUJI|TXT), bopBase64?, eopBase64?, controlSum:bool, sleepMs:int, fullText:bool, orderTemplate(code of builder), isActive}` — 65 профілів із `ac_analyzer_type` Simplex
- `LabTestDefinition {id:string, code, name, shortName?, loincCode?, unit, decimalPlaces, resultType(NUMERIC|TEXT|DROPDOWN|CALCULATED), dropdownOptions[]?, formula?, category, biomaterialTypeId, methodId?, deltaCheckMaxPct?, deltaCheckHours (72), requiresManualVerification:bool, isQcTracked:bool, isActive}`
- `LabTestProfile {id, code, name, category, turnaroundHours, fastingRequired, price, isActive, items:[{testId, displayOrder, isRequired}]}` — «Довідник послуг»
- `LabReferenceLayer` — **каскад норм Simplex** (`dct_service_lab_norm` + `dct_service_lab_nv` + `dct_service_lab_attribute`):
  `{id, testId, testCode, methodCode, methodName, layerType(BASELINE|DEMOGRAPHIC|CLINICAL_ICD10|MENSTRUAL_PHASE|PREGNANCY), priorityOrder(10|40|60|80|100), normName, gender(M|F|ANY), isGender, ageUnit(DAYS|MONTHS|YEARS), ageFrom, ageTo, isAge, isMenstrualPhase, menstrualPhase?, isPregnancy, pregnancyWeekFrom?, pregnancyWeekTo?, icd10Code?, normLow?, normHigh?, critLow?, critHigh?, normText?, unit, deltaCheckMaxPct, analyzerCode? (norm_code — код показника на приладі), dilution?, isActive}`
- `LabReflexRule {id, triggerTestCode, conditionOperator(<,<=,>,>=,==,OUT_OF_RANGE,CRITICAL), thresholdValue?, reflexTestCode, autoApprove, requiresSameSample:bool, description, isActive}`
- `LabQcMaterial {id, analyzerId, name, level(LEVEL_1_LOW|LEVEL_2_NORMAL|LEVEL_3_HIGH), lotNumber, manufacturer, expiryDate, openedAt?, isActive, targets:[{testCode, targetMean, targetSd, unit, teaPct?}]}`
- Мікробіологія: `LabMicroOrganism`, `LabAntibiotic`, `LabEucastBreakpoint` (як у `db/postgres/02_*.sql`)

### 1.2. Робочий процес
- `LabOrder {id, orderNumber, patientId, patient:{...}, doctorId?, departmentId?, orderDatetime, status, isUrgentCito, ehealthReferralId?, clinicalNotes?, totalPrice, createdById, samples[], tests[]}`
  Статуси: `NEW → COLLECTED → IN_TRANSIT → RECEIVED → IN_PROGRESS → COMPLETED → RELEASED`; термінальні `CANCELLED`, `REJECTED`. Поки в замовленні є пробірки `PENDING` (замовлення не скасоване, не відхилене й не видане), `allowedActions` замовлення і `GET /orders/{id}/transitions` містять дію `COLLECT` (`toStatus = null`) — навіть після приймання перших пробірок.
- `LabOrderSample {id, orderId, barcode, tubeTypeId, biomaterialTypeId, status, collectedAt?, collectedById?, receivedAt?, isHemolyzed, isLipemic, isIcteric, isClotted, isInsufficientVolume, rejectReason?}`
  Статуси: `PENDING, COLLECTED, IN_TRANSIT, RECEIVED, PROCESSING, STORED, DISPOSED, REJECTED`.
  Штрихкод: 8 цифр за алгоритмом Simplex `gen_lab_tube_barcode` (лічильник → 7 цифр, перша `0`→`1`, контрольна EAN-8). Друк Code128.
- `LabOrderTest {id, orderId, sampleId?, profileId?, testId, testCode, testName, status, assignedAnalyzerId?, isReflex, reflexFromTestId?}`
  Статуси: `PENDING, IN_ANALYSIS, RESULTED, NEEDS_REVIEW, AUTO_VERIFIED, VERIFIED, REJECTED, RERUN`.
- `LabTestResult {id, orderTestId, numericValue?, stringValue?, unit, normLow?, normHigh?, critLow?, critHigh?, referenceDisplay, flag(NORMAL|LOW|HIGH|CRIT_LOW|CRIT_HIGH|ABNORMAL|NONE), appliedLayerId?, deltaPercent?, deltaAlert, previousValue?, previousAt?, analyzerId?, analyzerFlags?, rawMessageId?, isCorrected, instrumentValue?, isAutoVerified, verifiedById?, verifiedAt?, verificationComment?, operatorComment?, enteredById?, enteredAt, version}` — історія змін у `lab_result_history`.
- `LabPanicCall {id, resultId, orderId, patientName, testCode, value, doctorNotifiedName, phone, department?, readbackConfirmed, notifiedById, notifiedAt, comments?}`
- `LabWorklistBatch {id, batchCode, analyzerId?, status(OPEN|SENT|COMPLETED), items[orderTestId]}`
- `LabQcResult {id, qcMaterialId, testCode, measuredValue, zScore, violatedRules[], isWarning, isRejection, lockoutEnforced, resolvedById?, resolvedAt?, resolutionAction?, runAt, operatorId}`
- `LabAnalyzerLockout {id, analyzerId, testCode?, reason, startedAt, resolvedAt?, resolvedById?, action?}`
- `LabSampleLogistics` + items, `LabArchiveRack`, `LabArchiveCell`, `LabReagentLot`, `LabCultureOrder`, `LabIsolate`, `LabSusceptibilityResult` — як у `db/postgres`.
- Інтеграція: `MisPatientCard`, `OrgEmployee`, `OrgDepartment`, `EheReferral`, `MisDiagnosticReport` — локальні копії/заглушки сутностей evomis (у складі МІС замінюються на реальні таблиці).
- Коннектор: `LabConnectorInstallation {id, name, hostName?, version?, installKey (одноразовий), apiKeyHash, status(PENDING|ACTIVE|OFFLINE|DISABLED), lastHeartbeatAt?, bufferedCount, createdAt}`,
  `LabAnalyzer {id, code, name, analyzerTypeId, connectorId?, departmentId?, connectionMode(TCP|COM|FILE), tcpHost?, tcpPort?, isTcpServer, comPort?, baudRate, parity(None|Even|Odd|Mark|Space), dataBits, stopBits(One|OneAndHalf|Two), flowControl(None|XonXoff|Hardware), filePath?, autoQueryOrders, isActive, isOnline, lastMessageAt?, lastError?, parameterMap:[{analyzerCode, testCode, factor, offset, unitOverride?}]}`,
  `LabAnalyzerMessage {id, analyzerId, direction(IN|OUT), protocol, rawText, parsedOk, receivedAt, resultsCount, error?}` — журнал обміну.
- Пацієнтський портал: `PatientNotification {id, patientId, channel(SMS|EMAIL|PUSH|VIBER), payload, sentAt, status}` (відправка — заглушка з журналом).

### 1.3. Правила обчислень (реалізуються у `MedLink.LIS.Core`)
- **Каскад норм** `NormsCascadeResolver.Resolve(layers, ctx{gender, ageDays, isPregnant, pregnancyWeek, menstrualPhase, icd10, methodCode})`: шари сортуються за `priorityOrder desc`; перший, що співпав, перемагає; BASELINE завжди співпадає; повертає `auditTrace`. Вік порівнюється у днях (`DAYS`=1, `MONTHS`=30.4375, `YEARS`=365.25).
- **Прапорець**: `v<=critLow→CRIT_LOW; v>=critHigh→CRIT_HIGH; v<normLow→LOW; v>normHigh→HIGH; інакше NORMAL`. Текстовий результат: збіг із `normText` → NORMAL, інакше ABNORMAL.
- **Delta-check**: попередній результат того ж тесту того ж пацієнта за `deltaCheckHours`; `|Δ%| > deltaCheckMaxPct` → `deltaAlert=true`, статус `NEEDS_REVIEW`.
- **Автоверифікація** (`AutoVerificationEngine`): результат → `AUTO_VERIFIED`, якщо одночасно: `flag==NORMAL`, немає прапорців приладу (`analyzerFlags` порожній або `N`), `deltaAlert==false`, `test.requiresManualVerification==false`, активного lockout на аналізаторі/тесті немає. Критичне значення завжди блокує.
- **Reflex**: після збереження результату перевіряються правила; створюється `LabOrderTest {isReflex=true}` з причиною у аудиті; якщо потрібен інший біоматеріал (`requiresSameSample=false`) — тест створюється зі статусом `PENDING` і позначкою для підтвердження лаборантом.
- **Westgard** (`WestgardEvaluator`, вікно — останні 10 точок одного матеріалу+тесту, z=(x−mean)/sd):
  `1_2s` (warning), `1_3s`, `2_2s` (дві поспіль по один бік >2s), `R_4s` (різниця двох поспіль >4s), `4_1s` (чотири поспіль по один бік >1s), `10_x` (десять поспіль по один бік від mean). Rejection-правила `1_3s, 2_2s, R_4s, 4_1s, 10_x` → `lockoutEnforced=true` та створення `LabAnalyzerLockout` для (analyzerId, testCode). Статистика серії: N, mean, SD, CV%, bias%.
- **Lockout**: поки активний lockout — результати цього аналізатора/тесту не автоверифікуються і не можуть бути `VERIFIED` без явного `override` із коментарем.
- **TAT**: етапи `order→collected→received→resulted→verified→released`, хвилини між ними, медіана/P90 за профілями та CITO.

## 2. REST API (користувацька частина)

### 2.1. Контекст користувача (співробітник обраного профілю)
| Метод | Шлях | Тіло/параметри | Відповідь |
|---|---|---|---|
| GET | `/context/me` | токен + профіль | `{employee:{id, fullName, position, labRole, departmentId}, lab:{name,...}, clinic?:{modules:{qc,reagents,biobank,microbiology,preanalytics,pathology_ext,finance}, requireDoctorVerification, lockClosedOrders, simplifiedProcess, resultAcceptWindowDays, reagentWriteOff, clinicProfile}}` (`clinic` — лише для визначеного співробітника; SPA ховає меню/екрани вимкнених модулів і, якщо `requireDoctorVerification=false`, дає лаборанту кнопку підтвердження) |
| GET | `/context/employees` | — | список співробітників `org_employee` тенанта |

Сід `org_employee`: адміністратор лабораторії, лікар-лаборант, фельдшер-лаборант, медсестра пункту забору, кур'єр, реєстратор. Кабінет пацієнта (`/portal/*`) приймає `patientId` у шляху (`/portal/{patientId}/orders`) і **код доступу з посилання** (розд. 2.10) — без OTP; у бойовому evomis підставляється пацієнт із сесії.

### 2.2. Довідники `/dictionaries/*` (CRUD; GET — всі ролі; мутації — LAB_ADMIN)
`biomaterials`, `tube-types`, `method-types`, `analyzer-types`, `tests`, `profiles`, `reflex-rules`, `organisms`, `antibiotics`, `eucast-breakpoints`, `departments`, `employees`.
Шаблон: `GET /dictionaries/{name}` (список, `?search=&isActive=`), `GET /{name}/{id}`, `POST /{name}` (створити), `PUT /{name}/{id}`, `DELETE /{name}/{id}` (soft delete → `isActive=false`; 409 якщо є залежності).
`GET /dictionaries/tests/{code}/profiles` — у яких профілях використовується.
`POST /dictionaries/import` — імпорт JSON/CSV довідника з попереднім переглядом `?dryRun=true`.
Імпорт «за кодом» (для правил рефлексу, EUCAST і співробітників — за природним ключем), ліміт 5000 рядків, звіт `{create, update, skip, error, rows[{line,key,action,reason}]}`.
`GET /dictionaries/{name}/export?format=csv|json` — вивантаження довідника. Нові довідники: `test-synonyms`, `work-calendar`, `reagent-items`, `path-methods|material-types|fixatives|reject-reasons|templates|rooms|ihc-rules|cytology|prices` (архів замість видалення).
`GET/POST/PUT/DELETE /report-templates`, `POST /report-templates/{id}/activate` — версії бланків результатів (зміни — LAB_ADMIN).
`DELETE /billing/payers/{id}`, `DELETE /billing/price-lists/{id}`, пакети `/billing/price-lists/{id}/packages`, `POST /billing/price-lists/{id}/import-prices`; `POST/PUT/DELETE /clients`; `DELETE /logistics/container-types/{id}` (за наявності залежностей — архівація).

**Одиниці виміру, вікові групи, причини** (той самий шаблон CRUD; код приводиться до верхнього регістру, дубль коду або назви одиниці → 409, використаний запис деактивується):
- `units` — одиниці (`code`, `name` — запис для результатів, `fullName`, `dimension`, `systemKind` SI|TRADITIONAL|OTHER); код `NONE` — «без одиниць» (pH, питома вага, якісні). У показника та шару норми є `unitId` разом із текстом `unit`: при збереженні змінений `unitId` задає текст із довідника, змінений текст — підбирає або створює одиницю (вільний текст не губиться).
- `unit-conversions` — правила перерахунку показника (`testCode`, `fromUnitId`, `toUnitId`, `factor`, `offset`; до = від × factor + offset; пара унікальна, factor ≠ 0).
- `GET /dictionaries/units/convert?testCode=&value=&from=&to=` — перерахунок значення (одиниці за кодом або id; правило шукається і в зворотний бік; немає правила → 422).
- `GET /dictionaries/units/conversions?testCode=` — правила перерахунку показника.
- `age-groups` — вікові групи (`code`, `name`, `ageFrom`, `ageTo` включно, `ageUnit` DAYS|MONTHS|YEARS); шар норми посилається на групу через `ageGroupId` (межі віку шару зберігаються в самому шарі).
- `rejection-reasons` — причини браку (`category` COLLECTION|SAMPLE_QUALITY|IDENTIFICATION|TRANSPORT|ANALYTIC|OTHER, `requiresRecollection`); `cancel-reasons` — причини відмови/скасування замовлення (`category` PATIENT|DOCTOR|LABORATORY|PAYMENT|ADMIN|OTHER).
- Поле `reason` у діях відбракування проби (`POST /samples/{barcode}/reject`), відхилення результату (`POST /results/{id}/reject`), скасування/відхилення замовлення (`POST /orders/{id}/cancel|reject`) приймає **код або назву** причини з довідника (підставляється назва + зберігається код `rejectReasonCode` / `cancelReasonCode` для статистики) **або довільний текст** (зберігається як є, код порожній).
- Шар норми має `source` — джерело/статус; усі норми стартового набору позначені «Стартовий набір — потребує затвердження лікарем-лаборантом».

### 2.3. Норми `/norms`
| Метод | Шлях | Опис |
|---|---|---|
| GET | `/norms/layers?testCode=&methodCode=` | шари (priority desc) |
| GET | `/norms/combinations?testCode=` | усі комбінації |
| POST | `/norms/combinations` | створити/оновити шар |
| DELETE | `/norms/combinations/{id}` | |
| POST | `/norms/resolve-cascade` | `{testCode, methodCode?, gender, age, ageUnit, isPregnant, pregnancyWeek?, menstrualPhase?, icd10Code?, measuredValue?, previousValue?}` → `{winningLayer, normLow, normHigh, critLow, critHigh, unit, statusFlag, isPanicCito, isDeltaAlert, deltaPercent, auditTrace[]}` |
| GET | `/norms/service-card/{profileId}` | «Картка послуги»: вкладки Головна/Показники/Норми/Лабораторія одним об'єктом |

### 2.4. Пацієнти `/patients` (локальна картка МІС)
`GET /patients?search=` (ПІБ/телефон/ІПН), `GET /patients/{id}`, `POST /patients`, `PUT /patients/{id}`, `GET /patients/{id}/history` (усі результати з трендами), `GET /patients/{id}/trend/{testCode}` → `[{at, value, normLow, normHigh, flag}]`.
Тіло `POST/PUT /patients` і `newPatient` у `POST /orders`: `{lastName, firstName, secondName?, birthDate?, gender?, phone?, email?, taxId?, address?}`; `gender` — `M|F|U`, необов'язкове: `null`/відсутнє — `U` (невідома) при створенні, без змін при `PUT`.
Помилки валідації тіла запиту (400, `application/problem+json`) — `errors: {поле: [текст]}` мовою інтерфейсу («Обов'язкове поле», «Некоректне значення» тощо); технічні тексти серіалізатора не повертаються.

### 2.5. Замовлення `/orders`
| Метод | Шлях | Опис |
|---|---|---|
| GET | `/orders?status=&from=&to=&cito=&departmentId=&profileId=&analyzerId=&search=&page=` | черга (пагінація); `profileId` — послуга (профіль) у замовленні, `analyzerId` — аналізатор показників (призначений або з результату). Рядок: `departmentId`, `departmentName`, `servicesText` (назви послуг через кому), `analyzersText` (аналізатори після розподілу), `regNumber` (номери з журналів підрозділів), `tests[{testCode, testName, serviceName, analyzerName}]` |
| GET | `/orders/{id}` | повна картка (samples, tests, results) |
| POST | `/orders` | `{patientId | newPatient:{...}, doctorId?, departmentId?, isUrgentCito, isAnonymous?, ehealthReferralId?, clinicalNotes?, profileIds[], testIds[], consents?:[{recipientKind, recipientName?, granted, method?, documentRef?}]}` (`consents` необов'язкове: `null`/відсутнє — без згод) (`isAnonymous` — анонімне/кодоване замовлення, розд. 12) → створює замовлення, автопідбір пробірок за біоматеріалом (одна пробірка на тип біоматеріалу/пробірки, `group_numb`), генерує штрихкоди, `LabOrderTest` для кожного тесту |
| POST | `/orders/batch` | масове створення `[{...}]` |
| POST | `/orders/{id}/cancel` | `{reason}` |
| POST | `/orders/{id}/release` | видача (усі тести VERIFIED/AUTO_VERIFIED) = «Виконано»; публікація пацієнту — за `resultPublishOn` (див. «Публікація результату пацієнту»). Атомарно: паралельна друга видача → 409 `ALREADY_RELEASED`, токен бланка `verifyToken` пише лише переможець |
| GET | `/orders/{id}/report?variant=&lang=&includeConfidential=` | HTML-бланк для друку (A4, QR верифікації); `includeConfidential=true` — значення конфіденційних тестів (право `ConfidentialResultsRead`, інакше 403; аудит), розд. 12 |
| GET | `/orders/{id}/report.pdf?variant=&lang=&pageSize=&includeConfidential=` | PDF бланка; `includeConfidential` — як у HTML |
| GET | `/orders/{id}/labels` | `[{barcode, zpl, svg}]` етикетки всіх пробірок |
| GET | `/orders/by-barcode/{barcode}` | пошук за штрихкодом пробірки |
| GET | `/verify/{token}` | **публічна** перевірка автентичності бланка за QR (без ПІБ): `{orderNumber, releasedAt, lab, valid:true}` |

### 2.6. Пробірки / забір / логістика
| Метод | Шлях | Опис |
|---|---|---|
| GET | `/samples?status=&barcode=` | |
| POST | `/samples/{barcode}/collect` | `{checklist:{idVerified, fasting, orderOfDraw, mixing}, volumeMl?}` → `COLLECTED`, замовлення → `COLLECTED`. `idVerified=false` → 400, стан не змінюється (FR-PHL-002); `fasting/orderOfDraw/mixing=false` — лише `warnings[]` у відповіді |
| POST | `/samples/{barcode}/receive` | прийом у лабораторії → `RECEIVED` (+ `isHemolyzed/isLipemic/isIcteric/isClotted`) |
| POST | `/samples/{barcode}/reject` | `{reason, createRepeatOrder:bool}` |
| GET | `/samples/{barcode}/label` | `{barcode, zpl, svg, patientName, tube, collectedAt}` |
| GET | `/logistics/manifests?status=` | |
| POST | `/logistics/manifests` | `{originDepartmentId, destinationDepartmentId, courierName, courierPhone, temperatureDispatch, barcodes[]}` → `DISPATCHED`, проби → `IN_TRANSIT` |
| POST | `/logistics/manifests/{id}/receive` | `{temperatureReceipt, receivedBarcodes[], notes}` → перевірка холодового ланцюга (поза +2..+8 → `isColdChainViolated`) |
| GET | `/logistics/container-types?includeInactive=` | довідник типів транспортної тари `{id, code, name, capacity, tempMinC, tempMaxC, isReusable, isActive}` |
| POST | `/logistics/container-types` | LAB_ADMIN (`ContainerTypeCreate`; логіст — 403): `{code, name, capacity, tempMinC?, tempMaxC?, isReusable, isActive}` (режим — пара або порожньо); 409 при дублі коду |
| PUT | `/logistics/container-types/{id}` | LAB_ADMIN: часткове оновлення; місткість не менша за зайняте місце в діючих контейнерах |
| GET | `/logistics/containers?status=&search=&originDepartmentId=&destinationDepartmentId=&typeId=&take=` | журнал контейнерів; `search` — штрихкод контейнера або пробірки в ньому |
| GET | `/logistics/containers/by-barcode/{barcode}` | контейнер за штрихкодом `TC########` (очікуваний склад для прийому) |
| GET | `/logistics/containers/{id}` | `{id, barcode, typeCode, capacity, tempMinC, tempMaxC, status, origin/destinationDepartmentId, manifestId, manifestNumber, temperatureSeal, temperatureReceipt, isColdChainViolated, itemsCount, freeSlots, missingCount, extraCount, damagedCount, hasDiscrepancies, discrepancies{missing[],damaged[],extra[]}, items[{barcode, position, status}], allowedActions}` |
| GET | `/logistics/containers/{id}/events` | історія: `[{eventType, at, employeeId, sampleBarcode, position, temperature, details}]` |
| POST | `/logistics/containers` | `{typeId, originDepartmentId, destinationDepartmentId}` → `FREE`, штрихкод `TC`+8 цифр |
| DELETE | `/logistics/containers/{id}` | лише порожній `FREE`/`PACKING` |
| POST | `/logistics/containers/{id}/pack` | `{barcode, position?}` → місце; 409: дубль, інший контейнер, чужий пункт, не `COLLECTED`, переповнення, зайняте місце; 400: місце поза межами |
| DELETE | `/logistics/containers/{id}/items/{barcode}` | зняти пробірку (лише `PACKING`) |
| POST | `/logistics/containers/{id}/seal` | `{temperatureSeal, notes?}` → `SEALED`, створює маніфест `CREATED`; поза коридором → `isColdChainViolated` |
| POST | `/logistics/containers/{id}/dispatch` | `{courierName?, courierPhone?}` → `IN_TRANSIT`, маніфест `DISPATCHED`, проби `IN_TRANSIT` |
| POST | `/logistics/containers/{id}/receive` | право `ContainerReceive` (LAB_TECHNICIAN, REGISTRAR, COURIER, LOGISTICS_MAN, LAB_ADMIN); `{temperatureReceipt, scannedBarcodes[], damagedBarcodes[], notes?}` → `RECEIVED`; проби `RECEIVED`, відсутні `MISSING`, пошкоджені `REJECTED`, зайві в `discrepancies.extra` |
| POST | `/logistics/containers/{id}/return` | `ContainerReturn` (TECH, REGISTRAR, COURIER, LOGISTICS_MAN, ADMIN); `{notes?}` → `RETURNED` (лише багаторазова тара після прийому) |
| POST | `/logistics/containers/{id}/lost` | `ContainerMarkLost` (TECH, REGISTRAR, COURIER, LOGISTICS_MAN, ADMIN; LAB_DOCTOR — 403); `{reason}` → `LOST` (з `SEALED`/`IN_TRANSIT`) |

### 2.7. Робочий лист і результати
| Метод | Шлях | Опис |
|---|---|---|
| GET | `/worklist?status=&analyzerId=&flag=&cito=&search=&orderId=&testCode=&labSectionId=&page=` | рядки: `{orderTestId, resultId?, orderNumber, barcode, patientName, patientAgeGender, testCode, testName, value, unit, normLow, normHigh, referenceDisplay, flag, deltaPercent, deltaAlert, status, analyzerName, isCito, isAutoVerified, isLockedOut, enteredAt, verifiedAt}`. Фільтри: `orderId` — лише тести одного замовлення (показує й ще не прийняті в лабораторії, див. розд. 9, «Візуальний прохід №4»); `testCode` — лише показник із цим кодом; `labSectionId` — лише тести підрозділу лабораторії (саме `labSectionId`, не `sectionId`); `profileId` — лише показники, замовлені в складі цієї послуги (у рядку `profileId`, `profileName`); `status` і `flag` приймають кілька значень через кому, а `flag=ANY_DEVIATION` — будь-яке відхилення (LOW, HIGH, CRIT_LOW, CRIT_HIGH, ABNORMAL); у рядку `previousValue`/`previousAt` — останній верифікований результат цього показника в пацієнта (раніше за поточний) і дата його верифікації. Робочий стіл передає `orderId`/`testCode` з адреси `/laboratory/workstation?orderId=&orderNumber=&testCode=` (ТЗ FR-WS-017, ред. 20.11.2026; `orderNumber` — лише підпис чипа, на сервер не передається) |
| GET | `/worklist/summary` | лічильники: pending, needsReview, panic, cito, autoVerifiedToday; `panic` — критичні результати без зареєстрованого дзвінка за останні 72 год (`WorklistService.PanicWindowHours`; відхилені тести не враховуються), той самий набір, що повертає `/panic/pending` (єдине джерело для плитки, вкладки «Паніка без дзвінка» й бейджа меню) |
| PUT | `/results/{orderTestId}` | `{numericValue? , stringValue?, reportText?, comment?}` (`reportText` — протокол цитології/патогістології: рядок або JSON-об'єкт `{macroDescription, microDescription, conclusion, icd10Code, recommendation}`, об'єкт зберігається рядком JSON) — ручне введення: резолв норми за каскадом, прапорець, delta-check, reflex, автоверифікація → повертає рядок worklist |
| PUT | `/results/{orderTestId}` | `{numericValue? , stringValue?, comment?, reasonCode?, reasonText?}` (виправлення наявного значення іншим — лише з причиною: **422 `REASON_REQUIRED`**; значення приладу при цьому не змінюється — створюється нова версія/спроба `CORRECTION` з автором-працівником, зв'язок із повідомленням приладу, час вимірювання й прапорці приладу зберігаються, `resultSource = CORRECTED`, `instrumentValue` — що передав прилад; `analyzerId` виправлення ігнорується; повторна передача приладу іншим повідомленням до верифікації додає спробу `RETRANSMIT`, попередня спроба не змінюється; збереження без зміни значення причини не потребує) — ручне введення: резолв норми за каскадом, прапорець, delta-check, reflex, автоверифікація → повертає рядок worklist |
| POST | `/results/{orderTestId}/verify` | `{comment?, override?:bool}` (LAB_DOCTOR) → `VERIFIED`; при CRIT_* коментар обов'язковий. Атомарно: паралельна друга верифікація/відхилення того ж тесту → 409 `ALREADY_VERIFIED` |
| POST | `/results/verify-batch` | `{orderTestIds[], comment?, confirmedAbnormalIds?[]}` → `{verified, verifiedIds[], skipped:[{id, code, testCode?, reason}]}`. Безпечна групова верифікація, одна транзакція; сервер розбирає вибране сам: чисті — групою; відхилення L/H (`LOW`/`HIGH`/`ABNORMAL`) — лише якщо їх id є в `confirmedAbnormalIds`, інакше **409 `ABNORMAL_CONFIRM_REQUIRED`** (`errors.abnormalIds` — перелік, нічого не верифікується); критичні, виправлені вручну, висновки (REPORT/цитологія), показники з ручною верифікацією, з дефектом проби, з активним блокуванням ВКЯ, з delta-alert чи поза лінійністю — лише поштучно (`skipped[].code = SINGLE_ONLY`) |
| POST | `/results/{orderTestId}/reject` | `{reason}` (обов'язкова, 400) → `REJECTED`, історія `REJECTED`, аудит `REJECT`; атомарно щодо verify (409). Якщо причина з довідника стосується проби (категорії COLLECTION, SAMPLE_QUALITY, IDENTIFICATION, TRANSPORT) — у відповіді `suggestSampleReject: <штрихкод>` і `warnings[]` з підказкою `POST /samples/{barcode}/reject` (FR-VAL-006); пробірка автоматично не бракується |
| POST | `/results/{orderTestId}/rerun` | → `RERUN`, у чергу аналізатора |
| POST | `/results/{orderTestId}/reopen` | (LAB_DOCTOR/LAB_ADMIN) із аудитом |
| GET | `/results/{orderTestId}/history` | історія показника, від нового до старого, без службових дублів (`SUPERSEDED` не повертається): `[{id, version, action, actionLabel, numericValue?, stringValue?, reportText? (повний висновок), flag?, actorId?, actorName, actorKind: EMPLOYEE\|INSTRUMENT\|SYSTEM, at, measuredAt?, comment?, methodCode?, reasonCode?, reasonName?, reasonText?, source: INSTRUMENT\|MANUAL\|CORRECTION, sourceLabel, rawMessageId?, instrumentValue?}]` |
| GET | `/results/correction-reasons` | довідник причин виправлення/видалення: `[{code, name, requiresText}]` (`TYPO`, `INSTRUMENT_ERROR`, `RERUN_CONFIRMED`, `INTERFERENCE`, `WRONG_SAMPLE`, `DUPLICATE`, `OTHER` — для `OTHER` текст обов'язковий) |
| DELETE | `/results/{orderTestId}` | тіло `{reasonCode, reasonText?}` (застарілий `?reason=` — як текст причини `OTHER`); **без причини — 422 `REASON_REQUIRED`**; запис видаляється, подія `DELETED` з причиною, автором і повним знімком лишається в історії |
| POST | `/worklist/autoverify` | `{orderTestIds[]?}` → `{verified, blocked:[{id, reason}]}` |
| GET/POST | `/worklist/batches` | робочі листи (батчі) для аналізатора/ручної постановки; `GET /worklist/batches/{id}/print` |
| GET | `/panic-calls`, POST `/panic-calls` | `{resultId, doctorName, phone, department?, readbackConfirmed, comments}` |
| GET | `/panic/pending` | критичні результати без зареєстрованого дзвінка за останні 72 год (старіші не повертаються й не входять у `summary.panic`); нові першими за часом внесення |

### 2.8. Контроль якості `/qc`
| Метод | Шлях | Опис |
|---|---|---|
| GET/POST/PUT | `/qc/materials` | матеріали та цільові значення |
| GET | `/qc/levey-jennings?analyzerId=&testCode=&materialId=&days=30` | `{targetMean, targetSd, cvPct, n, mean, sd, bias, currentStatus(OK|WARNING|LOCKOUT), points:[{at, value, z, rules[], status}]}` |
| POST | `/qc/results` | `{qcMaterialId, testCode, measuredValue, runAt?}` → оцінка Вестгарда, lockout |
| GET | `/qc/lockouts?active=true` | |
| POST | `/qc/lockouts/{id}/resolve` | `{cause, action, comment}` → протокол розблокування |
| GET | `/qc/report?analyzerId=&from=&to=` | зведений звіт ВКЯ: `{from, to, totalRuns, totalWarnings, totalRejections, series[{analyzerName, materialName, level, lotNumber, testCode, targetMean, targetSd, n, mean, sd, cvPct, biasPct, warnings, rejections, rules}], lockouts[{analyzerName, testCode, reason, startedAt, resolvedAt, cause, action, durationMin}]}`; сторінка показує підсумок і дві таблиці |

### 2.9. Аналізатори та коннектори (адміністрування)
| Метод | Шлях | Опис |
|---|---|---|
| GET/POST/PUT/DELETE | `/analyzers` | CRUD аналізаторів (див. 1.2) |
| GET | `/analyzers/{id}/messages?page=` | журнал обміну |
| DELETE | `/analyzers/{id}/messages/{messageId}` | видалення сирого повідомлення; для повідомлення, з якого отримано результати (його `messageKey` збігається з `rawMessageId` результату, спроби чи події історії), — **409 `MESSAGE_LINKED`**; видалення вільного повідомлення фіксується в аудиті. Автоочищення за `Lab:MessageRetentionDays` (90 діб) пов'язані повідомлення не чіпає: вони зберігаються `Lab:LinkedMessageRetentionYears` (типово 5) |
| POST | `/analyzers/{id}/simulate` | `{rawMessage}` → парсинг тестового повідомлення без збереження **тим самим `MedLink.LIS.Core.Protocols`, що й коннектор** (тип аналізатора → профіль → `parserKind`): `{parserKind, protocol, kind, barcode, sender, parsedResults[{analyzerCode, alternateCode?, matchedBy?, byAlternate, testCode?, mapped, rawValue, value, unit, flags, referenceText, measuredAt}], warnings[], records[]}`. Контрольні суми кадрів ASTM перевіряються (попередження). Якщо Core не розпізнав повідомлення, а резервний парсер сервера знайшов результати — `parserKind = FALLBACK` і перше попередження «розібрано резервним парсером» (записується й у журнал застосунку) |
| GET | `/analyzers/{id}/order-preview/{barcode}` | згенерований текст замовлення для приладу (для налагодження) |
| GET/POST | `/connectors` | інсталяції; `POST {name}` → `{id, installKey, setupCommand}` |
| GET | `/connectors/{id}` | статус, аналізатори, heartbeat, буфер |
| POST | `/connectors/{id}/disable`, `/connectors/{id}/rotate-key` | |
| GET | `/connectors/{id}/download` | ZIP: `appsettings.json` у форматі коннектора (`Server{BaseUrl,InstallKey,ConnectorId,TimeoutSec,AllowInvalidCertificate}`, `Local{ConnectorName,StatusPort,DataDir,HeartbeatIntervalSec,PendingOrdersPollSec}`, `Analyzers[]`), `README_UA.md` з посиланнями на інсталятори (`Lab:ConnectorReleaseUrl`), скрипти встановлення; без `apiKey` (FR-GW-010) |
| GET | `/gateway/status` | `{analyzersOnline, analyzersActive, connectorsOnline, connectorsTotal, label, level(NONE/OK/PARTIAL/DOWN), checkedAt, connectors[], analyzers[]}`; бейдж шапки «Шлюз аналізаторів: Онлайн (N/M)» (FR-GW-009). Прилад онлайн: активний, не ручний, **з призначеним коннектором**, коннектор з heartbeat свіжішим за 3 інтервали (G1) |
| GET | `/connectors/{id}/logs?page=` | |

**Права перегляду й змін (T-542, 03.12.2026).** Перегляд сторінок «Аналізатори та коннектори» і «Налаштування лабораторії» відокремлено від змін; ролі: `AnalyzersRead` — LAB_ADMIN, LAB_DOCTOR, LAB_HEAD; `LabSettingsRead` — LAB_ADMIN, LAB_HEAD. Кілька операцій біля ендпоінта — достатньо будь-якої.

| Ендпоінт | Операція |
|---|---|
| `GET /analyzers`, `GET /analyzers/{id}`, `GET /connectors`, `GET /settings/lab` | без окремого права (довідкові дані для інших сторінок і контексту профілю) |
| `GET /connectors/{id}`, `GET /connectors/{id}/logs`, `POST /analyzers/{id}/simulate`, `GET /analyzers/{id}/order-preview/{barcode}` | `AnalyzersRead` |
| `GET /connectors/{id}/download` (архів містить ключ інсталяції), `GET /connector-installers[/{id}/download]`, `POST /connectors` | `ConnectorCreate` |
| `POST /analyzers` · `PUT /analyzers/{id}` · `DELETE /analyzers/{id}` | `AnalyzerCreate` · `AnalyzerUpdate` · `AnalyzerDelete` |
| `PUT /connectors/{id}`, `POST /connectors/{id}/disable|enable|rotate-key`, `DELETE /connectors/{id}` | `ConnectorEdit`, `ConnectorDisable`, `ConnectorEnable`, `ConnectorRotateKey`, `ConnectorDelete` (перевірка в сервісі за станом коннектора) |
| `GET /settings/numerators` | `LabSettingsRead` або `NumeratorUpdate` |
| `GET /settings/lab/profiles` | `ClinicProfilesRead` або `LabSettingsRead` |
| `PUT /settings/lab` · `PUT /settings/numerators/{code}` · `POST /settings/lab/profiles/{code}/apply` | `LabSettingsUpdate` · `NumeratorUpdate` · `ClinicProfileApply` |

Меню SPA: `lab-analyzers` — `AnalyzersRead` або будь-яка з `AnalyzerCreate`, `AnalyzerUpdate`, `ConnectorCreate`, `ConnectorEdit`; `lab-admin-settings` — `LabSettingsRead` або `LabSettingsUpdate`. Кнопки змін без відповідного права на сторінках не показуються; без `LabSettingsUpdate` форма налаштувань лише для перегляду.

### 2.10. Біобанк, реагенти, мікробіологія, аналітика
- `/biobank/racks` CRUD; `GET /biobank/racks/{id}/cells`; `POST /biobank/cells/place {rackId, row, col, barcode, expiryAt}`; `POST /biobank/cells/{id}/remove {reason}`; `GET /biobank/search?barcode=`.
- `/reagents/lots` CRUD; `POST /reagents/lots/{id}/consume {tests}`; `GET /reagents/alerts` (мінімум/термін).
- `/microbiology/cultures` CRUD; `POST /microbiology/cultures/{id}/isolates`; `POST /microbiology/isolates/{id}/susceptibility {antibioticId, method, zoneMm?, mic?}` → інтерпретація S/I/R за EUCAST, детекція MRSA/ESBL/CRE; фенотип CRE ставить критичний запис: тест-посів отримує результат із прапором `CRIT_HIGH` (з'являється в `GET /panic/pending`, ізолят має `alertCritical=true`); прапор знімається, якщо CRE зникло після виправлення антибіотикограми й дзвінка ще не було; `GET /microbiology/cultures/{id}/report`.
- `/analytics/tat?from=&to=&profileId=&cito=` → `{medianMin, p90Min, stages:[{name, medianMin}], byProfile[], slaViolations}`; `/analytics/volume?groupBy=profile|analyzer|employee|day`; `/analytics/export.xlsx?report=`.
- `/audit?entity=&entityId=&userId=&action=&from=&to=&page=`. Доступ: право `ReportsRead` (пункт меню «Аудит» гейтиться тим самим правом); ролям без права читання результатів (`ResultsRead`, напр. кур'єр, логіст) зміст записів, похідний від результатів, не віддається; решта ролей — 403.
- `/settings/lab` GET/PUT `{name, edrpou, address, phone, email, licenseNumber, logoBase64, directorName, workingHours, orderNumberMask, barcodePrefix, reportFooter, panicPhone, simplifiedProcess, acceptLongBarcodes}` (`acceptLongBarcodes = true` — парсери приладів не обрізають довільний 12-значний цифровий штрихкод до 8 символів (ХОЦО: `200` + LPAD(id, 9, '0')); передається коннекторам як `keepFullBarcode`, зміна збільшує `configVersion` усіх інсталяцій і ставить `RELOAD_CONFIG`; `simplifiedProcess = true` — «спрощений процес»: нові замовлення й проби одразу `RECEIVED`, без забору/тари/приймання; штрихкоди зберігаються); `/settings/users` CRUD (LAB_ADMIN); `/settings/numerators`.
- `/portal/{patientId}/orders`, `/portal/{patientId}/orders/{id}`, `/portal/{patientId}/orders/{id}/report.pdf`, `/portal/{patientId}/trend/{testCode}`, `/portal/{patientId}/notifications`, `/portal/{patientId}/profile` (шапка кабінету: `{id, lastName, firstName, secondName, fullName, lastNameLatin, firstNameLatin, birthDate, gender}`, без контактів і документів; доступ — код посилання або право `OrdersRead`).
- `/settings/lab` GET/PUT `{name, edrpou, address, phone, email, licenseNumber, logoBase64, directorName, workingHours, orderNumberMask, barcodePrefix, reportFooter, panicPhone, simplifiedProcess}` (`simplifiedProcess = true` — «спрощений процес»: нові замовлення й проби одразу `RECEIVED`, без забору/тари/приймання; штрихкоди зберігаються); `/settings/users` CRUD (LAB_ADMIN); `/settings/numerators`.
- **Правила клініки й модулі** (cl/clinicset) — ті самі `GET/PUT /settings/lab`, додаткові поля: `resultAcceptWindowDays` (0–365; 0 — без обмеження; результати приладу для замовлення, старшого за вікно, → «неприв'язані» з причиною), `lockClosedOrders` (видані замовлення закриті: результати приладу → «неприв'язані», `reopen` → 409 `ORDER_CLOSED`), `requireDoctorVerification` (типово `true`; `false` — підтверджує лаборант, окремого кроку лікаря немає), `modules: {qc, reagents, biobank, microbiology, preanalytics}` (невідомий код → 400), `reagentWriteOff` (типово `false` — автосписання реагентів вимкнено), `clinicProfile` (лише читання).
- **Правила клініки й модулі** (cl/clinicset) — ті самі `GET/PUT /settings/lab`, додаткові поля: `resultAcceptWindowDays` (0–365; 0 — без обмеження; результати приладу для замовлення, старшого за вікно, → «неприв'язані» з причиною), `lockClosedOrders` (видані замовлення закриті: результати приладу → «неприв'язані», `reopen` → 409 `ORDER_CLOSED`), `requireDoctorVerification` (типово `true`; `false` — підтверджує лаборант, окремого кроку лікаря немає), `modules: {qc, reagents, biobank, microbiology, finance}` (невідомий код → 400; `finance` — типово вимкнено, розд. 11), `reagentWriteOff` (типово `false` — автосписання реагентів вимкнено), `clinicProfile` (лише читання).
  - `GET /settings/lab/profiles` → `[{code, name, description, settings}]` (`HOCO`, `STANDARD`); `POST /settings/lab/profiles/{code}/apply` (LAB_ADMIN; 404 — невідомий профіль; аудит `APPLY_PROFILE`) застосовує весь набір одним діянням. «ХОЦО»: спрощений процес, вікно 30 діб, закриті замовлення, без кроку лікаря, модулі ВКЯ/реагенти/біобанк/мікробіологія вимкнені, списання вимкнено.
  - Вимкнений модуль: усі ендпоінти `/qc/*`, `/reagents/*`, `/biobank/*`, `/microbiology/*` → **404** ProblemDetails `code: "MODULE_DISABLED"`; пакет ВКЯ від коннектора при вимкненому `qc` → «неприв'язані».
- **Правила клініки й модулі** (cl/clinicset) — ті самі `GET/PUT /settings/lab`, додаткові поля: `resultAcceptWindowDays` (0–365; 0 — без обмеження; результати приладу для замовлення, старшого за вікно, → «неприв'язані» з причиною), `lockClosedOrders` (видані замовлення закриті: результати приладу → «неприв'язані», `reopen` → 409 `ORDER_CLOSED`), `requireDoctorVerification` (типово `true`; `false` — підтверджує лаборант, окремого кроку лікаря немає), `modules: {qc, reagents, biobank, microbiology, pathology_ext}` (невідомий код → 400), `pathDoubleSignTypes` (рядок через кому: `FIRST_MALIGNANT`, `CONSULT`; порожній — подвійного підпису немає; невідомий тип → 400; аналог `Lab:Pathology:DoubleSignTypes` з ТЗ FR-PAT-046), `reagentWriteOff` (типово `false` — автосписання реагентів вимкнено), `clinicProfile` (лише читання).
  - `GET /settings/lab/profiles` → `[{code, name, description, settings}]` (`HOCO`, `STANDARD`); `POST /settings/lab/profiles/{code}/apply` (LAB_ADMIN; 404 — невідомий профіль; аудит `APPLY_PROFILE`) застосовує весь набір одним діянням. «ХОЦО»: спрощений процес, вікно 30 діб, закриті замовлення, без кроку лікаря, модулі ВКЯ/реагенти/біобанк/мікробіологія та «Патоморфологія: розширення» (`pathology_ext`) вимкнені, списання вимкнено.
  - Вимкнений модуль: усі ендпоінти `/qc/*`, `/reagents/*`, `/biobank/*`, `/microbiology/*`, а для `pathology_ext` — ендпоінти розширення патоморфології (нижче) → **404** ProblemDetails `code: "MODULE_DISABLED"`; пакет ВКЯ від коннектора при вимкненому `qc` → «неприв'язані».
- **Кабінет пацієнта**: `/portal/{patientId}/orders`, `/portal/{patientId}/orders/{id}`, `/portal/{patientId}/orders/{id}/report.pdf`, `/portal/{patientId}/trend/{testCode}`, `/portal/{patientId}/notifications`, `/portal/{patientId}/history`. Доступ — **код доступу** в заголовку `X-MedLink-Portal-Access` або параметрі `?access=` (посилання зі сповіщення, PDF): `<термін-доба hex>.<HMAC-SHA256(Lab:VerifySecret, "portal|patientId|термін")>`, строк — `Lab:PortalLinkDays` (типово 90). Без коду — 401 `PORTAL_ACCESS_REQUIRED`; код іншого пацієнта / прострочений / підроблений — 403 `PORTAL_ACCESS_INVALID`. Співробітник ролей створення замовлень (у режимі Oidc — з токеном) відкриває кабінет без коду. Зміна `Lab:VerifySecret` відкликає всі посилання.
- **Кабінет пацієнта: поля для застосунку пацієнта (етап A, лише додавання; поле `status` і формат масиву не змінюються).** `GET /portal/{patientId}/orders` і `/orders/{id}` додатково повертають: `stage` (`ORDERED` — оформлено, `COLLECTED` — біоматеріал узято/в дорозі, `IN_PROGRESS` — прийнято в лабораторії, `PARTIAL` — відкрито частину показників, `READY` — повна видача (`status=RELEASED`), `CANCELLED`, `REJECTED`); `collectedAt` (найраніший час забору проби), `completedAt`, `publishedAt` (лише після повної видачі), `statusChangedAt` (остання зміна, видима пацієнту: аудит-колонки замовлення й тестів, видача, анулювання, нова версія бланка; окремої колонки немає); `hasCritical` (лише прапорець: є сповіщення про критичний результат за неанульованим і неконфіденційним тестом; значення критичного й далі приховане до дзвінка лікарю з read-back); `reportVersion` (остання версія бланка з архіву; `1`, якщо видано без архіву; `null`, доки не видано), `correctedAt` і `correctionCount` (виправлені версії `AMENDED`), `reopenedAt` (час останнього повернення замовлення в роботу: максимум `At` запису `REOPEN` у `lab_audit_log`, один запит на сторінку, без міграції; `null`, якщо reopen не було; після повторної видачі зберігається як історія й не обнуляється; «зараз у reopen» = `reopenedAt != null` і `stage != READY`), `annulledTests[] {testCode, testName, reason, annulledAt}` (без значень, без конфіденційних тестів), `reportUrl` (шлях до `report.pdf` від кореня API; містить `?access=` із запиту, якщо код доступу був у запиті; `null`, доки немає відкритих показників). Конфіденційні тести й анонімні замовлення не показуються (як і раніше). **Стабільність:** `id` замовлення — незмінний GUID, `orderNumber` унікальний у межах організації й не змінюється; злиті дублікати пацієнтів перенаправляються на головну картку.
- **Список замовлень:** `GET /portal/{patientId}/orders?updatedSince=<ISO UTC>&status=<stage|status через кому>&from=&to=&limit=&cursor=&envelope=1`. `updatedSince` — суворо пізніше `statusChangedAt`; `status` приймає значення `stage`, `status` порталу чи `labStatus` (скасовані замовлення показуються лише за `status=CANCELLED`); `from`/`to` — за датою замовлення; сортування — дата замовлення за спаданням, потім `id`. Без `envelope=1` відповідь — масив, як і раніше (`limit` обрізає; без `limit` — усі). З `envelope=1` — `{items[], nextCursor, hasMore, serverTime}` (типово 100, максимум 500 на сторінку); `cursor` — непрозорий, некоректний → 400.
- **PDF версії:** `GET /portal/{patientId}/orders/{id}/report.pdf?version=N` повертає збережену копію версії N з архіву бланків (заголовки `X-Report-Version`, `X-MedLink-Content-Hash`; версії немає → 404; PDF не збережено → 409). Без параметра — поточний бланк (final після повної видачі, інакше preliminary), заголовок `X-Report-Version` для final.
- **Єдина історія:** `/portal/{patientId}/history` і `/trend/{testCode}[/view]` тепер повертають один набір результатів: тест відкрито пацієнту (`ReleasedAt`), не відхилений, не анонімний, не конфіденційний (раніше історія фільтрувала за видачею всього замовлення). Точка тренду має `method` (код методики), `performer` (назва лабораторії-виконавця), `analyzer` (код аналізатора) — `null`, якщо невідомо.
  - `GET /portal-links/{patientId}` (реєстратор/адміністратор/лікар — політика Creators) → `{patientId, access, expiresAt, path, url}`; посилання для передачі пацієнту (кнопка в картці замовлення). Сповіщення пацієнтам із посиланням на `/portal/…` автоматично містять `?access=`.

**Публікація результату пацієнту (єдина точка `ResultPublicationService`).** Портал (`/portal/*`: тести, статус `RELEASED`, `releasedAt`, історія, підсумковий PDF) і сповіщення пацієнта `RESULT_READY` відкриваються в одному місці. Налаштування клініки `lab_settings.result_publish_on`:
- `RELEASED` (за замовчуванням; так у клініки-замовника ХОЦО — пацієнт бачить результат при «Виконана») — при `POST /orders/{id}/release`; усі верифіковані тести отримують `releasedAt`; прогресивна видача окремих тестів після верифікації (секції з `autoReleaseVerified`) працює як раніше;
- `SIGNED` — для замовлень із кодом ЄСОЗ публікація відкладається (`lab_order.publish_pending = true`, аудит `RESULT_PUBLISH_DEFERRED`) до підпису звіту КЕП (`POST /orders/{id}/ehealth/submit` з підписом); замовлення без коду ЄСОЗ публікуються при видачі; прогресивна видача вимкнена.
Публікація фіксується в `lab_order.published_at` і аудиті `RESULT_PUBLISHED {trigger, mode, openedTests}`. Повернення замовлення в роботу (`reopen`) скидає публікацію. Події для МІС (`RESULT_READY`/`COMPLETED`) і видимість лікарю — при видачі, незалежно від налаштування. Значення показників для МІС — окремою подією `RESULT_VALUES` (розд. 9.1), а не відкладено до R2.
- `/import/results` `multipart csv|xlsx|xml` + `?dryRun=true` → попередній перегляд, потім застосування.

### 2.11. Інтеграція з МІС, маршрутизація, розподіл, підпис ЕСОЗ, звіти (ТЗ розд. 21, 23; R1.1)
Помилки предметної області — ProblemDetails з машинним кодом: `type = https://medlink.ua/problems/{code}`, розширення `code`
(напр. `required-indicator-missing`, `unknown-indicator`, `intervention-unmapped`, `duplicate-referral`, `referral-in-progress`,
`analyzer-code-missing`, `ehealth-auth-required` 401, `ehealth-strong-auth-required` 403, `ehealth-totp-disabled` 409, `ehealth-invalid-code` 422,
`signer-mismatch` 422, `certificate-expired` 422, `report-not-ready` 409). Ідентифікатори МІС (`misReferralId`, `hospitalizationId`) — GUID; людський номер — `referralNumber`.

**Словник інтервенцій ЕСОЗ і співставлення (FR-MIS-001…016)**
| Метод | Шлях | Опис |
|---|---|---|
| GET | `/interventions?search=&status=UNMAPPED\|NO_EQUIPMENT\|PARTIAL\|READY` | словник зі статусом готовності |
| POST | `/interventions/sync` | синхронізація словника з каталогу послуг MedLink (`ehe_service_catalog_service` у `public` при `MedLink:Enabled`, інакше таблиці ЛІС); `DEMO-` коди не деактивуються; запис у `lab_ehealth_exchange_log`; недоступне джерело — 503 `intervention-source-unavailable` |
| GET | `/intervention-map/coverage/export` | CSV покриття (FR-MIS-016) |
| GET/POST | `/intervention-map/proposals`, `/intervention-map/proposals/{id}/accept`, `/{id}/reject` | задачі «Співставити інтервенцію» з пропозицій реєстратора (FR-MIS-023) |
| POST | `/mis/catalog/selection-preview` | вікно «Показники послуги»: замки, автододані складові, пробірки, ціна, підготовка (FR-MIS-030…034) |
| PUT | `/mis/referrals/{id}/items/{itemId}/service` | ручний вибір послуги ЛІС для неспівставленої позиції (FR-MIS-023) |
| POST | `/mis/referrals` з `schedule {firstAt,intervalHours,count}` | планове/повторюване призначення (FR-MIS-028, FR-PKG-008); `GET /mis/schedules`, `/mis/schedules/{id}`, `POST /mis/schedules/{id}/cancel` |
| GET | `/mis/department-criticals?department&hours` | критичні значення стаціонару за відділенням (FR-MIS-027) |
| GET/POST | `/routing/offline`, `/routing/offline/run` | прилади без зв'язку і переназначення на online-кандидатів (FR-RTE-010) |
| GET/PUT/POST | `/mail/cards`, `/mail/cards/{id}`, `/mail/cards/{id}/attachments/{attachmentId}`, `/mail/poll`, `/mail/cards/{id}/create-order`, `/mail/cards/{id}/reply` | поштовий клієнт (IMAP, `Lab:Mail:Imap`) і РМК: картка з вкладеннями за листом, створення направлення з вкладення, відповідь через SMTP каналу сповіщень (FR-TND-020) |
| GET/PUT/DELETE | `/ehealth/party-map`, `/ehealth/party-map/resolve` | пам'ять зіставлення лікаря/організації з е-направлення з довідниками ЛІС (FR-TND-037); `lookup` повертає `requester` |
| POST | `/ehealth/persons/ensure` | створення персони пацієнта в ЄСОЗ через MedLink (`POST persons`, контракт проксі 3.6), ідемпотентно (FR-TND-037) |
| GET | `/referrals/ehealth/lookup` | додатково `interventions[]`: послуга ЛІС, готовність, показники, обрані лікарем (FR-MIS-020) |
| GET/POST/PUT/DELETE | `/intervention-map`, `/intervention-map/{id}` | співставлення `{interventionId, profileId?, testIds[], indicatorSelectionMode FIXED\|SELECTABLE\|SELECTABLE_ANY, minSelected, isPathology}` |
| GET | `/intervention-map/suggest?interventionId=`, `/intervention-map/coverage` | підказка співставлення (FR-MIS-013): масив `{kind: PROFILE\|TESTS, id, code, name, score, confidence: HIGH\|MEDIUM\|LOW, similarity (0–100), reasons[], testIds[]}`; збіг за кодом НК 025:2021 (послуга профілю/код профілю/`nk025Code` показника), LOINC показника (у коді чи назві інтервенції) і подібністю назв; нічого не зберігається; звіт покриття (T-421) |
| GET | `/intervention-map/{id}/checks` | перевірки збереженого співставлення (FR-MIS-015): `{mapId, count, checks: [{code, severity, message}], warnings[]}`; ті самі правила, що й у відповіді `POST/PUT /intervention-map` (`{map, warnings[], checks[]}`); коди: `SERVICE_INACTIVE`, `REQUIRED_MISSING`, `NO_EQUIPMENT`, `PARTIAL_EQUIPMENT`, `DUPLICATE_INDICATOR`, `BIOMATERIAL_MISMATCH`, `UNIT_MISMATCH`, `ANALYZER_CANNOT`; лише попередження, збереження не блокують |

**Послуги обладнання і довідник «Послуга ЕСОЗ × аналізатори» (FR-EQP-001…008, FR-SVA-001…009)**
| Метод | Шлях | Опис |
|---|---|---|
| GET/PUT | `/analyzers/{id}/services?dryRun=` | послуги приладу `[{profileId, isEnabled, priority, avgTatMinutes}]`; `dryRun=true` → `{affected}` до підтвердження |
| POST | `/analyzers/{id}/services/prefill` | заповнення з показників приладу |
| GET | `/analyzer-services/matrix` | `{analyzers[{id, name, kind, location, isOnline, longOffline, lockouts[], queue}], rows[{serviceCode, profileCode, mode, readiness, cells{analyzerId: {priority, enabled, separate, partial, covered, total, unavailable[]}}}]}` |
| GET/PUT | `/analyzer-services/{key}` | картка послуги (ключ — код інтервенції / id чи код профілю / id співставлення); PUT `{analyzers[], indicators[{testCode, isRequired, isDefault}], params[{analyzerId, testCode, isEnabled, analyzerCode, priority}], mode, dryRun}`; новий показник без коду приладу → 422 `analyzer-code-missing` |
| GET / POST | `/analyzer-services/export` (CSV) / `/analyzer-services/import?dryRun=` | пакетне редагування |

**Каталог і направлення МІС (FR-SVA-010…015, FR-MIS-020…035, FR-PKG-001…010)**
| Метод | Шлях | Опис |
|---|---|---|
| GET | `/mis/catalog` | послуги для МІС: склад, режим вибору, обов'язкові/типові показники, `catalogVersion`; `ETag`, `If-None-Match` → 304 |
| GET | `/mis/catalog/packages` | пакети (дзеркало довідника МІС) |
| POST | `/mis/referrals` | `{misReferralId, referralNumber, context INPATIENT\|AMBULATORY, source?, patientId, hospitalizationId?, department, ward, room, bed, doctorId?, doctorName, priority ROUTINE\|CITO, plannedCollectionAt?, icd10?, ehealthReferralNumber?, partnerName?, package?{code, name, cito, changedByDoctor}, items[{interventionCode, indicators[], comment?}]}` → 201 з позиціями, тестами, приладом і позицією в черзі, `warnings[]` |
| GET | `/mis/referrals`, `/mis/referrals/{id}` | id — id замовлення, `misReferralId`, номер замовлення або `referralNumber`; `events[]` (RECEIVED, RESULT_READY, COMPLETED, CANCELLED; Ð·Ð° Ð¿ÑÐ°Ð¿Ð¾ÑÑÑÐ¼Ð¸ ÑÐµ COLLECTED, IN_PROGRESS, RESULT_VALUES, RESULT_CORRECTED, CRITICAL_RESULT, SAMPLE_REJECTED â ÑÐ¾Ð·Ð´. 9.1); Ñ ÑÑÐ»Ñ POST ÑÐ°ÐºÐ¾Ð¶ `duplicateConfirmed`, `duplicateReason`, `duplicateReminderId` (Ð¿ÑÐ´ÑÐ²ÐµÑÐ´Ð¶ÐµÐ½Ð¸Ð¹ Ð¿Ð¾Ð²ÑÐ¾Ñ, 9.1) |
| POST | `/mis/referrals/{id}/cancel` | `{reason}`; 409 `referral-in-progress`, якщо робота почалась |
| PUT | `/mis/referrals/{id}/items/{itemId}/indicators` | `{indicators[], selectedBy, reason}` — вибір/дозамовлення показників (FR-MIS-022, FR-SVA-015) |

**Розподіл направлень (FR-DST-001…012)**: `GET /distribution/inbox?state=pending|all&source=`; `GET /distribution/{orderId}` (пропозиція: кандидати з доступністю, чергою, TAT, ознака розщеплення послуги); `PUT /distribution/{orderId}` `[{orderTestId|itemId+testCode, analyzerId, reason}]`; `POST /distribution/{orderId}/auto`; `POST /distribution/{orderId}/confirm {noEquipment[{orderTestId, action SENDOUT|MANUAL|REJECT, performerId?, reason?}]}`. Планові направлення МІС (`RequireDistributionConfirmation=true`) приходять як `PROPOSED`, CITO — одразу `CONFIRMED`; без переданих показників — `NEEDS_SELECTION`.

**Маршрутизація (FR-RTE-001…012)**: `POST /routing/preview {profileId?, testCodes[], cito}`; `GET /routing/log?orderId=&orderTestId=`; `GET /analyzers/{id}/queue` (CITO → планований час → час прийому); `PUT /order-tests/{id}/analyzer {analyzerId, reason}` (лише на доступного кандидата); `POST /analyzers/{id}/reroute {reason}` (прилад без зв'язку → online-кандидати). Правило: кандидати — прилади з увімкненим показником; вимкнена послуга приладу виключає його; без послуги — «окремий показник» (пріоритет 10); недоступні — ТО, lockout ВКЯ, без зв'язку довше `RerouteOnOfflineMinutes`; група показників однієї послуги в пробі — спершу прилад, що виконує всі; стратегія `PRIORITY | LEAST_LOAD | PRIORITY_THEN_LOAD`; CITO — мінімальний TAT. Lockout ВКЯ і вимкнення послуги переназначають тести в черзі.

**ЕСОЗ: сесія, підпис КЕП, відправка (FR-SGN-001…023)**. Відправка асинхронна: `submit`/`annul` лише ставлять задачу в чергу `ehe_outbox` (відповідь — стан замовлення зі статусом `PROCESSING`), фоновий воркер надсилає пакет, опитує job і, **після** реєстрації звіту, окремою задачею погашає е-направлення (ТЗ 21.13.1). Режим обміну — `Ehealth:Mode = Mock | Replay | MedLinkProxy | Live` (Live застарілий) або постачальник `Ehealth:Provider = Mock | Replay | MedLink` (має перевагу над `Mode`; `MedLink` — заглушка під бібліотеку eHealth MedLink, див. `docs/EHEALTH_INTEGRATION_READINESS.md`); відповідь `/ehealth/submissions` містить `mode` (`MOCK | REPLAY | PROXY | MEDLINK | LIVE`). Усі виклики йдуть через порт `IEhealthGateway`, підпис — через `IEhealthSigner` (`Ehealth:Signer = Mock | Workstation (Kep) | Cloud | Diia`, дозволені користувачу способи — `Ehealth:SignerKeySources`; реальні способи — заглушки `TODO(KEP)`). Ролі звіту: `recorded_by` і `results_interpreter` — підписант, `performer` — хто вводив результати; employee ЄСОЗ — `Ehealth:Employees` (id ЛІС → id ЄСОЗ) / `DefaultEmployeeId`. Зареєстровані зразки (`lab_ehealth_specimen`) додаються як `diagnostic_report.specimens[]` і `observations[].specimen`. Підписаний пакет зберігається як вкладення замовлення (`kind = SIGNED_PACKAGE`, скасування — `SIGNED_CANCEL`; `GET /orders/{id}/attachments`).
| Метод | Шлях | Опис |
|---|---|---|
| GET/POST/DELETE | `/ehealth/session` | стан `{demoStand (G1: демо-стенд — чип входу в шапці не показується), level L0\|L1\|L2, label, expiresAt, totpEnabled, testCertificate (демонстраційний сертифікат поточного співробітника: у Mock/Replay і на демо-стенді, зокрема з режимом MedLinkQueue/проксі; на робочому сервері — null), demoTotpCode}`; POST `{login, password}` → L1 (пароль не зберігається). У режимі Live вхід недоступний (503 `ehealth-live-oauth-not-implemented`) |
| POST | `/ehealth/session/mock-login` | **хвиля patho** (лише Mock/Replay, інакше 409 `mock-login-disabled`; FR-SGN-002, 003, 012): `{login, password, method KEP\|TOTP, code?, signer?}` → стан сесії (L2, `session{loginMethod PASSWORD+KEP\|PASSWORD+TOTP, certSerial, validUntil, idleUntil, live, expired, lockedUntil, failedAttempts, ttlMinutes, idleMinutes}`, `label` «ЄСОЗ: підтверджено до HH:mm»). Пароль не зберігається й не журналюється. Помилки: 400 (порожній логін/пароль/код, невідомий спосіб), 422 `ehealth-invalid-code` (код 2FA ≠ `Ehealth:Session:MockTotpCode`), 422 `signer-mismatch`, 429 `ehealth-login-locked` (після `Ehealth:Session:MaxFailedLogins` невдалих спроб — блокування на `LockoutMinutes`; те саме для обміну коду авторизації) |
| POST | `/ehealth/session/confirm` | `{method KEP\|TOTP, code?, signer?{drfo, name, certSerial, validTo}}` → L2 |
| POST | `/ehealth/session/totp` | увімкнення 2FA (мок: код `123456`) |
| POST | `/orders/{id}/ehealth/prepare` | будує пакет `{diagnostic_report, observations[]}` за OpenAPI (UUID v1, перевірка контракту) → `READY_TO_SIGN` (`submission.package`, `submission.packageHash`). Повторний `prepare` для відхиленого пакета створює новий пакет з новими id |
| POST | `/orders/{id}/ehealth/mock-sign` | `{kind submit\|annul\|specimen, reason?, sampleId?}` → `{signedData, signer, mock:true}`: тестовий підпис (CAdES-X Long, структурно коректний, не криптографічний); лише Mock/Replay, у Live — 409 `mock-sign-disabled` |
| POST | `/orders/{id}/ehealth/submit` | `{signedData, signer, simulateNetworkError?}`; структура підпису й збіг вмісту з пакетом перевіряються (422 `signature-invalid`) → задача `SUBMIT_DR` → `PROCESSING`; далі `REGISTERED` → `COMPLETED` (е-направлення погашено) / `ERROR` / `REJECTED` / `AUTH_REQUIRED`. Повторний виклик для відправленого звіту — 409 |
| POST | `/orders/{id}/ehealth/retry` | повертає в чергу останню зупинену (`FAILED`/`DEAD`) задачу замовлення без повторного підпису; немає такої — 409 |
| POST | `/orders/{id}/ehealth/annul/prepare` `{reason}` | пакет скасування (`entered_in_error`) для підпису; 409, якщо звіт не зареєстровано |
| POST | `/orders/{id}/ehealth/annul` | `{signedData, signer, reason}` → задача `CANCEL_DR`; після job `processed` — статус `ANNULLED` і новий висновок для повторної відправки. 409, якщо є незавершена задача замовлення |
| GET | `/orders/{id}/ehealth/status` | `{status, label, mode, simulated, canSubmit, canAnnul, canRetry, cancelPending, problems[], submissions[], outbox[]}` |
| GET | `/ehealth/submissions?status=&from=&to=&search=&kind=` | вихідні задачі: `items[{id, orderId, orderNumber, patientName, referralNumber, kind SUBMIT_DR\|COMPLETE_SR\|CANCEL_DR, kindLabel, status NEW\|SENDING\|WAITING_JOB\|DONE\|FAILED\|DEAD, statusLabel, attempts, pollAttempts, nextAttemptAt, lastError, errorCode, jobId, ehealthReportId, canRetry, canCancel, createdOn}]`, `notSent[]` (видані замовлення, які ще не надсилались; без `status` або `status=NOT_SENT`), `summary{статус: кількість}`, `mode`. `search` — номер направлення (е-/паперового), замовлення або пацієнт; `from/to` — дата створення задачі |
| POST | `/ehealth/outbox/{id}/retry` | `FAILED`/`DEAD` → `NEW` (лічильники скидаються); інакше 409. Потрібна сесія L2 |
| POST | `/ehealth/outbox/{id}/cancel` | `NEW`/`FAILED`/`DEAD` → `DEAD` (`CANCELLED_BY_USER`), підписаний пакет зберігається; передану в ЕСОЗ задачу (`SENDING`/`WAITING_JOB`/`DONE`) скасувати не можна — 409 |
| POST | `/ehealth/outbox/run` | `{processed}`: негайний прохід черги (кнопка «Обробити зараз»; воркер робить це сам) |
| GET | `/ehealth/sign-queue?search=&from=&to=` | **Черга підпису**: виконані (`RELEASED`) замовлення з кодом ЄСОЗ і висновком, ще не відправлені: `{total, ready, items[{orderId, orderNumber, patientName, releasedAt, waitingDays, ehealthStatus, ehealthLabel, ready, problems[]}], batchLimit (100), serverSideSigning, signer MOCK\|KEP, simulated}`. Ролі: LAB_DOCTOR, LAB_ADMIN |
| POST | `/ehealth/sign-queue/prepare` | `{orderIds[]}` (≤ 100; 400 — порожньо, 413 — більше) → `{results[{orderId, ok, error, prepared}], ok, failed}`: пакети пачки для підпису; помилка одного замовлення не зупиняє решту |
| POST | `/ehealth/sign-queue/submit` | `{items[{orderId, signedData, signer}]}` → `{results[{orderId, ok, error}], ok, failed}`: пачка підписаних пакетів у вихідну чергу (кожен перевіряється як при `/orders/{id}/ehealth/submit`) |
| POST | `/ehealth/sign-queue/sign` | `{orderIds[]}` → як вище: серверний підпис (`IEhealthSigner`) і постановка в чергу; 409 `server-signing-disabled`, якщо підписувач не підтримує серверний підпис (реальна бібліотека КЕП у браузері) |
| GET | `/ehealth/signers` | `{default, items[{keySource WORKSTATION\|CLOUD\|DIIA, label, signer MOCK\|KEP\|CLOUD\|DIIA, interactive, serverSide, simulated}], simulated}`: способи підпису КЕП (у Mock/Replay — усі три, імітовані) |
| POST | `/ehealth/sign-sessions` | `{orderIds[] (≤100), keySource?}` → сесія `{id, keySource, keySourceLabel, signer, state AWAITING_USER\|COMPLETED\|FAILED\|EXPIRED, stateLabel, userAction{kind QR\|DEEPLINK\|PUSH, url, hint}?, expiresAt, results[{orderId, ok, error}], ok, failed, error}`. Пакети готуються як у `prepare`; неінтерактивний серверний спосіб (імітація) завершує сесію одразу й ставить пакети в чергу. 400 `sign-method-unavailable` — невідомий/невимкнений спосіб; 409 `browser-signing-required` — ключ на робочому місці без серверного сховища (підпис у браузері через `sign-queue`); 409 `nothing-to-sign`; 409 `ehealth-not-configured` — бібліотеку КЕП не підключено |
| GET | `/ehealth/sign-sessions/{id}` | опитування: інтерактивні способи (хмарний КЕП, Дія) після підтвердження → `COMPLETED` і пакети в черзі `SUBMIT_DR`. Перехід зі стану `AWAITING_USER` атомарний — повторні опитування нічого не ставлять удруге. Підпис особистий: чужа сесія — 403 |
| POST | `/ehealth/service-requests/find` | `{requisition? \| serviceRequestId? \| patientIpn? (10 цифр), status?}` → `{by requisition\|id\|ipn, mode, simulated, items[{id, requisition, status, category, serviceCode, serviceName, expiresAt, programId, programProcessingStatus, remainingQuantity, usedByLegalEntity, patientId, identity{lastName, gender}}]}`. ІПН — лише в тілі, у журналі обміну маскується, факт пошуку — в аудиті без ІПН. Пошук за ІПН — **припущення** (немає в контракті проксі): працює в Mock/Replay, у реальних режимах — 409 `ehealth-not-configured` до звірки. 400 `ehealth-lookup-invalid` — невірні критерії |
| POST | `/orders/{id}/ehealth/specimens/prepare` | пакети Specimen для проб замовлення: `{orderId, orderNumber, patientId, items[{sampleId, barcode, specimenId (UUID v1, не змінюється до відхилення), status READY_TO_SIGN\|PROCESSING\|REGISTERED\|REJECTED\|ERROR\|NOT_READY, label, problems[], package}]}`. Тип зразка — `Ehealth:SpecimenTypes` (код біоматеріалу → `eHealth/specimen_types`) |
| POST | `/orders/{id}/ehealth/specimens/submit` | `{items[{sampleId, signedData, signer}]}` → задачі `CREATE_SPEC` (ключ `CREATE_SPEC:{specimenId}`) → `{results[{sampleId, ok, specimenId, error}], specimens[]}`; повторно відправлений зразок — `ok:false`. Тестовий підпис: `mock-sign {kind: specimen, sampleId}`. Стан зразків — також у `GET /orders/{id}/ehealth/status` (`specimens[]`) |
| GET | `/ehealth/exchange-log?take=` | журнал HTTP-обміну з ЕСОЗ (метод, шлях `/api/...`, стан, тіло запиту без `signed_data` — лише `[base64:N]`, відповідь), `mode` |
| GET | `/referrals/ehealth/lookup?number=&patientId=` | пошук е-направлення: спершу `GET /api/service_requests?requisition=` в ЕСОЗ, далі оновлення дзеркала-кешу; `source: ESOZ \| CACHE`, `canUse`, `problems[]`; ЕСОЗ не знає номера — 404 |

**Сесія ЄСОЗ у ЛІС і безпека (хвиля patho, FR-SGN-004, 010, 014).** `GET /ehealth/session` повертає `state` `active\|none\|expired\|unavailable\|notConfigured`, `session{…}` і `mockLogin` (чи доступна форма входу). Сесія має строк дії `Ehealth:Session:TtlMinutes` (30) і простій `IdleMinutes` (15); прострочена — операції ЄСОЗ (prepare/sign/submit) повертають 401 `ehealth-session-expired`. Журнал обміну `lab_ehealth_exchange_log` має поля `employee_id, login_method (PASSWORD+KEP\|PASSWORD+TOTP\|ESOZ_OAUTH), cert_serial, package_hash, job_id, result` (рядки `LOGIN`: OK/FAILED/LOCKED; `SIGN`: SIGNED; `JOB`: ACCEPTED). Передперевірки prepare (409 `report-not-ready`): замовлення `RELEASED`, показники валідовані, код інтервенції, для стаціонару — `EhealthSubmitInpatient`. Захисні заголовки (`SecurityHeadersMiddleware`, секція `Security:Headers`): `Content-Security-Policy` (режим `CspMode Enforce\|ReportOnly\|Off`, дозволені джерела віджета підпису `SignWidgetOrigins`, типово `https://id.gov.ua`, `frame-ancestors` з `FrameAncestors`), `X-Frame-Options`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `Strict-Transport-Security` (за HTTPS або `X-Forwarded-Proto`); `RequireHttps=true` відхиляє запити без TLS (403 `https-required`, крім `/health`).

**Робота за направленнями і звіти (FR-WRK-001…010, FR-RPT-001…014)**: `GET /work/summary|/work/by-analyzer/{id}|/work/by-patient[/{id}]|/work/by-service[/{code}]` з фільтрами `source, packagesOnly, department, cito, status=active|all, from, to, q` (`to` без часу — включно весь день, як у звітах); `/work/by-patient`: пацієнтів відбирає фільтр, а `total`/`done` («готово N з M») рахуються по всіх невідхилених показниках їхніх замовлень; `/work/by-service/{code}` — колонки в порядку показників у замовленні, далі за кодом, `cells[code].notOrdered=true` — «·» (показник позиції не обрано лікарем); `GET /work/export?view=&key=` (XLSX, ті самі фільтри). `GET /reports` — перелік; `GET /reports/{type}?format=json|xlsx|pdf` для `load, sources, indicators, tat, distribution, unperformed, packages` та звітів завідувача/керівництва `workload` (секції × послуги), `departments` (відділення-замовники), `critical` (критичні значення й дзвінки), `cito` (термінові по місяцях), `rejections` (відхилені проби й скасовані направлення), `management` (зведення по місяцях) — відповідь `{type,title,columns,rows,totalRow,note}`, `totalRow` — підсумковий рядок (у XLSX/PDF виділений жирним), область: направлення за датою замовлення в період, без скасованих (крім `rejections` і `unperformed` — там скасоване замовлення дає причину «Скасування») і без патоморфології; `distribution` — події журналу розподілу лише по тестах вибірки (фільтри джерела/CITO/відділення/пакета/приладу діють і на них); `indicators`/`sources` не рахують скасовані позиції (`lab_order_item.status = CANCELLED`); у рядках `load` є `analyzerId`; `GET /reports/cumulative/{patientId}?from=&to=&group=service|analyzer&abnormalOnly=&format=` (стрілки ↑ ↓ ↑↑ ↓↓, критичні, журнал `lab_report_run` + аудит `REPORT_ACCESS`); `POST /reports/stat-daily/rebuild?from=&to=` (агрегати `lab_stat_daily`).

**Підрозділи, журнали відділень, стадії зразка (FR-SEC-001…010, FR-SMP-020…032)**: `GET|POST /sections`, `GET|PUT|DELETE /sections/{id}` (зміни — LAB_ADMIN; код унікальний → 409; маска має містити `{seqN}`/`{dayseqN}` → 400; видалення з тестами/журналом — лише деактивація `{deleted:false, deactivated:true}`); `GET /sections/{id}/journal?date=&from=&to=&status=&page=&pageSize=` (LAB_STAFF) — `items[]{journalNumber, dayNumber, secondaryNumber, registeredAt, registeredByName, performers[] (хто верифікував), orderNumber, isCito, patientName, barcode, tests[], status}`; `GET /sections/{id}/journal/export?…` — XLSX журналу для паперового дублювання (ті самі фільтри, без пагінації, аудит `EXPORT`); `POST /sections/{id}/journal/renumber-preview` (dry-run); `PUT /sections/journal-entries/{id}/status {status: REGISTERED|IN_PROGRESS|COMPLETED|CANCELLED}` (лабораторні ролі); `GET /orders/{id}/journal-entries`. Позиції журналу створюються при прийомі проби — одна на замовлення+підрозділ+пробу (проба двох підрозділів → дві позиції з власною нумерацією); `autoReleaseVerified=false` — верифікований тест не відкривається пацієнту автоматично. `GET /workflow-templates` (LAB_STAFF), `PUT /workflow-templates/{code} {name, stages[{code,name,isRequired,allowedNext[]}]}` (LAB_ADMIN; коди етапів приводяться до верхнього регістру; дублікати, порожні коди, `allowedNext` на невідомий/попередній етап → 400); типові шаблони CLINICAL, HEMATOLOGY, URINALYSIS, COAGULATION, MICROBIOLOGY, PATHOLOGY, CYTOLOGY (відсутні за кодом досіюються й у наявну БД). `POST /samples/{barcode}/stage {stageCode, note?, temperature?, instrumentId?, data?, retentionDays?}` (LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN): лише вперед; пропуск обов'язкового етапу → 409 (перший етап шаблону вважається виконаним при прийомі); утилізована/відбракована проба → 409; для `STORED`/`ARCHIVED` — `retainUntil` (типово за типом підрозділу: 7 діб; мікробіологія 30; генетика 365; патоморфологія/цитологія 3650; `retentionDays` перекриває), зберігається в `data` події; `GET /samples/{barcode}/stages` → `timeline[]{code, name, isRequired, done, at, minutesFromPrevious}` і `totalMinutes` (TAT за етапами від прийому); `POST /samples/{barcode}/split`, `GET /samples/{barcode}/tree`. Результат із приладу за штрихкодом дочірньої проби шукає тест спершу на ній, далі в тому ж замовленні (батьківська проба).

**Модель даних (нові таблиці [ЛІС])**: `lab_ehealth_intervention`, `lab_intervention_map`, `lab_intervention_map_test`, `lab_analyzer_service`, `lab_order_item`, `lab_order_item_indicator`, `lab_routing_log`, `lab_mis_event_log`, `lab_service_package`, `lab_ehealth_session`, `lab_ehealth_submission`, `lab_stat_daily`, `lab_report_run`; нові колонки `lab_order`, `lab_order_test`, `lab_analyzer`, `lab_analyzer_parameter_map`, `lab_test_profile_item`, `lab_settings` — міграція `db/migrations/R1.1/006_ch21_23_mis_routing_distribution_ehealth_sign.sql`.

### 2.12. Патоморфологія (ТЗ розд. 22; R1.1)
Справа ПГД — замовлення `lab_order` з `lab_department = PATHOLOGY`, `pathology_kind` (BIOPSY | CITO | OPERATIVE | CONSULT), `case_no` (ПГД-РР-NNNN), `sla_due_at`.
Етапи: `RCV → GROSS → PROC → EMB → SECT → STAIN → MICRO → SIGNED`; етап касети — останній виконаний, етап справи — наступний після найменш просунутої касети.
Коди проблем: `container-unlabeled` 422, `containers-not-scanned` 422, `icdo-required` 422, `read-back-required` 422, `report-signed` 409, `block-issued` 409, `duplicate-referral` 409, `signer-mismatch` 422.
Ролі (22.11): прийом/відмова/видача — REGISTRAR, LAB_TECHNICIAN, LAB_ADMIN; вирізка, висновок, ІГХ, підпис, CITO — LAB_DOCTOR, LAB_ADMIN; етапи обробки — LAB_TECHNICIAN, LAB_ADMIN.

| Метод | Шлях | Опис |
|---|---|---|
| POST | `/mis/referrals` з `type=PATHOLOGY` | блок `pathology {kind, operationId?, source, department, doctorName, biopsyKind PRIMARY\|SECONDARY, primaryCaseNo?, clinicalData, clinicalDiagnosis, operationText, markingText, templateName?, form014{…}, objects[{mark, description, localization?, fragments, fixative, takenAt?, fixationStartAt?, labeled}], external?{institution, number, date, slides, blocks}}`; спільні поля (patientId, misReferralId GUID, referralNumber, department, doctorName, icd10, ehealthReferralNumber, partnerName) беруться з направлення; `priority=CITO` → kind CITO. 201 — справа в черзі прийому |
| POST | `/pathology/referrals` | те саме без обгортки МІС |
| GET | `/pathology/incoming` | черга прийому: пацієнт, джерело, тип матеріалу, направник, контейнери (`labeled`, `fixationHours`, `fixationWarning`), знімок п. 1–9 форми |
| POST | `/pathology/incoming/{id}/accept` | `{scannedBarcodes[]}` (штрихкоди або маркування всіх контейнерів) → № справи, SLA (робочі дні; CITO — `PathologyCitoTargetMinutes`), вартість (консультація — скельця × 210, зовнішні блоки/скельця зі штрихкодами), подія `RECEIVED` |
| POST | `/pathology/incoming/{id}/reject` | `{reason (код або назва з довідника), comment}` → `REJECTED`; е-направлення не погашається |
| POST | `/pathology/incoming/{id}/query` | `{text}` → подія `QUERY` направнику |
| POST | `/pathology/incoming/{id}/query-answer` | **хвиля patho** (FR-PAT-002): `{text, author?}` → вхідна подія `QUERY_ANSWER` у `events` справи (до МІС не надсилається) і запис у журнал етапів; 409, якщо запиту `QUERY` не було; право `lab.pathology_query_answer` |
| GET | `/pathology/cases/{id}/labels.pdf?what=all\|containers\|blocks\|slides&size=` | етикетки контейнерів (PO…), касет (PB…), скелець (PS…) (FR-PAT-006); 409, якщо ще немає що друкувати; право `lab.pathology_labels_print` |
| GET | `/pathology/reagent-lots?code=` | лоти складу без приладу (антитіла, реагенти ПГД): `{id, code, reagentName, lotNumber, expiryDate, testsRemaining, expired, usable}` |
| POST | `/pathology/slides/{id}/reagent` | списання реагенту на скельце (FR-PAT-027): `{lotId?}` (порожньо — FEFO за маркером/методикою) → `{lotNumber, expiry, units, remaining, warning?}`; 409 `reagent-lot-not-found\|reagent-expired\|reagent-insufficient`, 409 «уже списано»; право `lab.pathology_reagent_write_off` |
| GET | `/pathology/archive/tasks?status=OPEN\|DONE\|all` | задачі завідувачу за простроченим поверненням блока (FR-PAT-072): `{id, kind OVERDUE_RETURN, assigneeRole HEAD, text, dueBack, status, caseNo, blockId, issueId}`; задачі формуються при зверненні до списку й зведення (`archiveTasks`), одна на видачу |
| POST | `/pathology/archive/tasks/{id}/close` | `{note}` (обов'язково); 409, якщо вже закрито; повернення блока закриває задачу автоматично; право `lab.pathology_archive_task_close` |
| PUT | `/pathology/icdo` | `{axis TOPO\|MORPH, code, name, version?}` — додати або змінити код МКХ-О (TOPO `C50`/`C50.4`, MORPH `8500/3`) (FR-PAT-101); право `lab.pathology_icdo_edit` |
| DELETE | `/pathology/icdo/{axis}/{code}` | 204; 409, якщо код використано у висновках |
| POST/GET/DELETE | `/pathology/slides/{id}/wsi/image` | файл зображення скельця в ЛІС (FR-PAT-028): multipart, поле `file`, ліміт `Lab:Wsi:MaxUploadMb` (типово 4096; JPEG, PNG, TIFF, WebP, DICOM, файли сканера); `{imageId, sha256, sizeBytes, contentType, format, viewer {id, status, width, height, levels, mppX, mppY, error}}`; з файлу будується піраміда тайлів DZI (`viewer.status`: `READY` \| `PROCESSING` \| `UNSUPPORTED` \| `FAILED`); нове завантаження замінює попереднє; модуль `pathology_ext`, право `PathologyExtAttachWsi` |
| GET | `/pathology/slides/{id}/dzi` | **Переглядач скелець**: `{slideId, caseId, caseNo, code, blockCode, stainMethod, isIhc, marker, magnification, scanner, externalUrl, image {id, status, fileName, sizeBytes, width, height, tileSize 254, overlap 1, levels, format "jpg", mppX, mppY, objectivePower, error} \| null}`; `?format=xml` — DZI-дескриптор готової піраміди (409, якщо не готова). Перервану побудову й втрачені тайли сервер відновлює з оригіналу. Право `PathologyRead` |
| GET | `/pathology/slides/{id}/tiles/{level}/{col}_{row}.jpg` | тайл піраміди (рівень 0 — 1×1 px, найдетальніший — `levels-1`); 404 поза пірамідою; `Cache-Control: private, max-age=86400`. Право `PathologyRead` |
| PUT | `/pathology/slides/{id}/wsi/meta` | калібрування: `{magnification 1…200, mppX, mppY}` (мкм/піксель, більше 0 і до 100; `mppY` типово = `mppX`) → дескриптор; перераховує виміри анотацій. Право `PathologyWsiAttach` |
| GET/POST | `/pathology/slides/{id}/annotations` | анотації лікаря: `{kind POINT\|RECT\|POLYGON\|RULER\|TEXT, points [[x,y],…], label, color #rrggbb}`; точки — у пікселях повного зображення (POINT/TEXT — 1, RECT/RULER — 2, POLYGON — 3…500); `label` до 512, для TEXT обов'язковий → `{id, slideId, kind, points, label, color, lengthUm, areaUm2, authorId, authorName, createdOn, modifiedOn}`; 409 — зображення не готове. GET — `PathologyRead`, POST — `PathologyReportSave` |
| PUT/DELETE | `/pathology/slide-annotations/{id}` | змінити (передані поля) / видалити анотацію; лише автор (інакше 409). Право `PathologyReportSave` |
| POST/GET | `/pathology/slides/{id}/snapshots` | знімок поля зору для висновку: multipart `file` (PNG або JPEG, до 10 МБ) → `{id, slideId, slideCode, fileName, contentType, sizeBytes, createdOn}` (`lab_order_attachment`, kind `WSI_SNAPSHOT`, пацієнту не показується). POST — `PathologyReportSave`, GET — `PathologyRead`; `GET /pathology/cases/{id}/snapshots` — знімки справи |
| GET/DELETE | `/pathology/snapshots/{id}` | файл знімка / видалення. GET — `PathologyRead`, DELETE — `PathologyReportSave` |
| GET | `/portal/{patientId}/pathology`, `/portal/{patientId}/pathology/{id}/form014.pdf` | кабінет пацієнта (FR-PAT-048): підписані справи пацієнта `{enabled, items[]}` і PDF 014/о; доступ за кодом посилання або роллю співробітника; `PathologyPortalRelease=false` → 403 `portal-release-disabled`, непідписана → 409, чужа справа → 404 |
| PUT | `/pathology/cases/{id}/gross` | + `pathologistId`, `assistantId` (обов'язкові для `finish`), `blocks[].track` (`STANDARD`/`DECALC`), `blocks[].methods[]` (до 5 кодів довідника), `objects[].remainderState` (`NONE`/`KEPT`/`DISCARDED`) + `remainderNote` |
| POST | `/pathology/scan`, `/pathology/cases/{id}/advance` | + `performerId`, `count` (мікротомія); `stage=COVER` — покриття скельця, `stage=DECALC` — лише для блоків `DECALC` |
| POST | `/pathology/cases/{id}/prepare` | цитологія: `{objects:[{objectId, slides:[{method}]}], note}` → скельця `C{yy}-NNNN-n`, етап `STAIN`; лише лаборант |
| POST | `/pathology/cases/{id}/prepare-repeat` | `{reason, method}` — додаткове скельце |
| POST | `/pathology/cases/{id}/screening` | `{assessment: NORMAL/SUSPECT, note}` на етапі `MICRO` |
| GET | `/pathology/cytology/analytics` | непридатні, розбіжність скринер/лікар, TAT, навантаження |
| PUT | `/pathology/methods/{code}/price` | ціна скельця методики в довіднику (Admin); для цитології — вартість приготування, 0 = типова |
| GET | `/pathology/cases?group=cyto|hist` | журнал за групою; направлення `kind=CYTO`, `cytoMaterial`; висновок: `adequacy`, `cytoCategory`, `recommendation` |
| POST | `/pathology/slides/{id}/dispose` | `{reason, recreate}` → скельце `DISPOSED`, за потреби нове тієї ж методики |
| PUT | `/pathology/blocks/{id}/storage` | `{roomId, location}` |
| GET/POST | `/pathology/rooms` | приміщення архіву (POST — Admin) |
| GET | `/pathology/staff` | `{pathologists[], assistants[], current}` для вибору виконавців |
| POST | `/pathology/cases/{id}/dispatch`, GET `/pathology/cases/{id}/dispatches` | `{address}` → `{id, address, status, error?, version}`; лише для підписаної справи (409 до підпису), хибна адреса — 400. Лист із текстом висновку йде через SMTP-канал сповіщень (`Notify:Email`, той самий `ISmtpTransport`, що й для звітів за розкладом): `SENT` — лист передано; `FAILED` — постійна відмова пошти; `QUEUED` — канал пошти не налаштовано (`error` = «Канал електронної пошти не налаштовано») або тимчасовий збій. Запис зберігається в `lab_path_dispatch` |
| POST | `/pathology/blocks/{id}/issue` | + `scope` (`EXTERNAL`/`INTERNAL`), `recipientUnit` (обов'язково для `INTERNAL`) |
| POST | `/pathology/cases/{id}/report/addendum` | + тип `CONSULT` з `consultantName` |
| GET | `/pathology/cases?stage=RCV\|…\|SIGNED\|work\|lab\|cito\|overdue&src=&q=` | журнал: `tiles{stage: n}`, `total, inWork, overdue, cito, lab, incoming`, `items[]` (CITO і прострочені вгорі) |
| GET | `/pathology/summary` | бейджі меню; також `pathologyIncoming, pathologyCito, pathologyOverdue` у `/worklist/summary` |
| GET | `/pathology/cases/{id}` | id — id замовлення, № справи або `misReferralId`: шапка, `stages[]`, `citoTimer`, направлення, об'єкти → блоки → скельця, `totals`, чернетка висновку, `composedText`, `reflex[]`, `versions[]`, `preliminary`, `citoNotices[]`, `stageLog[]`, `events[]` |
| PUT | `/pathology/cases/{id}/gross` (= POST `…/blocks`) | `{macro, templateName, objects[{objectId, blocks[{pieces}]}], finish}`; finish → скельця Г-Е, вартість 420 + 140 × (блоків − 1) (+900 CITO), етап PROC, `STAGE_CHANGED` |
| POST | `/pathology/scan` | `{barcode, stage?, device?}` — етап касети/скельця; `/pathology/cases/{id}/advance {stage}` — етап для всіх касет |
| POST | `/pathology/cases/{id}/additional` | `{blockId, methods[] (коди/назви з lab_stain_method), source LAB\|MIS\|MDK}` → скельця «ІГХ в роботі», ціна, SLA +3 роб. дні, `ADDITIONAL_STUDY_ORDERED`; виданий блок — 409 |
| POST | `/pathology/slides/{id}/ready` | ІГХ-скельце готове |
| PUT | `/pathology/cases/{id}/report` | `{macro, micro, conclusionText, icd10, icdoTopo, icdoMorph, grade, pt, pn, lnTotal, lnPositive, margin, lvi, pni, ihc[{marker, slideId, resultText, score, unit}]}`; після підпису — 409 |
| POST | `…/report/preliminary` | `{text}` → `RESULT_PRELIMINARY` |
| POST | `…/report/sign` | `{signer{drfo, name, certSerial, validTo}}` (демонстраційний сертифікат — `GET /ehealth/session`.testCertificate у режимах Mock/Replay і на демо-стенді `Lab:Hokl:Enabled`/`Lab:StandConsole:Enabled` за будь-якого режиму ЄСОЗ; інакше SPA відкриває вибір особистого ключа КЕП — файл, апаратний ключ, віджет ІІТ — і бере підписувача з сертифіката ключа) → `RELEASED`, блоки в архів, `RESULT_FINAL`; неочікувана злоякісність (морфологія /3, /6 при клінічному діагнозі не C/D0) → `CRITICAL_RESULT`; `warnings[]` — ІГХ без результату |
| POST | `…/report/addendum` | `{type IHC\|MOLECULAR\|REVIEW\|CORRECTION\|CONSULT, text, reason (обов'язково для CORRECTION), changesDiagnosis, icd10?, icdoTopo?, icdoMorph?, ihc[], signer}` → нова версія vN, `ADDENDUM {payload, notifyMdk}` |
| POST | `/pathology/cases/{id}/cito-notice` | `{text, notifiedPerson, method PHONE\|INTERCOM\|IN_PERSON, readBack}`; без read-back — 422; `CRITICAL_RESULT {operationId, minutesFromReceipt}` і аудит |
| GET | `/pathology/archive?status=ARCHIVED\|ISSUED\|overdue&q=` | блоки підписаних справ, місце зберігання, видача |

**Розширення патоморфології** (cl/wc3, ТЗ 22.4–22.9; модуль клініки `pathology_ext`, у профілі «ХОЦО» вимкнений; при вимкненому модулі всі ендпоінти цієї таблиці → 404 `MODULE_DISABLED`; читання — Admin/Doctor/Technician, зміни — за ролями в рядках):

| Метод | Шлях | Опис |
|---|---|---|
| POST | `…/report/sign` (**подвійний підпис**, FR-PAT-046) | Якщо в `pathDoubleSignTypes` є тип справи (`FIRST_MALIGNANT` — злоякісна морфологія `/3`, `/6`, у пацієнта немає раніше підписаної злоякісної справи; `CONSULT` — консультація препаратів), перший виклик фіксує перший підпис КЕП (`lab_path_report.first_signed_*`, аудит `PATH_FIRST_SIGN`) і відповідає `{awaitingSecondSignature: true, warnings, case}`: справа лишається `MICRO`, подій `RESULT_FINAL` немає. Другий виклик іншим патоморфологом завершує підпис (звичайний `RELEASED`, `RESULT_FINAL`). Той самий співробітник удруге → 409 `second-signer-required`. Зміна тексту висновку (`PUT …/report`) скидає перший підпис (`PATH_FIRST_SIGN_RESET`). У `GET …/cases/{id}`: `doubleSign {enabled, types[], reason, reasonLabel, awaitingSecondSignature, firstSignedBy, firstSignedById, firstSignedAt}` |
| PUT/DELETE | `/pathology/slides/{id}/wsi` | **WSI** (FR-PAT-028): `{url (http/https, до 512), format SVS\|NDPI\|MRXS\|TIFF\|DICOM\|OTHER, scanner, magnification 5…100, scannedAt, note}`; посилання на зовнішній переглядач сканера та метадані (зображення переглядаються у вбудованому «Переглядачі скелець», див. `/pathology/slides/{id}/dzi`). У картці справи скельце має `wsi {url, format, scanner, magnification, scannedAt, attachedAt, note}`. GET `/pathology/cases/{id}/wsi` — перелік. Ролі: Admin/Doctor/Technician; утилізоване скельце → 409 |
| POST | `/pathology/slides/{id}/control` | контрольне скельце ІГХ: `{result PASS\|FAIL}` (порожньо — зняти); не-ІГХ скельце → 409 |
| POST | `/pathology/cases/{id}/cito-discrepancy` | розбіжність терміновий/плановий висновок (FR-PAT-063): `{level NONE\|MINOR\|MAJOR, note}` (для `MINOR`/`MAJOR` опис обов'язковий); лише підписана справа `CITO`; Doctor/Admin |
| POST | `/pathology/blocks/{id}/send-out` | **направлення блока в зовнішню лабораторію** (FR-PAT-029): `{performerId (lab_performer, EXTERNAL, активний), purpose, dueAt?, externalNumber?, note?}` → 201 `{id, status SENT, …}`; один активний send-out на блок (409); виданий/зовнішній блок → 409 |
| GET | `/pathology/send-outs?status=SENT\|RETURNED\|CANCELLED&caseId=` | перелік направлень блоків (`overdue` за `dueAt`) |
| POST | `/pathology/send-outs/{id}/return` | `{resultText, changesDiagnosis, reason, signer}`: підписана справа → доповнення `MOLECULAR` (КЕП `signer` обов'язковий; нова версія vN, `ADDENDUM`), `addendumVersion` у відповіді; непідписана справа → результат лише зберігається (статус `RETURNED`); помилка підпису лишає направлення `SENT`. POST `/pathology/send-outs/{id}/cancel` — лише `SENT` |
| GET/POST/PUT | `/pathology/devices`, `/pathology/devices/{id}` | **пристрої обробки** (FR-PAT-115): `{code, name, kind PROCESSOR\|EMBEDDER\|MICROTOME\|STAINER\|OTHER, isActive}`; запис — Admin; `GET ?all=true` включно з виведеними. `device` у `POST /pathology/scan` та `…/advance`: збіг за кодом/назвою з довідника → у журналі назва пристрою; вид пристрою має відповідати етапу (інакше 422 `device-stage-mismatch`), виведений → 409 `device-inactive`; текст поза довідником приймається як є |
| GET | `/pathology/blocks/{id}/history` | історія блока: етап, `executor`, `device`, час, примітка (включно з відмітками WSI та send-out) |
| GET | `/pathology/analytics?from=&to=&kind=` | **аналітика якості** (FR-PAT-091…093) за період (за датою направлення; типово 90 діб): `tat[]` за типом матеріалу — відрізки `receiptToGross`, `grossToSlides` (до останнього фарбування), `slidesToConclusion`, `conclusionToIssue` (видача = перша розсилка висновку), `receiptToConclusion`, кожен `{count, medianHours, p90Hours}` (P90 — найближчий ранг); `quality {rejected{count, decided, sharePercent, byReason[]}, citoDiscrepancy, addenda{changedDiagnosis…}, recuts, ihcControl}`; `workload {pathologists[{cases, blocks, slides, signed}], technicians[{cases, blocks, slides, operations}]}`; Admin/Doctor/Technician |
| POST | `/pathology/blocks/{id}/issue`, `/pathology/blocks/{id}/return` | `{recipient, document, purpose, dueBack}`; повернення |
| GET | `/pathology/dictionaries` | шаблони, МКХ-О (топографія/морфологія), методики та ІГХ з цінами, reflex-правила, типи матеріалу (SLA, група послуг), фіксатори, причини відмови, тарифи |
| GET | `/pathology/cases/{id}/form014`, `/pathology/cases/{id}/form014.pdf?sides=1,2` | поля обох сторін форми 014/о; до підпису п. 18 і підписи порожні; PDF A4 альбомна. Хвиля patho: `sources{поле→«МІС: …»\|«ЛІС: …»}` (FR-PAT-083), `continuation[]` — ключі п. 17/18, текст яких понад 900 знаків або 12 рядків друкується на сторінці «Продовження п. 17/18» (FR-PAT-082) |

Payload `RESULT_FINAL` / `ADDENDUM.payload`: `caseNo, version, kind, addendumType, signedAt, signedBy, conclusionText, icd10, icdoTopo, icdoMorph, grade, pT, pN, lnTotal, lnPositive, margin, lvi, pni, ihc[], changesDiagnosis, reason`.

**Цитологія: один потік (хвиля patho, ТЗ 22.19).** Нові інтеграції та інтерфейс використовують цитологію як вид справи ПГД: `POST /mis/referrals` з `type=PATHOLOGY`, `pathology.kind=CYTO`, `cytoMaterial`, гінекологічним анамнезом (`cycleDay`, `lastMenstrualDate`, `menopauseState`) і `resultEmail`; журнал `GET /pathology/cases?group=cyto`, приготування/скринінг/висновок — `/pathology/cases/{id}/prepare|screening|report`. Окремий API 22-Ц (`/cytology/*`, `type=CYTOLOGY`) збережено без змін лише для сумісності вже створених справ (`C-…`); у вебі `/laboratory/cytology` перенаправляється на `/laboratory/pathology/cytology`, старі справи доступні через `/laboratory/cytology/legacy`.

**Модель даних (нові таблиці [ЛІС])**: `lab_path_referral`, `lab_path_object`, `lab_path_block`, `lab_path_slide`, `lab_path_stage_log`, `lab_path_report`, `lab_path_ihc_result`, `lab_path_cito_notice`, `lab_path_issue`; довідники `lab_path_template`, `dct_icdo`, `lab_stain_method`, `lab_ihc_reflex_rule`, `lab_path_material_type`, `lab_fixative`, `lab_path_reject_reason` (сід `db/seed/pathology.json`) — міграція `db/migrations/R1.1/007_ch22_pathology.sql`.

## 3. API коннектора `/api/v1/lab/connector/*` (авторизація `X-MedLink-ApiKey`)

| Метод | Шлях | Тіло | Відповідь |
|---|---|---|---|
| POST | `/connector/register` | `{installKey, hostName, osDescription, version}` | `{connectorId, apiKey, serverTimeUtc}` (installKey стає використаним) |
| GET | `/connector/config` | — | `ConnectorConfigDto` (нижче) |
| POST | `/connector/heartbeat` | `{version, uptimeSec, bufferedCount, analyzers:[{analyzerId, isConnected, lastMessageAt?, lastError?}]}` | `{serverTimeUtc, configVersion, commands:[{type:"RELOAD_CONFIG"|"RESTART"|"SEND_TEST_MESSAGE", payload?}]}` |
| GET | `/connector/orders/by-barcode/{barcode}?analyzerId=` | — | `AnalyzerOrderDto` або 404 |
| GET | `/connector/orders/pending?analyzerId=&receivedOnly=` | — | `[AnalyzerOrderDto]` для приладів без режиму запиту (batch download); типово — пробірки від забору (COLLECTED, IN_TRANSIT) до роботи; `receivedOnly=true` — лише прийняті в лабораторії (RECEIVED, PROCESSING) |
| POST | `/connector/results` | `AnalyzerResultsBatchDto` | `{accepted, matched, duplicates, unmatched:[{barcode, analyzerCode, reason}], created:[orderTestId]}` (`duplicates` — пропущено як повторну доставку того самого `rawMessageId`: перевіряється за всією історією показника — поточний результат, усі спроби й події, тож повтор не затирає виправлення лаборанта; `rawMessageId` коннектора — сталий ключ повідомлення UUID з перших 16 байт `sha256(analyzerId LF rawText)`; повтор іншого повідомлення для виправленого вручну результату потрапляє в незіставлені з причиною) |
| POST | `/connector/messages` | `{analyzerId, direction, protocol, rawText, receivedAt, parsedOk, error?, messageKey?}` | 202 (`messageKey` = UUID (32 hex) з перших 16 байт sha256(`analyzerId` + LF + `rawText`); повтор з тим самим ключем не створює дубль і повертає той самий `id`) |
| POST | `/connector/logs` | `{entries:[{at, level, message, analyzerId?}]}` | 202 |
| POST | `/connector/device-status` | `{analyzerId, state: OK\|WARNING\|ERROR, code?, message?, reagentLevels?[{name, percent?, remaining?}], at?}` | `{analyzerId, techState, eventId?}` — технічний стан у паспорті обладнання |

```jsonc
// ConnectorConfigDto
{
  "connectorId": "…", "configVersion": 17, "pollIntervalSec": 30, "heartbeatIntervalSec": 30,
  "analyzers": [{
    "analyzerId": "…", "code": "SYSMEX_XN", "name": "Sysmex XN-1000", "typeCode": "SYSMEXXN",
    "protocol": "ASTM",               // ASTM | ASTM_ASK | ASTM2 | HL7 | TEXT | HUMA5L | UC1000 | CYAN | JUNIOR | IRIS | RAPID | FUJI | TXT | FILE
    "connection": { "mode": "TCP", "host": "192.168.1.101", "port": 5100, "isServer": true,
                    "comPort": null, "baudRate": 9600, "parity": "None", "dataBits": 8, "stopBits": "One", "flowControl": "None",
                    "filePath": null, "filePollSec": 10 },
    "framing": { "bopBase64": null, "eopBase64": null, "checksum": true, "sleepMs": 100, "maxFrameLen": 240, "ackAfterRecord": true },
    "autoQueryOrders": true, "orderTemplate": "SYSMEX_XN",
    "keepFullBarcode": false,         // налаштування лабораторії acceptLongBarcodes: не обрізати 12-значний штрихкод (FUJI, APOTI, ElytePlus, MEK-7300)
    "parameterMap": [{ "analyzerCode": "WBC", "testCode": "WBC", "factor": 1.0, "offset": 0.0, "unitOverride": null }]
  }]
}
// AnalyzerOrderDto
{ "barcode": "10260048", "orderNumber": "1026-004812", "priority": "R|S", "sampleType": "Serum",
  "patient": { "id": "…", "lastName": "Коваленко", "firstName": "Олена", "birthDate": "1985-04-12", "gender": "F", "lastNameLatin": "Kovalenko", "firstNameLatin": "Olena" },
  "tests": [{ "testCode": "GLU", "analyzerCode": "GLU", "dilution": null }] }
// AnalyzerResultsBatchDto
{ "analyzerId": "…", "receivedAt": "…", "rawMessageId": "…", "isQc": false,
  "valuesConverted": true,            // коннектор уже застосував factor/offset/unitOverride — сервер не перераховує вдруге
  "results": [{ "barcode": "10260048", "analyzerCode": "16611", "alternateCode": "PH", "value": "7.45", "unit": "10*9/L", "flags": "N", "measuredAt": "…", "referenceText": "4.0^9.0", "qcLotNumber": null }] }
```

**Від приладу до ЛІС (FX-anz, 01.12.2026).** Коннектор надсилає `connector/device-status` сам, коли прилад передав стан:
HL7 `ESU^U01`/`INR^U14` (EQU-3 стан, EQU-5 тривога W/S/C/E, EQU-2 час, ISD-3 `код^текст`, INV — реагенти: назва INV-1, початковий об'єм INV-7, залишок INV-9/INV-8)
та ASTM-записи виробника `M|n|DEVSTAT|стан|код|текст|час` і `M|n|REAGENT|назва|відсоток|залишок`; недоставлене — через офлайн-буфер (`kind = device-status`).
Mindray HL7: `MSH-16 = 2` — результат контролю якості, лот — OBR-3. Журнал коннектора (`connector/logs`) надсилається пакетами кожні 15 с:
сесії приладів (`Analyzer.*`) від рівня Information, решта — від Warning. «На зв'язку» в довіднику аналізаторів (`isOnline`) — лише коли прилад приєднано
до коннектора, коннектор надсилає heartbeat і повідомив про з'єднання з приладом; монітор знімає ознаку з приладів без коннектора або з мовчазним коннектором.
Аналізатор має `ordersSupported` (`false`, якщо шаблон замовлення `NONE` — «Завантаження замовлень не підтримується приладом»).
Нові шаблони замовлень на запит приладу: `BIOSYSTEMS` (BA200/BA400/A15, LIS2-A2), `IFLASH` (YHLO iFlash, штрихкод в O-4), `ERBA` (XL-серія, штрихкод у P-3 та O-3);
`ACCESS2` → `BECKMAN_ACCESS`, `VITROS5600` → `ASTM_GENERIC`, `MINDRAY3100` → `MINDRAY_HL7`.
Робочий лист: `resultSource` (`ANALYZER` — результат має первинне повідомлення приладу, `MANUAL` — введений вручну), фільтр `GET /worklist?resultSource=ANALYZER|MANUAL`;
автоверифікація пише в аудит `AUTO_VERIFIED` з `source` і `rawMessageId`.

Логіка сервера при `POST /connector/results`: знайти пробу за штрихкодом → знайти `LabOrderTest` за `parameterMap.testCode` (fallback: `LabReferenceLayer.analyzerCode` / `LabTestDefinition.code`) за **основним** кодом `analyzerCode`; лише якщо його не знайдено — тим самим ланцюжком за **запасним** `alternateCode` (Mindray: основний — числовий код OBX-3.1 `16611`, запасний — мнемоніка OBX-3.2 `PH`; для Mindray ASTM основний лишився мнемонікою `HGB`, запасний — LOINC `718-7`); кожне зіставлення за запасним кодом записується в журнал обміну аналізатора (`lab_analyzer_message`, `direction = SYS`) → застосувати `factor/offset` (лише якщо `valuesConverted = false`) → повторна доставка з офлайн-буфера (той самий `rawMessageId` уже записаний у результаті цього аналізатора або в `lab_unmatched_results`) пропускається й рахується в `duplicates` → записати результат через той самий конвеєр, що й ручне введення (норми, прапорець, delta, reflex, автоверифікація) → `analyzerFlags` із приладу. Для `isQc=true` — результат іде у `/qc/results` за лотом. Невідомі штрихкоди повертаються в `unmatched` і зберігаються у `lab_unmatched_results` для ручного зв'язування (`GET /results/unmatched`, `POST /results/unmatched/{id}/link {orderTestId}`).

## 4. Спільна бібліотека `MedLink.LIS.Core` (використовують API, коннектор, тести)

Проєкт класової бібліотеки .NET 8 (без залежності від ASP.NET). Простір імен `MedLink.LIS.Core.Protocols`:
- `AstmFrameCodec` — кадрування ENQ/ACK/NAK/STX/ETX/ETB/EOT, контрольна сума mod 256 (як `CalcCRC` Delphi), розбиття на кадри ≤240 символів з нумерацією 1..7, збирання багатокадрових повідомлень.
- `AstmMessage {Records: H,P,O,R,Q,C,L}` + `AstmParser.Parse(string)` → `AnalyzerInboundMessage {Kind: Query|Results|Other, Barcode, Patient?, Results[]}`.
- `Hl7Message` + `Hl7Parser` (MSH, PID, OBR, OBX, QRD, SPM), `MllpCodec` (VT…FS CR), `Hl7AckBuilder`, `Hl7OrderBuilder` (Mindray DSR^Q03 / ORM^O01 / OML^O21).
- `TextProtocolFramer(bop, eop)` — універсальний рамкувальник для TEXT/HUMA5L/UC1000/CYAN/FUJI/RAPID/IRIS/TXT з Simplex (`bop`/`eop` base64), парсери `RapidParser`, `FujiParser`, `UrisysParser`, `IntegraParser`, `CyanParser`, `GenericKeyValueParser`.
- `IAnalyzerOrderBuilder` + реалізації за `orderTemplate`: `AstmGenericOrderBuilder`, `CobasOrderBuilder` (c111/c311/e411 TSDWN^REPLY), `SysmexOrderBuilder` (XN/XS/CS-2500/CA-600), `PentraOrderBuilder`, `TosohOrderBuilder`, `BioKselOrderBuilder`, `StagoOrderBuilder`, `MaglumiOrderBuilder`, `HumaStarOrderBuilder`, `BeckmanAccessOrderBuilder`, `MindrayAstmOrderBuilder`, `MindrayHl7OrderBuilder`, `IntegraOrderBuilder`, `PrestigeOrderBuilder`, `RapidOrderBuilder` — перенесення `gen_lab_order` Simplex.
- `AnalyzerInboundMessage.AddResult` + `AnalyzerTextRepair` — єдина точка додавання результату з приладу: виправляє подвійне кодування (UTF-8, прочитане як Latin-1), нормалізує одиниці `10&S&9/L` → `10*9/L` (UCUM), пропускає недійсні значення `****` із попередженням у `Warnings`, попереджає про відсутній штрихкод; значення в дужках (`-(0mg/dL)`) і десяткова кома передаються як є.
- `AnalyzerProfileCatalog` — 65 профілів із `ac_analyzer_type` (код, назва, exchType, bop/eop, controlSum, sleep, orderTemplate, parserKind) як вбудований JSON-ресурс `analyzer_types.json` (також сід для API).

Простір імен `MedLink.LIS.Core.Clinical`: `NormsCascadeResolver`, `ResultFlagger`, `DeltaCheckEvaluator`, `AutoVerificationEngine`, `ReflexRuleEngine`, `WestgardEvaluator`, `QcStatistics`, `EucastInterpreter`, `TatCalculator`.
Простір імен `MedLink.LIS.Core.Barcodes`: `TubeBarcodeGenerator` (Simplex EAN-8-like), `Code128Svg`, `ZplLabelBuilder` (40×25 мм), `QrSvg` (для бланка).
Простір імен `MedLink.LIS.Core.Contracts`: усі DTO з розділу 3 (спільні для API та коннектора).

## 5. Фронтенд `src/MedLink.LIS.Web`

- Стек **строго як в evomis/src/App.View**: Quasar CLI v1 (`@quasar/app` 1.x, webpack) + Quasar Framework **1.15.3** + Vue **2.6**, Vue Router 3, Vuex 3, axios, `quasar.variables.styl` (stylus) із токенами evomis (`$primary: #4274A7`, градієнт `#0178BC→#318F94→#5EC58C`, темний drawer `#212121`, Source Sans Pro, Material Icons + Font Awesome 5). Структура каталогів повторює evomis: `src/layouts/baseLayout/BaseLayout.vue`, `src/components/baseElements/menuDrawer.vue`, `src/pages/laboratory/*`, `src/pages/dictionaries/*`, `src/router/routes.js` (+ `laboratoryRoutes.js`), `src/store/modules/laboratory.js`, `src/services/labApiService.js`, `src/boot/axios.js`. Node 22 → `NODE_OPTIONS=--openssl-legacy-provider` у npm-скриптах.
- `process.env.API_BASE` (`/api/v1/lab`); вхід через сервер ідентифікації (`oidc-client`, клієнт `MisFront`, `boot/oidc.js`) або заглушку стенда, токен `Authorization: Bearer` додає `boot/axios.js`; після входу — вибір профілю (`/api/account/*`).
- Маршрути: `/laboratory/dashboard`, `/laboratory/orders` (реєстрація + черга), `/laboratory/orders/:id`, `/laboratory/phlebotomy`, `/laboratory/logistics`, `/laboratory/courier-routes` (модуль preanalytics), `/laboratory/workstation`, `/laboratory/validation`, `/laboratory/quality-control`, `/laboratory/biobank`, `/laboratory/reagents`, `/laboratory/microbiology`, `/laboratory/analytics-tat`, `/laboratory/analyzers` (аналізатори + коннектори + журнал обміну + симулятор), `/laboratory/norms` (каталог послуг, картка послуги, резолвер), `/laboratory/dictionaries/*`, `/laboratory/admin/users`, `/laboratory/admin/settings`, `/laboratory/audit`, `/portal` (кабінет пацієнта: OTP, список, результат, тренд, PDF).
- Збірка: `quasar build` → `dist/spa` копіюється в `src/MedLink.LIS.Api/wwwroot` (скрипт `build.sh` / `build.ps1` у корені). Перенесення в evomis: копіювання `src/pages/laboratory`, `src/pages/dictionaries`, `src/store/modules/laboratory.js`, `src/services/labApiService.js`, реєстрація `laboratoryRoutes.js` та пункту меню в `menuDrawer.vue`.

## 6. Коннектор `src/MedLink.LabConnector`

- Команди CLI: `MedLink.LabConnector run` (служба), `setup --server https://lis.example.ua --install-key XXXX [--name "Лаб ПК 1"]` (реєстрація, запис `appsettings.local.json`), `test --analyzer CODE --file sample.txt` (прогнати повідомлення через парсер), `status`, `install-service` / `uninstall-service` (Windows sc / systemd).
- Конфігурація: `appsettings.json` (локальні переоприділення) + конфіг із сервера (`GET /connector/config`, кешується у `data/config.cache.json` для роботи офлайн). Якщо сервер недоступний при старті — працює за кешем (сторінка статусу: «Режим роботи: офлайн, кеш версії N»); кешу немає — лише локальні аналізатори або жодного, тільки спроби heartbeat і пояснення на сторінці статусу (FR-CON-005). `RELOAD_CONFIG` (команда heartbeat або кнопка) перечитує конфіг і перезапускає лише змінені сесії (FR-CON-004).
- Офлайн-буфер `data/offline_buffer.db` (таблиця `outbox`: `kind, path, payload_json, status pending|failed, next_attempt_at, retry_count, last_error`): пакет результатів записується **до** спроби відправки й видаляється лише після HTTP 2xx (FR-CON-001); фонова служба відправляє FIFO пакетами ≤ 200 з затримкою 1, 2, 4 … 300 с після невдач; 4xx (крім 401/403/408/429) — стан `failed`, не повторюється й показується на сторінці статусу (FR-CON-002). Кожен пакет має `rawMessageId` (GUID) — сервер не дублює результат при повторній доставці. Буфер старої версії оновлюється автоматично (додаються колонки).
- Один екземпляр на ПК (mutex + файл блокування + порт, FR-CON-007), попередження про застарілу версію з heartbeat (FR-CON-008).
- Локальна сторінка статусу: `http://localhost:5088/` (стан аналізаторів, останні повідомлення, кнопки «Перечитати конфіг», «Відправити тест») та `GET /status.json`.
- Емулятор приладу `simulate-device --profile sysmex-xn|mindray-bs|coag-ca600|cobas-e411 (--listen PORT | --connect HOST:PORT) [--mode query|download] [--barcodes …|--barcodes-file F|--lis-feed DATA_DIR --analyzer-id ID] [--run-sec 20] [--qc-min 30] [--status-min 10] [--qc-lots …] [--seed N]` — справжній протокол (ASTM E1381/E1394 з ENQ/ACK/контрольною сумою або HL7/MLLP): запит/прийом замовлень, результати за каналами приладу, контроль якості за лотами, стан і реагенти. Служба для стенду — `tools/deploy/device-emulator` (systemd `medlink-device-emulator@<профіль>`).
  - Контроль якості емулятора (ПР-10, 05.12.2026): `--qc-lots lis` — лоти й цілі з ЛІС (`GET /connector/qc/materials`, облікові дані з `--lis-feed DATA_DIR` або `--lis-data DATA_DIR` + `--analyzer-id`), тож контроль не відхиляється «Лот ВКЯ не знайдено» в будь-якій організації. `--qc-at 07:40,13:40 [--qc-tz Europe/Kyiv]` — контроль за розкладом (усі рівні в кожен слот; пропущений більш ніж на 2 год слот не надолужується) замість `--qc-min`; `--qc-fail-rota I/K [--qc-fail-slot 0]` — прилад I з K у свою добу провалює один слот: один показник першого рівня на ±3,6 SD (порушення 1_3s → блокування приладу), решта значень контролю в межах ±1,9 SD.
  - `--control-file F` — файл команд (опитування раз на 2 с за часом зміни; вміст на момент запуску ігнорується): `qc-now`, `qc-fail`, `offline [хв]` (типово 10), `online`, `sample-error [N]` (стан ERROR `S-CLOT` без результатів для N наступних проб), `status-error [текст]`.
  - Розрахункові індекси гематології (MCV, MCH, MCHC мають у довіднику `resultType=CALCULATED`, ЛІС відхиляє для них значення приладу) емулятор не надсилає; еритроцитарні HGB/RBC/HCT узгоджені, тож розраховані ЛІС індекси правдоподібні. `--send-derived` — надсилати їх, як справжній XN (відкрите рішення продукту: брати значення приладу чи розраховувати).
- Інсталятори у `installers/labconnector`: `MedLink_LabConnector_Setup.iss` (Inno Setup, Windows Service, майстер введення сервера та ключа), `install-windows.ps1` (без Inno: розпакувати, зареєструвати службу, прописати ключ), `install-linux.sh` + `.service`, `build-deb.sh`, `Dockerfile`, `publish.sh/.ps1` (self-contained win-x64/linux-x64/linux-arm64).

## 7. Нумерація та формати
- Номер замовлення: `{yyMM}-{000000}` за лічильником, маска з налаштувань.
- Штрихкод пробірки: 8 цифр (Simplex), Code128 на етикетці 40×25 мм (ZPL `^BCN,60,Y,N,N`).
- Штрихкод замовлення ХОЦО (створюється МІС ХОЦО): `200` + LPAD(exec_service_id, 9, '0') — 12 цифр (`HocoBarcode.Format/IsHoco/TryParse`, `MedLink.LIS.Core.Barcodes`). Від приладів приймається повністю, якщо `acceptLongBarcodes = true`.
- QR бланка: `https://{host}/verify/{token}`; `token` = HMAC-SHA256(orderId+releasedAt, secret) base64url.
- Номер невідповідності: `NC-{yy}-{00000}` (нумератор `lab_nonconformity_number`, свій в організації, скидання щороку).
- Код анонімного пацієнта: `A-{yy}-{00000}` (нумератор `lab_anonymous_code`, скидання щороку); показується як «Анонімно A-26-00001».

## 8. API модуля «Інструкції» `/api/v1/guide/*` (MedLink Guide)
Окрема бібліотека `src/MedLink.Guide`, схема БД `guide` (`db/postgres/guide/001_guide_schema.sql`). Опис і конфігурація — `src/MedLink.Guide/README.md`, `docs/GUIDE_MODULE.md`. Користувач (співробітник, роль, тенант) у ЛІС береться з автентифікованого профілю (`LisGuideUserResolver`), а не із заголовків; заголовки `X-MedLink-Employee-Id`, `X-MedLink-Roles`, `X-MedLink-Tenant-Id` — лише для автономного хоста бібліотеки. Шляхи відносні до `PathBase` хоста. Помилки — ProblemDetails.

**Плеєр (відкрито):** `GET apps/{app}/catalog?role=&route=` (опубліковані розділи та інструкції), `GET scenarios/{id}/play` (знімок опублікованої версії з якорями), `POST progress`, `GET progress/me`, `POST anchor-reports` (`ok|healed|missing`), `GET media/{id}`.

**Конструктор (роль редактора або `Guide:AllowAnonymousEditing`):** `POST apps`; `GET apps/{app}/tree`; папки: `POST/PUT/DELETE folders`, `POST folders/{id}/move`; інструкції: `POST/GET/PUT/DELETE scenarios`, `POST scenarios/{id}/duplicate|publish|unpublish`, `PUT scenarios/{id}/steps|variables`, `GET scenarios/{id}/export`, `POST apps/{app}/import`; якорі: `GET apps/{app}/anchors`, `PUT anchors/{id}`, `GET apps/{app}/anchors/health`, `POST anchor-reports/{id}/accept`; `POST media`.

Сутність кроку: `stepType` (`info|click|input|select|hover|navigate|wait`), `expect`, `highlight` (`element|parent|rect|none`), `parentLevels`, `inputValue` з `{{змінними}}`, `inputMode`, `anchor {strategies[], fingerprint, parentLevels}`.

**Модулі клініки:** інструкція може мати `requiredModule` (`qc|reagents|biobank|microbiology|preanalytics|pathology_ext`; колонка `gd_scenario.required_module`, поле в імпорті/експорті й каталозі). Каталог не показує інструкції вимкнених у клініці модулів (`GuideUser.DisabledModules`; у ЛІС — з `lab_settings.module_*`). Усі сідові інструкції з `startRoute` екранів модулів позначені (`ClinicSettingsApiTests.Every_seeded_instruction_of_a_module_screen_is_marked_with_required_module`).
**Модулі клініки:** інструкція може мати `requiredModule` (`qc|reagents|biobank|microbiology|finance`; колонка `gd_scenario.required_module`, поле в імпорті/експорті й каталозі). Каталог не показує інструкції вимкнених у клініці модулів (`GuideUser.DisabledModules`; у ЛІС — з `lab_settings.module_*`). Усі сідові інструкції з `startRoute` екранів модулів позначені (`ClinicSettingsApiTests.Every_seeded_instruction_of_a_module_screen_is_marked_with_required_module`).



## Цитологія `/api/v1/lab/cytology/*` (ТЗ 22-Ц)

`GET incoming`; `POST incoming/{id}/accept|reject`; `GET cases?search=&stage=`; `GET cases/{id}`; `POST cases/{id}/prepare|stain|screening|archive`; `PUT cases/{id}/report`; `POST cases/{id}/report/sign|addendum`; `GET cases/{id}/report.pdf`; `GET archive`; `POST slides/{id}/issue|return`; `GET dictionaries`; `PUT dictionaries/categories/{code}`; `GET metrics`.

Етапи: `REG → PREP → STAIN → SCREEN → REVIEW → SIGNED → ARCHIVE`, пропуск етапу дає 409. Направлення з МІС: `POST /mis/referrals` з `type=CYTOLOGY` і блоком `cytology`.

## Сутності MedLink `/api/v1/lab/medlink/*`

`GET status`; `GET patients?q=` (картки `public.mis_patient_card` організації, мінімум 2 символи); `POST patients/{cardId}/import` (id пацієнта ЛІС = id картки); `GET departments`. При вимкненому мосту списки порожні, імпорт дає 409.

## Способи входу `/api/auth/*`

`GET config`, `GET config.js` (анонімно, без секретів): `basePath`, `stubEnabled`, `medlink { enabled, authority, clientId, scope }`, `bridgeEnabled`. Заглушка стенда: `GET api/stand/users`, `GET api/stand/medlink-users`, `POST api/stand/login` (`employeeId` або `identityUserId`), працює лише при `Stand:LoginEnabled=true`. Екран входу (`statics/stand-login.html`) показує два варіанти: «Вхід для аналітика (без identity)» (значок «тестовий режим», швидкий вибір ролі, повний список співробітників; з'являється лише якщо `stubEnabled=true`) і «Вхід через identity (тест)» (OIDC, клієнт `LabFront`); у SPA, поки сеанс отримано прямим входом, меню користувача має пункт «Змінити роль» (новий `POST api/stand/login`, без виходу). Окремого прапорця й паролів немає: прапорець типово `false`, у `appsettings.Docker-Prod.json` заданий явно `false`; тести: `StandAuthApiTests`, `StandAuthDisabledTests`, `StandAuthShippedConfigTests`.

## 9. Сповіщення та події для МІС (`/api/v1/lab`)

| Метод і шлях | Призначення | Ролі |
|--------------|-------------|------|
| `GET /notifications?status&channel&search&from&to&page&pageSize` | Черга сповіщень пацієнтам: `{items,total,page,pageSize}`; елемент: `id, patientName, orderNumber, channel, status, statusLabel, reasonCode, reasonLabel, attempts, nextAttemptAt, lastError, recipientMasked, sentAt, canRetry` | усі |
| `GET /notifications/summary` | Кількість за статусами | усі |
| `POST /notifications/{id}/retry` | Повернути `FAILED/SKIPPED/NOT_CONFIGURED` у чергу (409 для інших) | Admin, Registrar, Doctor |
| `POST /notifications/run` | Обробити черги (сповіщення й події МІС) зараз | Admin |
| `GET /notifications/channels` | Стан каналів: `channel, state (READY/OFF/NOT_CONFIGURED), configured, enabled, configKeys` — без секретів | усі |
| `PUT /notifications/channels/{channel}` `{enabled}` | Увімкнути/вимкнути канал | Admin |
| `GET /mis-events?status&event&search&from&to` | Події ЛІС→МІС і стан доставки | усі |
| `GET /mis-events/status` | Режим доставки, `host` (лише хост), `signed`, лічильники, `adapter`/`adapterTitle`/`contractProvided`/`researchMode`/`adapters[]` — без секрету й URL | усі |
| `POST /mis-events/{id}/retry` | Повторити доставку (`FAILED/NOT_CONFIGURED`) | Admin, Registrar, Doctor |

Адаптер обміну (`MisDelivery:Adapter`): `Webhook` (типово) — власний контракт нижче; `HocoWsSync` — обмін процедурами `ws_sync_medlink_*` МІС клініки-замовника: **контракт від власника МІС не надано**, тому адаптер працює в дослідному режимі (`researchMode=true`): події лишаються в outbox зі статусом `NOT_CONFIGURED` і поясненням у `lastError`, нічого назовні не відправляється, `IsConfigured=false` (FR-MIS-021 і суміжні). Реальний контракт не вигадується; після його надання додається реалізація адаптера без зміни outbox.

Webhook МІС: `POST {MisDelivery:Url}`, тіло `{id,event,orderId,misReferralId,occurredAt,payload}`, заголовки `X-MedLink-Event-Id`, `Idempotency-Key`, `X-MedLink-Event`, `X-MedLink-Timestamp`, `X-MedLink-Signature` (див. ТЗ розд. 26.2). `/health` додатково повертає `configWarnings[]` і `integrations`.

Нові таблиці/колонки: `lab_notify_channel` (нова таблиця); `lab_patient_notification` + `template_code, idempotency_key, attempts, next_attempt_at, last_error, reason_code, recipient_masked, provider_message_id, locked_by, locked_until, updated_at`; `lab_mis_event_log` + `next_attempt_at, delivered_at, http_status, locked_by, locked_until, updated_at` (типовий статус тепер `QUEUED`).

### 9.1. Події МІС для лабораторних замовлень: схема v1 (FR-MIS-040…045; 28.11.2026)

**Загальне.** Усі події йдуть тим самим outbox `lab_mis_event_log` і тим самим вебхуком (тіло `{id, event, orderId, misReferralId, occurredAt, payload}`, заголовки `X-MedLink-Event-Id` = `Idempotency-Key` = `id`, `X-MedLink-Event`, `X-MedLink-Timestamp`, `X-MedLink-Signature: sha256=HMAC-SHA256(secret, "{timestamp}.{тіло}")`). Нові події й нові поля **адитивні**: тіла наявних подій (`RECEIVED`, `RESULT_READY`, `COMPLETED`, `CANCELLED`, `RESULT_ANNULLED`, патоморфологія) не змінено. Нові payload мають `schemaVersion: "1"`; отримувач ігнорує невідомі поля.

**Перемикачі (усе вимкнено за замовчуванням).**

| Ключ конфігурації | За замовчуванням | Що вмикає |
|---|---|---|
| `Lab:MedLink:Enabled` | `false` | нові події `COLLECTED` (усі шляхи), `IN_PROGRESS`, `SAMPLE_REJECTED`, `CRITICAL_RESULT` з фазою `CALLED` і для амбулаторного контуру, `DICTIONARY_CHANGED` |
| `Lab:MedLink:ResultValues:Enabled` | `false` | `RESULT_VALUES`, `RESULT_CORRECTED` і значення в `CRITICAL_RESULT.CALLED` (потрібен і `Lab:MedLink:Enabled`) |
| `Lab:MedLink:ResultValues:AllowConfidentialExternal` | `false` | передавати конфіденційні показники, для яких у довіднику `ConfidentialExternalAllowed` (анонімні замовлення — ніколи) |
| `Lab:Mis:DuplicateMode` | `WARN` | `BLOCK` — повтор за 24 год без `duplicateConfirmed` відхиляється 409 `duplicate-order-24h` |

**Рішення власника (28.11.2026).** (1) `RESULT_ANNULLED.previousValue` — див. вище (`null` для конфіденційних і непідтверджених критичних). (2) Критичні значення в застосунку пацієнта — за політикою ЛІС: значення після read-back, `hasCritical` одразу; у MedOne перемикається `Labs:CriticalPolicy`. (3) Автоверифікація за порушення холодового ланцюга — лише попередження. (4) Зворотна подія «лікар ознайомився» — не в цій версії (backlog). (5) Дублі замовлень за 24 год — `WARN` за замовчуванням, `BLOCK` вмикається `Lab:Mis:DuplicateMode`. (6) Межі в `pendingTests[]` — для всіх введених числових показників (щоб не розкривати критичність).

**Значення результатів — `RESULT_VALUES`** (лише лабораторні замовлення з `misReferralId`). Подія створюється в момент видачі показника (`releasedAt`): після верифікації за прогресивної видачі або при видачі/підписі замовлення. Потрапляють лише верифіковані (`VERIFIED`/`AUTO_VERIFIED`) і видані показники з результатом, не анульовані; конфіденційні й анонімні — ні (кількість таких у тій самій видачі — `withheld.confidential`; якщо готові лише конфіденційні, події немає); критичні — лише після зареєстрованого дзвінка з підтвердженим read-back (верифікація без нього неможлива). Часткова видача — окрема подія на готові показники (`kind: PARTIAL`, останні — `FINAL`).

```json
{
  "id": "5d1b…", "event": "RESULT_VALUES", "orderId": "c0de…", "misReferralId": "9a77…", "occurredAt": "2026-11-28T09:15:02.1Z",
  "payload": {
    "schemaVersion": "1", "kind": "PARTIAL", "orderNumber": "L-26-004512", "orderId": "c0de…", "misReferralId": "9a77…",
    "misReferralNumber": "E28-0417", "context": "AMBULATORY", "reportVersion": 1, "isFinal": false, "pendingTests": 1,
    "withheld": { "confidential": 0 }, "diagnosticReportId": null, "trigger": "VERIFIED", "correctionNo": null, "reason": null,
    "idempotencyKey": "3f2c…32 hex",
    "results": [{
      "orderTestId": "77aa…", "code": "GLU", "name": "Глюкоза", "loinc": "2345-7", "interventionCode": "T34023", "profile": "Біохімія",
      "value": "5.00", "valueNumeric": 5.0, "valueText": null, "unit": "ммоль/л",
      "reference": { "low": 3.9, "high": 5.9, "text": "3.9–5.9" }, "flag": "NORMAL", "isAbnormal": false, "isCritical": false, "critical": null,
      "methodCode": "HK", "verifiedAt": "2026-11-28T09:15:01Z", "releasedAt": "2026-11-28T09:15:02Z", "resultVersion": 1, "fingerprint": "a1b2…", "isConfidential": false
    }]
  }
}
```

Для критичного показника `critical = {calledAt, readBack: true, notifiedPerson}`. Поля `loinc`, `interventionCode`, `methodCode`, `unit` можуть бути `null`. `reportVersion` — номер версії бланка (1 до першого виправлення, далі — версія архіву бланків). Тексти інтерпретації й коментарі лікаря в подію не входять.

**Ідемпотентність.** (1) Ключ `idempotencyKey` = хеш (замовлення, тип події, `reportVersion`, набір показників з версіями результату, прапорцями й значеннями); подія з таким ключем вдруге не створюється. (2) `fingerprint` показника (id, версія результату, прапорець, значення): показник із тим самим станом не передається повторно (повернення замовлення в роботу й повторна видача без змін подій не породжують). Доставка at-least-once: МІС дедуплікує за `Idempotency-Key`.

**Виправлення — `RESULT_CORRECTED`.** Те саме тіло, але `kind: "CORRECTION"`, `correctionNo` (1, 2, …) і `reason` (коментар останнього повернення в роботу / зміни прапорця). Створюється, коли вже переданий показник знову верифіковано з іншим значенням або прапорцем (повернення в роботу, нове значення, верифікація; зміна прапорця лікарем після видачі). Анулювання показника — як і раніше `RESULT_ANNULLED`. МІС замінює значення за `orderTestId`.

**Критичне — `CRITICAL_RESULT`** (наявна подія, поле `phase` додано). `phase: "DETECTED"` — критичне значення введено (стаціонар — завжди, як раніше; амбулаторний контур — за `Lab:MedLink:Enabled`), без значення, `acknowledgeRequired: true`. `phase: "CALLED"` — зареєстровано дзвінок лікарю з read-back: `{schemaVersion, phase, orderTestId, orderNumber, testCode, testName, flag, department, ward, bed, context, alertId, panicCallId, call: {calledAt, notifiedPerson, department, readBack}, value?, unit?}`; `value`/`unit` — лише за `ResultValues:Enabled` і для неконфіденційного показника; телефон лікаря в подію не входить. Одна подія на дзвінок. Критичне без дзвінка в `RESULT_VALUES` не потрапляє.

**Тіла решти подій (за фактом коду; схеми — `docs/openapi/mis-events-v1.yaml`).** `RECEIVED` `{orderNumber[, noEquipment]}` (`noEquipment` — масив кодів тестів без обладнання, лише в події після підтвердження розподілу); `RESULT_READY` `{interventionCode, diagnosticReportId}` (по одній на активну позицію); `COMPLETED` `{orderNumber, diagnosticReportId}`; `CANCELLED` `{reason}`; `RESULT_ANNULLED` `{orderNumber, orderTestId, testCode, testName, reason, annulledAt, previousValue}`. **Рішення власника:** `previousValue` = `null` для конфіденційних тестів і для критичних значень (`CRIT_LOW`/`CRIT_HIGH`) без підтвердженого read-back (panic call); в інших випадках — значення (та сама політика, що для `RESULT_VALUES`/`CRITICAL_RESULT`). `RESULT_CORRECTED` має дві форми: мінімальна `{orderNumber, reportVersion, correctedAt, reason}` (лише `Lab:MedLink:Enabled=true` і вимкнені `ResultValues`) і форма `kind: "CORRECTION"` зі значеннями (вище); одна подія на факт. `CRITICAL_RESULT` містить `phase` (`DETECTED`|`CALLED`). Заголовок `X-MedLink-Timestamp` — Unix-секунди UTC, міняється при повторі доставки; `Idempotency-Key` — ні.

**Відбракована проба — `SAMPLE_REJECTED`:** `{schemaVersion, orderNumber, sampleId, barcode, reasonCode, reason, category, rejectedAt, recollectionRequired, repeatOrderId, repeatOrderNumber, tests[{orderTestId, code, name}], interventionCodes[]}`; `category` — з довідника причин (COLLECTION, SAMPLE_QUALITY, IDENTIFICATION, TRANSPORT, OTHER…). `recollectionRequired = true`, якщо відбраковка зачепила незавершені показники (потрібен повторний забір); `repeatOrderId` — якщо лабораторія створила повторне замовлення. Одна подія на пробу.

**`COLLECTED`** (наявна; поля додано): `{orderNumber, collectedAt, schemaVersion, partial, samples[{barcode, collectedAt, status}]}`. Один раз на замовлення при першій забраній пробі; тепер також для замовлень, створених одразу прийнятими (спрощений процес) і введених заднім числом. `partial: true` — частину проб ще не взято.

**`IN_PROGRESS`:** замовлення перейшло в «Виконується» (введено перший результат): `{schemaVersion, orderNumber, status, startedAt, analysisStartedAt?, firstTest: {orderTestId, code, name}}`. Один раз на замовлення.

**`DICTIONARY_CHANGED`:** довідник ЛІС змінено (без `orderId`/`misReferralId`): `{schemaVersion, dictionary: TEST|PROFILE|REFERENCE_RANGE|UNIT|REJECTION_REASON, total, truncated, items[{code, op: CREATED|UPDATED|DELETED, fields[]}]}`. Лише коди й **назви змінених полів**: значень (норм, цін) немає; МІС перечитує потрібне через `GET /mis/catalog`. Одна подія на тип довідника за одне збереження, до 200 кодів. Відрізняється від `CATALOG_CHANGED` (змінилась версія каталогу послуг для МІС).

**Дублікат замовлення (FR-MIS-029, FR-MIS-043).** `POST /mis/referrals` додатково приймає `duplicateConfirmed` (bool), `duplicateReason` (до 480 символів), `duplicateReminderId` (id нагадування МІС). Правило: (1) без прапорця як раніше: ідентична позиція (пацієнт + інтервенція) у нескасованому замовленні за 24 год повертається в `duplicates[]` і `warnings[]`; за `Lab:Mis:DuplicateMode=BLOCK` — 409 `duplicate-order-24h`; (2) з `duplicateConfirmed: true` перевірка **не відхиляє** замовлення за жодного режиму: у відповіді `duplicateConfirmation {confirmed, reason, reminderId, orders[]}`, в аудит пишеться `MIS_DUPLICATE_CONFIRMED` (id направлення, причина, id нагадування, позиції та номери замовлень-дублікатів). Повтор того самого `misReferralId` і далі відхиляється 409 `duplicate-referral` (це перевірка ідемпотентності, а не клінічного дубліката). У розкладі призначень (`schedule`) прапорець діє на кожне виконання.

OpenAPI-опис тіл: `docs/openapi/mis-events-v1.yaml`. Тести: `tests/MedLink.LIS.Tests/Api/MisLabEventsApiTests.cs`. Скріншот: TODO.

### 9.2. Доставка сповіщень, шаблони, вхід пацієнта за кодом, критичне значення лікарю, CITO SLA (fx/post, 02.12.2026)

**Канали.** EMAIL — SMTP (`Notify:Email:Host|Port|UseSsl|User|Password|From|FromName`), лист «Результати готові/виправлено» несе PDF бланка вкладенням (за шаблоном `attachReport`). SMS — TurboSMS (`Notify:Sms:Provider=TurboSms|ApiKey|Sender`) або власний шлюз (`Provider=Gateway|Url`). Viber — TurboSMS за номером або Viber Bot (`Notify:Viber:Provider=ViberBot|ApiKey|Sender|ChatUri`). Telegram — Bot API (`Notify:Telegram:ApiKey|BotUsername|WebhookSecret`). Помилки: тимчасові (тайм-аут, 408/425/429/5xx) — повтор з експоненційною затримкою до `Notify:MaxAttempts`, постійні — `FAILED`. Незаповнений канал — стан `NOT_CONFIGURED`, на екрані лише «не налаштовано» (ключі конфігурації не показуються).

| Метод і шлях | Призначення | Ролі |
|---|---|---|
| `GET /notifications/templates` | Шаблони: `{items:[{code, label, kind: EMAIL\|TEXT, subject, body, attachReport, isActive, isCustom, placeholders[], modifiedOn}]}` (вбудовані + змінені лабораторією, `lab_notify_template`) | усі |
| `PUT /notifications/templates/{code}/{kind}` `{subject?, body, attachReport, isActive}` | Зберегти свій текст (400: порожній текст, без обов'язкового `{link}`/`{code}`, задовгий) | Admin |
| `DELETE /notifications/templates/{code}/{kind}` | Повернути вбудований текст | Admin |
| `POST /notify/telegram/webhook`, `POST /notify/viber/webhook` | Вебхуки ботів (анонімні; Telegram — заголовок секрету, Viber — підпис HMAC-SHA256): `/start <код>` прив'язує чат до пацієнта або співробітника | — |
| `GET /portal/{patientId}/messengers`, `DELETE /portal/{patientId}/messengers/{channel}` | Месенджери пацієнта: посилання для підключення, стан прив'язки, відв'язати | доступ до кабінету |

**Вхід пацієнта за одноразовим кодом** (анонімні): `GET /portal-auth/options` → `{email, phone}` (чи готовий канал); `POST /portal-auth/code {contact}` (телефон або e-mail) → `{sent, channel, recipient (маска), resendAfterSeconds, expiresInSeconds}` — 6 цифр, дійсний 10 хв, ліміт повторів і спроб; відповідь однакова, знайдено пацієнта чи ні; `POST /portal-auth/verify {contact, code}` → `{patients:[{patientId, name, birthYear, access, expiresAt}]}` — лише пацієнти з цим контактом; `access` — підписаний токен кабінету (`Lab:PortalSessionDays`). Посилання з токеном у сповіщенні працює як і раніше. Таблиця `lab_portal_otp` (хеші контакту й коду).

**Критичне значення лікарю-замовнику.** Верифікація/введення критичного значення одразу будить службу сповіщень. Лікарю — EMAIL/SMS і прив'язаний Telegram/Viber з підписаним посиланням підтвердження `{Lab:PublicBaseUrl}/critical-ack/{alertId}?t=…`; без підтвердження за `criticalEscalationMinutes` — ескалація завідувачу. Підтвердження: за посиланням (кнопка, `ackSource=LINK`), у дзвіночку ЛІС (`LIS`) або дзвінком із read-back (`CALL`).

| Метод і шлях | Призначення | Ролі |
|---|---|---|
| `GET /critical-alerts/mine` | Відкриті сповіщення, адресовані поточному співробітнику (лікар або завідувач ескалації) | співробітник |
| `POST /critical-alerts/{id}/ack` | Підтвердити ознайомлення (адресат або LAB_ADMIN/LAB_DOCTOR); аудит `CRITICAL_ACK` | співробітник |
| `GET /critical-alerts/my-messengers`, `DELETE /critical-alerts/my-messengers/{channel}` | Telegram/Viber співробітника: посилання підключення, відв'язати | співробітник |
| `GET /critical-ack/{id}?t=`, `POST /critical-ack/{id}?t=` | Сторінка підтвердження для лікаря (анонімно, перевірка підпису; невірний — 404); відповідь містить `value` (значення результату) і `unit` | — |

`GET /critical-alerts` — елемент додатково має `resultAt, doctorSentAt, minutesToNotify, ackSource, ackByName`; `GET /critical-alerts/report` — `notified, medianMinutesToNotify, p90MinutesToNotify, ackBySource`. Колонки `lab_critical_alert.result_at, ack_source, ack_by_id, ack_by_name`; таблиця `lab_employee_messenger_link`.

**CITO SLA за довідником.** `lab_cito_sla_rule {kind: DEFAULT|DEPARTMENT|CATEGORY, departmentId?, category?, minutes 5…1440, isActive, note}`; норматив замовлення: правило відділення → найсуворіше з груп досліджень → загальне → 45 хв; записується в `lab_order.sla_minutes` і `sla_due_at` при створенні CITO-замовлення або позначенні CITO.

| Метод і шлях | Призначення | Ролі |
|---|---|---|
| `GET /cito/sla-rules` | `{defaultMinutes, builtInMinutes, categories[], departments[], items[]}` | читання замовлень |
| `PUT /cito/sla-rules` `[{kind, departmentId?, category?, minutes, isActive, note?}]` | Замінити довідник (400: невірний вид, хвилини поза межами, дубль); аудит `CITO_SLA_RULES` | налаштування лабораторії |
| `GET /cito/sla-breaches?from&to` | Журнал прострочень: `{total, breached, withinPct, items:[{orderNumber, patientName, departmentName, slaMinutes, dueAt, releasedAt, lateMinutes, notifiedAt}]}` | читання замовлень |

Міграція `0047_post_notify_critical_cito` (RLS на нових таблицях). Тести: `Services/PostAnalyticsDeliveryTests.cs` (SMTP-сервер у процесі тесту з PDF, TurboSMS/Telegram/Viber, підписи, OTP-контакти, CITO-норматив), `Api/NotificationDeliveryApiTests.cs`, `Api/PostAnalyticsApiTests.cs`.

## 9. Ліміти, версія коннектора, перенаправлення, мова бланка, архів бланків, реєстри (cl/limits)

- **Ліміти пакетів (413, `type: batch-too-large`):** `POST /orders/batch` — не більше 200 замовлень; `POST /import/results` — не більше 5000 рядків. Повідомлення українською з указанням ліміту.
- **Версія коннектора (FR-CON-008):** відповідь `POST /connector/heartbeat` містить `minVersion`, `versionOutdated`, `warning`; картка коннектора (`GET /connectors[/{id}]`) — `minVersion`, `versionOutdated`, `versionWarning`. Мінімальна версія — `Lab:MinConnectorVersion` (типово 4.0.0). Коннектор (FR-CON-007) не запускається вдруге на тому самому ПК (код виходу 3).
- **Перенаправлення на інший прилад (S-56):** `GET /order-tests/{id}/analyzer-candidates`; `PUT /order-tests/{id}/analyzer` (один показник) і `POST /orders/{id}/reroute` `{analyzerId, reason, orderTestIds?}` — причина обов'язкова, ролі адмін/лікар/лаборант, відповідь `{moved[], skipped[]}`; усе в журналі маршрутизації й аудиті.
- **Біобанк:** `POST /biobank/cells/{id}/retrieve {reason}` (STORED → PROCESSING, комірка вільна); списання `/remove` вимагає причину; `GET /biobank/cells/{id}/disposal-act` — акт списання (HTML).
- **Мова бланка (FR-PRN-002):** `GET /orders/{id}/report[.pdf]?lang=uk|en|both|auto` (`auto` — за мовою пацієнта: латинські ПІБ без кирилиці → en, інакше uk; те саме значення допустиме в `reportLanguage`); типове значення — `PUT /settings/lab {reportLanguage}`. Поле `nameEn` у показників (`tests`) і послуг (`profiles`); порожнє — запасний варіант: основна назва.
- **Архів бланків (FR-GAP-010/012):** `POST /orders/{id}/release` зберігає копію (PDF+HTML, SHA-256) у `lab_report_archive`; повторна видача після `reopen` — версія `AMENDED` і бланк із позначкою «ВИПРАВЛЕНО». `GET /orders/{id}/report/archive`, `…/archive/{v}.pdf`, `…/archive/{v}/duplicate` (HTML «ДУБЛІКАТ», друк у аудиті), `…/archive/{v}/verify`, `POST /orders/{id}/report/archive`.
- **Реєстри:** `GET /patients/duplicates` та `/patients/{id}/duplicates`; `GET|PUT /patients/{id}/consents`; `GET|POST /sops`, `POST /sops/{id}/activate`; `GET|POST /competencies`, `POST /competencies/{id}/revoke`, `GET /competencies/check`.
- **Нові таблиці/колонки (для db/postgres, не додано до medlink_lis_schema.sql):** `lab_report_archive`, `lab_patient_consent`, `lab_sop`, `lab_staff_competency`; колонки `lab_test_definition.name_en`, `lab_test_profile.name_en`, `lab_settings.report_language`.
- **Візуальний прохід №4 (cl/p4logic), зміни бізнес-логіки:**
  - `POST /results/{orderTestId}/verify` для критичного результату без зареєстрованого дзвінка лікарю → 409 `PANIC_CALL_REQUIRED` (раніше блокувалася лише видача `release`; блок на обох кроках, FR-VAL-002/S-06). Розрахунковий показник не верифікується раніше за свої входи → 409 `INPUTS_NOT_VERIFIED`; після верифікації входу розрахунковий проходить автоверифікацію сам.
  - `POST /reagents/lots/{id}/consume {tests}`: перевищення залишку → 409 «Недостатньо залишку», залишок не змінюється. Нестача при АВТОсписанні за результатом, як і раніше, не блокує результат (FR-REA-002).
  - `GET /worklist`: типово без тестів замовлень, що ще не прийняті в лабораторії (NEW/COLLECTED/IN_TRANSIT); `includeNotReceived=true` повертає й їх. Фільтр `orderId` та `noEquipment=true` показують усе. Лічильник `pending` у `/worklist/summary` рахує лише прийняті.
  - `POST /import/results`: значення перевіряється за типом показника (числовий, довідник, розрахунковий) і в `dryRun`, і при застосуванні.
  - Антибіотикограма: зона 6–60 мм, МІК > 0 (≤ 4096); без порогів EUCAST — 409 «Інтерпретація недоступна: немає порогів…». У довідник додано пороги цефтріаксону для E. coli та K. pneumoniae (`ensure` у `db/seed/microbiology.json`, додаються й у наявні бази лише за відсутності пари).
  - `GET /analyzers[/{id}]`: `lastMessageAt` береться з журналу обміну (`lab_analyzer_message`), немає записів — `null`.
  - `GET /logistics/manifests[/{id}]`: `tempMinC`, `tempMaxC`, `temperatureRegime` — режим типу тари контейнера (або коридор налаштувань); ним же перевіряється ручний прийом маніфесту.
  - `GET /orders`, `GET /orders/{id}`: `patientDebt`, `releasedWithDebt`; видача результатів оплатою не блокується (ТЗ 20.7.4), борг фіксується в аудиті `RELEASE`.
  - `GET /ehealth/submissions`: `referralNumber` — також для направлень МІС і сторонніх (`MisReferralNumber`, `ReferrerNumber`), і для `notSent`. `GET /notifications`: `templateCode`, `templateLabel` (часткові й підсумкові сповіщення — різні записи).
  - Патоморфологія: вимкнені методики/шаблони/причини відмови/види дослідження не приймаються (400/409); цитологічний підпис — лише на етапі «Скринінг і висновок» після скринінгу й покриття всіх чинних скелець (409 `cyto-stage-required|screening-required|slides-not-covered`; для непридатного матеріалу скринінг і покриття не вимагаються); `POST /pathology/cases/{id}/cito-notice` — після вирізки (409 `cito-no-study`) і зі способом PHONE|INTERCOM|IN_PERSON; помилки й журнал подій — українські підписи (`PathUk`); форма 014/о цитології — з цитологічними підписами (`isCytology`).

## 10. Критичні результати, об'єднання карток, допуски і СОП (cl/waveb1)

**Повідомлення лікарю про критичний результат (FR-VAL-008, FR-GAP-020).** Фонова служба раз на `Lab:CriticalAlertIntervalSeconds` (типово 60 с) знаходить критичні результати (`CRIT_HIGH/CRIT_LOW`) за останні 24 год і веде `lab_critical_alert`: `OPEN` (лікарю надіслано) → `ESCALATED` (за N хв дзвінок не записано — повідомлено завідувача) → `ACKNOWLEDGED` (дзвінок у `/panic-calls`) або `CLOSED` (результат відхилено / вже не критичний). Повідомлення — у черзі `lab_patient_notification` з `recipientType = DOCTOR | HEAD` і `recipientEmployeeId`; канали EMAIL/SMS за контактами співробітника (`cmn_person.email/phone`), згода пацієнта не потрібна; текст без значень і назв показників (номер замовлення, `panicPhone`, посилання на `/laboratory/validation?tab=panic`). Ключ ідемпотентності `crit:{resultId}:doctor:{channel}`, `crit:{alertId}:head:{employeeId}:{channel}`. PUSH — немає.

| Метод і шлях | Призначення | Ролі |
|---|---|---|
| `GET /critical-alerts?status&from&to` | `{enabled, escalationMinutes, now, items:[{id, resultId, orderId, orderNumber, patientId, testCode, flag, status, statusLabel, detectedAt, doctorName, doctorNotifiedAt, doctorChannels, escalateAt, escalatedAt, escalatedTo, acknowledgedAt, minutesToEscalation, minutesToAck}]}` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN |
| `POST /critical-alerts/run` | Обробити зараз | LAB_ADMIN |

`GET /notifications` — елемент має `recipientType`, `recipientLabel`, `recipientEmployeeId`. Кабінет пацієнта і debounce прогресивної видачі враховують лише `recipientType = PATIENT`.

**Налаштування** (`GET/PUT /settings/lab`, також у `ClinicRulesSnapshot`): `criticalNotifyEnabled` (bool, типово false; профіль STANDARD — true, HOCO — false), `criticalEscalationMinutes` (1–1440, типово 30; інакше 400), `criticalEscalationEmployeeId` (`""` — скинути; невідомий — 400; порожньо — усім LAB_ADMIN), `competencyCheckMode` (`OFF | EXPIRED | STRICT`, типово OFF).

**Об'єднання карток (FR-GAP-001)** — лише LAB_ADMIN, незворотне.

| Метод і шлях | Призначення | Ролі |
|---|---|---|
| `GET /patients/{id}/merge-preview?targetId=` | `{source, target, moves:{orders, results, notifications, consents, insurances, referrals, paperReferrals, diagnosticReports, criticalAlerts}, ipnDiffers, warnings[], irreversible:true}` | LAB_ADMIN |
| `POST /patients/{id}/merge` `{targetId, reason, confirm, confirmDifferentIpn}` | Перенести все з `{id}` (дублікат) у `targetId`; дублікат — м'яке видалення; згода основної картки має пріоритет | LAB_ADMIN |
| `GET /patients/merges?patientId=` | Журнал об'єднань `{id, sourcePatientId, sourceCaption, targetPatientId, targetCaption, reason, differentIpnConfirmed, mergedAt, mergedBy, moved}` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR |

Помилки: 400 без `reason` або `confirm`; 409 `MERGE_SAME`, `MERGE_ALREADY` (дублікат уже об'єднано), `MERGE_CYCLE`, `IPN_MISMATCH` (різні ІПН без `confirmDifferentIpn`). Аудит `MERGE_PATIENT`. Кабінет пацієнта і `/portal/*` за ідентифікатором дубліката показують основну картку.

**Допуски → верифікація (FR-GAP-040).** `competencyCheckMode`: `OFF` — не перевіряти; `EXPIRED` — 409 `COMPETENCY_EXPIRED`, якщо допуск співробітника до показника/розділу/приладу прострочено або скасовано; `STRICT` — додатково 409 `COMPETENCY_REQUIRED`, якщо немає чинного допуску до показника або розділу (і до приладу, якщо результат з приладу). Перевіряється лише при верифікації. `GET /competencies/verify-check/{orderTestId}?employeeId=` → `{allowed, code, reason, mode, modeLabel, checked}` (LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN).

**СОП на екранах (FR-GAP-041).** `targetKind` у `POST /sops` — також `SCREEN` (`targetCode` — код екрана: `validation`, `quality`); `targetKind` без `targetCode` → 400.

| Метод і шлях | Призначення | Ролі |
|---|---|---|
| `GET /sops/for-screen/{screen}?testCode&analyzerCode&sectionCode` | Чинні (ACTIVE) СОП екрана й об'єктів: `{screen, total, notAcknowledged, items:[{…sop, acknowledged, acknowledgedAt}]}` | усі співробітники |
| `POST /sops/{id}/acknowledge` | Ознайомлення поточного співробітника з цією версією (ідемпотентно; не ACTIVE — 409); аудит `SOP_ACKNOWLEDGE` | усі співробітники |
| `GET /sops/{id}/acknowledgements` | `{sopId, code, version, items:[{employeeId, employeeName, acknowledgedAt}]}` | LAB_ADMIN, LAB_DOCTOR |

Нові таблиці/колонки (EF-міграція; у main — R1.1 `012_critical_alerts_merge_competency_sop.sql`): `lab_critical_alert`, `lab_patient_merge`, `lab_sop_acknowledgement`; `lab_settings` + `critical_notify_enabled, critical_escalation_minutes, critical_escalation_employee_id, competency_check_mode`; `lab_patient_notification` + `recipient_type, recipient_employee_id, message_text`. Екран фронтенду — `/laboratory/quality` («Якість і персонал»).

## 11. Розширена преаналітика: рулонні штрихкоди, схема ідентифікації, маршрути кур'єра (cl/wc1; FR-PRE-005…007)

Модуль `preanalytics` (`lab_settings.module_preanalytics`, типово **вимкнено**; профіль ХОЦО вимикає, «Повний процес» вмикає). Вимкнений модуль: ендпоінти цього розділу → **404** ProblemDetails `code: "MODULE_DISABLED"`; у `context/me.clinic.modules.preanalytics = false`. Міграція — `db/migrations/R1.1/014_preanalytics_extended.sql`. Ролі: прив'язка штрихкодів і лист направлення — LAB_ADMIN, PHLEBOTOMIST, REGISTRAR, LAB_TECHNICIAN, LAB_DOCTOR; маршрути редагує LAB_ADMIN; контрольні точки — LAB_ADMIN, COURIER, LOGISTICS_MAN, PHLEBOTOMIST; звіти — LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN. GET маршрутів — будь-який співробітник.

**Налаштування** (`GET/PUT /settings/lab`): `modules.preanalytics`; `identificationScheme` (`TUBE_UNIQUE` типово | `ORDER_PLUS_SUFFIX`, регістр не важливий; інакше 400; суфікс без `acceptLongBarcodes=true` → 400); `preprintedBarcodes` (bool, типово false); `courierMaxTransitMinutes` (10…2880, типово 240; інакше 400). Діють лише при ввімкненому модулі.

**Рулонні штрихкоди (FR-PRE-005)**
- `POST /samples/{barcode}/external-barcode {barcode}` → `{result:"BOUND", sampleId, barcode, externalBarcode, externalBarcodeAt, status}`. Формат 4–64 символи `[A-Za-z0-9._-/]` (інакше 400). Пробірка має бути `PENDING` або `COLLECTED` (інакше 409 `SAMPLE_STATE`). Унікальність: код не може збігатися з внутрішнім штрихкодом будь-якої проби, рулонним кодом іншої проби чи штрихкодом контейнера → 409 `BARCODE_IN_USE`; уже прив'язано інший код → 409 `EXTERNAL_BARCODE_BOUND`; повтор того самого коду — 200. Аудит `BIND_EXTERNAL_BARCODE`.
- `DELETE /samples/{barcode}/external-barcode` → `{result:"UNBOUND"}` (до відправлення; без прив'язки — 409). Аудит `UNBIND_EXTERNAL_BARCODE`.
- `GET /preanalytics/scan?code=` → `{matchedBy:"INTERNAL"|"EXTERNAL", sampleId, barcode, externalBarcode, status, orderId, orderNumber}`; невідомий код — 404.
- Усі шляхи `samples/{barcode}/…` та додавання проби в маніфест приймають і рулонний код; `SampleDto.externalBarcode`. `NextTubeBarcode` не видає код, що збігається з рулонним.
- `POST /samples/{barcode}/collect {…, externalBarcode?}` — код прив'язується в тому ж запиті (модуль увімкнено). При `preprintedBarcodes=true` забір без прив'язаного коду → 409 `EXTERNAL_BARCODE_REQUIRED` (пробірка лишається `PENDING`).
- `GET /orders/{id|orderNumber}/referral-sheet` → `{orderId, orderNumber, patientName, orderDatetime, isUrgentCito, qrText:"MEDLINK-LIS:{номер}", qrSvg, orderBarcodeSvg, tubes:[{sampleId, barcode, externalBarcode, printedCode, tube, tubeColor, svg (Code128 коду printedCode), testCodes[]}]}` — дані для друку на паперовому направленні; `printedCode` = рулонний код, якщо прив'язано, інакше внутрішній.

**Схема ідентифікації (FR-PRE-006).** `TUBE_UNIQUE` — як раніше (унікальний 8-значний на пробірку). `ORDER_PLUS_SUFFIX` — штрихкод нової проби = цифри номера замовлення + двозначний суфікс `01…99` (наступний вільний у замовленні; заміна пробірки `POST /samples/{b}/replace` дає наступний суфікс, а не повторює старий; вичерпання → 409). Діє при створенні замовлення, `POST /orders/{id}/samples`, дозамовленні тестів і заміні. Наявні проби не перейменовуються.

**Маршрути кур'єра (FR-PRE-007)**
- `GET /logistics/routes?includeInactive=` · `GET /logistics/routes/{id|code}` → `{id, code, name, courierName, courierPhone, maxTransitMinutes?, isActive, points:[{id, seq, departmentId, departmentName, plannedOffsetMinutes?}]}`.
- Маршрут прив'язується до співробітника з роллю COURIER: `courierEmployeeId` у `POST/PUT /logistics/routes` і у відповіді (інший співробітник → 400). `GET /courier/my-routes` — маршрути поточного кур'єра з пунктами й відкритими маніфестами (не-кур'єр бачить усі активні); `GET /logistics/routes/{id}/geo?from=&to=` → `{routeId, code, name, total, points:[{id, kind, scannedAt, latitude, longitude, departmentName, manifestNumber, temperature}]}` (геомітки контрольних точок, типово 7 діб, до 1000).
- `POST /logistics/routes {code, name, courierName?, courierEmployeeId?, courierPhone?, maxTransitMinutes?, isActive?, points:[{departmentId, plannedOffsetMinutes?}]}` (LAB_ADMIN; код унікальний → 409; невідомий підрозділ, повтор підрозділу, `maxTransitMinutes` поза 10…2880 → 400); `PUT /logistics/routes/{id}` (передані `points` повністю замінюють пункти); `DELETE` — маршрут з маніфестами лише деактивується, без маніфестів — видаляється (204).
- `PUT /logistics/manifests/{id}/route {routeId|null}` — призначити/зняти маршрут (закритий маніфест, деактивований маршрут → 409). `manifest.routeId` у відповідях `/logistics/manifests`.
- `POST /logistics/manifests/{id}/checkpoints {departmentId, kind?:PICKUP|STOP|ARRIVAL, temperature?, note?, scannedAt?}` → 201 + трек. Лише для відправленого маніфесту (інакше 409 `MANIFEST_STATE`); `scannedAt` не в майбутньому й не раніше відправлення. Статус маніфесту не змінюється — приймання/відхилення працюють як раніше.
- `GET /logistics/manifests/{id}/track` → `{manifestId, manifestNumber, status, routeCode, dispatchedAt, receivedAt, transitMinutes (до приймання або до «зараз», якщо ще в дорозі), maxTransitMinutes, inProgress, checkpoints[], violations[{code,label,detail}]}`.
- `GET /logistics/route-report?from=&to=&routeId=&onlyViolations=true` (за датою відправлення, до 2000 листів) → `{manifests, withViolations, violationsTotal, avgTransitMinutes, maxTransitMinutes, byCode[{code,label,count}], items[треки]}`. Коди порушень: `TRANSIT_TOO_LONG` (час у дорозі > ліміту маршруту або `courierMaxTransitMinutes`), `MISSED_CHECKPOINT` (пункт маршруту не відскановано після закриття листа або прострочено за планом + 15 хв), `OUT_OF_ORDER`, `LATE_CHECKPOINT` (прибуття пізніше за плановий час + 15 хв), `UNKNOWN_POINT` (підрозділ поза маршрутом), `COLD_CHAIN` (`isColdChainViolated`). Порушення про пункти/порядок рахуються лише для листів із маршрутом.
- `GET /logistics/rejection-stats?from=&to=` (за датою замовлення) → `{samples, rejected, rate, byReason[{code,name,count,percent}], byDepartment[{departmentId,name,samples,rejected,rate}], byNurse[{employeeId,name,collected,rejected,rate}]}` — лише рядки з відбракованими пробами; медсестра — хто забрав пробірку (`collectedById`), підрозділ — підрозділ замовлення.

**Таблиці:** `lab_courier_route`, `lab_courier_route_point`, `lab_courier_checkpoint`; колонки `lab_order_sample.external_barcode(_at,_by_id)` (унікальний індекс), `lab_sample_logistics.route_id`.

**Фронтенд:** екран `/laboratory/courier-routes` (вкладки «Маршрути», «Контрольні точки», «Порушення», «Відбраковка»; пункт меню видно лише при ввімкненому модулі); поле «Рулонний штрихкод пробірки» у вікні забору; блок «Розширена преаналітика» в «Налаштування лабораторії». Інструкції Guide: `lab.courier.route-create`, `lab.courier.checkpoints`, `lab.courier.violations-report`, `lab.preanalytics.roll-barcode` (requiredModule `preanalytics`), `lab.settings.preanalytics`.
## 11. Електронна черга, портали лікаря й клініки, контекст організації (cl/wc4, R2)

**Додаткові модулі клініки** (типово вимкнені; профіль HOCO їх вимикає): `queue` — електронна черга (FR-QUE), `doctorPortal` — портал лікаря-замовника (FR-GAP-070), `clinicPortal` — портал клініки-клієнта (FR-REF-004). Вмикаються в `PUT /settings/lab {modules:{queue|doctorPortal|clinicPortal: bool}}` (код без урахування регістру); `GET /settings/lab` → `moduleQueue, moduleDoctorPortal, moduleClinicPortal`; `context/me.clinic.modules` містить усі сім кодів. Вимкнений модуль — 404 `MODULE_DISABLED` (і для публічних маршрутів). Колонки — міграція `017_queue_partner_portals.sql`.

**Електронна черга (ТЗ 18.3).** Талон: номер `{літера}-{NNN}` з 1 щодоби (київський час) у межах послуги; пріоритет `NORMAL | CITO | BENEFIT | CHILD | APPOINTMENT`; стан `BOOKED → WAITING → CALLED → SERVING → DONE`, `CALLED → NO_SHOW`, `CALLED|NO_SHOW → WAITING` («Повернути в чергу», час очікування не скидається), `BOOKED|WAITING|CALLED → CANCELLED`. «Викликати наступного» бере очікуючий талон послуг кабінету в порядку CITO → запис на час → пільгові → діти → загальна, далі за часом; захоплення атомарне (`UPDATE … WHERE status='WAITING'`), два робочі місця не отримають один талон. Табло — без ПІБ. Оновлення табло — опитуванням (`version` змінюється при кожному виклику); SignalR не підключено (див. матрицю).

| Метод і шлях | Призначення | Доступ |
|---|---|---|
| `GET /queue/services?activeOnly` · `POST /queue/services` · `PUT /queue/services/{id}` | Послуги черги `{code (1–3 симв.), name, kind: BLOOD|MATERIAL|RESULTS|OTHER, slaMinutes 1–600, sortOrder, isActive}`; зміни — LAB_ADMIN | читання — Creators |
| `GET /queue/rooms?activeOnly` · `POST /queue/rooms` · `PUT /queue/rooms/{id}` | Кабінети `{code, name, serviceCodes:[…], isActive}` (у відповіді `serviceCodes` — рядок через кому); зміни — LAB_ADMIN | читання — Creators |
| `GET /queue/tickets?status&number&day` | Талони доби (типово сьогодні); `number` — «А-012» або «12»; елемент: `{id, number, serviceCode, serviceName, priority, priorityLabel, status, statusLabel, source, issuedAt, appointmentAt, checkInCode, waitingSince, calledAt, callCount, roomId, roomName, servingAt, doneAt, orderId, orderNumber, patientId, accessCode (код публічної сторінки «Мій талон» /queue/ticket/{accessCode}), waitedMinutes, slaBreached}` | LAB_ADMIN, REGISTRAR, PHLEBOTOMIST |
| `POST /queue/tickets` `{service, priority?, appointmentAt?, patientId?, orderId?, note?}` | Талон вручну; з `appointmentAt` — `BOOKED`, `APPOINTMENT`, 6-значний `checkInCode` для кіоску | те саме |
| `POST /queue/call-next` `{roomId}` | Виклик наступного; 409 `QUEUE_EMPTY`; кабінет без послуг — 409 | те саме |
| `POST /queue/tickets/{id}/recall|start|done|no-show|return|cancel` | Переходи стану; недопустимий — 409 | те саме |
| `POST /queue/tickets/{id}/link-order` `{order}` | Прив'язка до замовлення за id, номером або штрихкодом пробірки; невідоме — 404 | те саме |
| `GET /queue/report?from&to` | `{from, to, total, byService:[{key, label, slaMinutes, issued, served, noShow, waiting, avgWaitMinutes, p90WaitMinutes, slaBreaches}], byPriority:[…]}`; очікування = `calledAt − waitingSince` | LAB_ADMIN, REGISTRAR, LAB_DOCTOR |
| `GET /queue/public/services` | Кіоск: активні послуги `{id, code, name, kind}` | без входу |
| `POST /queue/public/tickets` `{service, priority: NORMAL|BENEFIT|CHILD}` | Кіоск: талон `{id, number, serviceName, priority, status, ahead, accessCode, statusPath, statusUrl, qrSvg}`; CITO/APPOINTMENT — 400 | без входу |
| `POST /queue/public/check-in` `{code}` | Підтвердження запису: `BOOKED → WAITING`; невідомий/не сьогодні — 404 | без входу |
| `GET /queue/public/board` | `{day, version, calls:[{number, room, status, calledAt, callCount}] (до 12), waiting:[{code, name, count}]}` | без входу |
| `GET /queue/public/rooms/{id|code}` | `{id, code, name, current:{number, status, calledAt, callCount}|null, version}` | без входу |
| `GET /queue/public/tickets/{accessCode}` | Стан талона за QR | без входу |

Екрани: `/queue/kiosk`, `/queue/board` (голос — синтез мовлення браузера, `uk-UA`), `/queue/room/{id}`, `/queue/ticket/{accessCode}`, робоче місце `/laboratory/queue`.

**Демо-доба черги стенду (ПР-2, 05.12.2026).** `QueueDaySeeder` (`Data/Seed/QueueDaySeeder.cs`) наповнює чергу організації на поточну добу: довідник послуг/кабінетів профілю (наявні не перейменовуються, кабінети додаються лише якщо їх немає), талони від 07:30 до 18:00 з ранковим піком, усі стани (`BOOKED` записи на час із кодом підтвердження, `WAITING`, `CALLED`, `SERVING`, `DONE`, `NO_SHOW`) і пріоритети (`CHILD`, `BENEFIT`, `CITO` з реєстратури, `APPOINTMENT`); до відкриття — лише записи на час. Генерація детермінована (організація + доба), повторний запуск догенеровує доступне на цей момент без дублів; номери беруться з того самого лічильника, що й кіоск (`queue:{доба}:{послуга}`). У робочий час, якщо серед талонів немає обслуговуваного, викликаного чи двох очікуючих, додається «живий хвіст» (раз на пів години). Робот доводить до кінцевого стану (`DONE`/`NO_SHOW`) лише свої талони, яких не торкався персонал (`created_by` = робот, `modified_on` порожній). Обслуговані талони забору крові прив'язуються до сьогоднішніх замовлень без талона (≈70 %). Профілі: КДЛ — `BLD/MAT/RES`, кабінети `K1/K2/REG`, 45 талонів; ХОКЛ — `BLD/MAT/RES/BLP` (пільгова кнопка), кабінети `P1/P2/BIO/W1/W2`, 70 талонів. Виклик: при старті (`DemoCashQueueSeeder`, `HoklScreensSeeder.PrepareDayAsync`) і з нічного переносу стенду — `QueueDaySeeder.SeedTodayAsync(nowUtc)` у контексті організації. Права черги (`Queue*`, 10 кодів) має також LAB_HEAD; на робочому місці кнопки без права не показуються.

**Портали лікаря-замовника й клініки-клієнта (FR-GAP-070, FR-REF-004).** Вхід — ключ доступу в заголовку `X-MedLink-Partner-Key` (`mlp_…`, 256 біт). Видає LAB_ADMIN, ключ повертається один раз, у `lab_partner_access` — лише SHA-256, останні 4 символи, строк (1–730 діб, типово 365), відкликання, останній вхід. Без ключа — 401 `PARTNER_KEY_REQUIRED`; невідомий/відкликаний/прострочений — 403 `PARTNER_KEY_INVALID`; модуль порталу вимкнено — 404 `MODULE_DISABLED`. Лікар бачить замовлення з `doctor_id = subjectId`, клініка — з `payer_id = subjectId`; чуже — 404. Результати — лише відкриті (як `/portal`); критичні — показник і прапорець без значення.

| Метод і шлях | Призначення | Доступ |
|---|---|---|
| `GET /partner-keys?kind` | Ключі `{id, kind, kindLabel, subjectId, subjectName, issuedTo, keyHint, createdOn, expiresAt, revokedAt, lastUsedAt, state: ACTIVE|REVOKED|EXPIRED}` | LAB_ADMIN |
| `POST /partner-keys` `{kind: DOCTOR|CLINIC, subjectId, issuedTo?, days?}` | Видати ключ → `{…, key, portalPath:"/partner"}`; лікар — `org_employee.id`, клініка — `lab_payer` (id або код, kind=CLINIC) | LAB_ADMIN |
| `POST /partner-keys/{id}/revoke` | Відкликати | LAB_ADMIN |
| `GET /partner/me` | `{kind, kindLabel, subjectId, subjectName, issuedTo, expiresAt, canCreateOrders, canPrintLabels, canSeeInvoices}` | ключ |
| `GET /partner/orders?from&to&search` | До 500 замовлень: `{id, orderNumber, orderDatetime, status, portalStatus, progress, patientName, birthDate, clinicNumber, doctor, isUrgentCito, hasCritical, reportReady}` | ключ |
| `GET /partner/orders/{id}` | Як `GET /portal/{patientId}/orders/{id}` + `patientName, birthDate, clinicNumber` | ключ |
| `GET /partner/orders/{id}/report.pdf` | Бланк (без PDF-генератора — HTML і `X-MedLink-Pdf-Fallback: html`); не видано — 409 | ключ |
| `GET /partner/critical?days=7` | `{id, orderId, orderNumber, patientName, testCode, testName, flag, flagLabel, detectedAt, status, statusLabel}` | ключ |
| `GET /partner/catalog` | `{profiles:[{code,name}], tests:[{code,name}]}` | ключ CLINIC (лікарю — 403) |
| `POST /partner/orders` `{lastName, firstName, middleName?, birthDate, gender?, phone?, clinicNumber?, doctorName?, codes[], isCito?, clinicalNotes?}` | Замовлення як рядок реєстру клініки: `EXTERNAL_CLINIC`, платник — клініка; пацієнт за ПІБ + датою народження або новий; аудит `PARTNER_CREATE_ORDER` → `{id, orderNumber, status, payerAmount, patientAmount}` | ключ CLINIC |
| `GET /partner/orders/{id}/labels` | Етикетки (ZPL + SVG) | ключ CLINIC |
| `GET /partner/invoices` · `GET /partner/invoices/{id}/print` | Акти/рахунки клініки (без `printUrl` співробітника) і друк HTML | ключ CLINIC |

Екрани: `/partner` (вхід за ключем; ключ — у `sessionStorage` вкладки, PDF завантажується із заголовком), адміністрування ключів `/laboratory/partner-access`.

**Контекст організації (мультитенантність; `docs/TENANCY_PLAN.md`).** Тенант — організація обраного профілю безпеки (`ITenantContext.TenantId`), ізоляція рядків — RLS PostgreSQL. `GET /context/tenant` (усі співробітники) → `{tenantId, tenantName, mode: "MultiTenant", rowIsolation: true}`. Заголовок `X-MedLink-Organization-Id` і режим `Single` (`Lab:OrganizationId`, `Lab:Tenancy:AllowHeader`) не підтримуються. 

**Організація для публічних маршрутів без входу** (`Tenancy/PublicTenant.cs`): кабінет пацієнта `/portal/{patientId}/*`, портал лікаря/клініки `/partner/*`, кіоск і табло черги `/queue/public/*`. Порядок: (1) організацію вже визначено профілем співробітника; (2) явно — `?tenant=<id>` або заголовок `X-Lab-Tenant` (id організації не є секретом; кіоск і табло налаштовуються посиланням із ним); (3) за секретом запиту — пошук по організаціях: пацієнт кабінету, хеш ключа порталу, код талона з QR; (4) організація інсталяції за замовчуванням `Lab:TenantId` (якщо є в базі); (5) якщо в базі одна організація — вона. Не визначено → **404** `TENANT_NOT_FOUND`. Секрет не знайдено, але організацію визначено кроками 4–5 — відповідає сам маршрут: портал без ключа **401** `PARTNER_KEY_REQUIRED`, з невідомим ключем **403** `PARTNER_KEY_INVALID`; кабінет без коду **401** `PORTAL_ACCESS_REQUIRED`. Запит посилання на кабінет `/portal-links/{patientId}` без входу — **401**. Перевірка бланка `/verify/{token}` і коннектор визначають організацію за власним токеном/ключем (політики RLS з пошуком).

## 12. Журнал невідповідностей (CAPA) і конфіденційні дослідження (FR-GAP-034, FR-GAP-004; R2, 20.11.2026)

Міграція EF `0010_nonconformity_confidential`: таблиця `lab_nonconformity` (RLS за організацією; унікальні `(tenant_id, number)`, `(tenant_id, source, source_ref)`; індекси `(tenant_id, status, due_date)`, `(tenant_id, detected_at)`); колонки `lab_test_definition.is_confidential` (bool), `lab_order.is_anonymous` (bool), `lab_order.anonymous_code` (varchar 32, індекс `(tenant_id, anonymous_code)`).

### 12.1. Журнал невідповідностей `/nonconformities` (ТЗ 28.6)

Невідповідність: `{id, number, detectedAt, detectedById, detectedByName, source, sourceLabel, stage, stageLabel, severity, severityLabel, description, orderId, orderNumber, sampleId, sampleBarcode, analyzerId, analyzerName, analyzerCode, testCode, lockoutId, isAutomatic, immediateCorrection, rootCause, correctiveAction, responsibleId, responsibleName, dueDate, status, statusLabel, isOverdue, effectivenessNote, verifiedById, verifiedByName, verifiedAt, closedAt, createdOn, modifiedOn}`. `isOverdue` — незакрита (`OPEN | IN_PROGRESS | ACTION_TAKEN`) зі строком у минулому.

Коди: `source` — `MANUAL | COMPLAINT | EQA | EQUIPMENT | OTHER` (вручну) і `SAMPLE_REJECTION | QC_LOCKOUT` (лише система); `stage` — `PREANALYTICAL | ANALYTICAL | POSTANALYTICAL | MANAGEMENT`; `severity` — `LOW | MEDIUM | HIGH | CRITICAL` (типово `MEDIUM`; типовий строк дії — 30 / 14 / 7 / 1 доба від дати виявлення).

| Метод і шлях | Призначення | Права |
|---|---|---|
| `GET /nonconformities?status&source&stage&severity&from&to&overdue&search&page&pageSize` | Журнал `{items,total,page,pageSize}`, новіші зверху. `status/source/stage/severity` — коди через кому; `from/to` — дата виявлення (`to` без часу включає весь день); `overdue=true` — лише прострочені незакриті; `search` — номер, опис, штрихкод, причина, коригувальна дія | персонал лабораторії (LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN) |
| `GET /nonconformities/summary` | `{open, overdue, bySource:{код: к-сть}, byStage, bySeverity}` (серед незакритих) і `byStatus` (усі) | те саме |
| `GET /nonconformities/{id}` | `{item, allowedTransitions:[{status, label}], history:[{action, actionLabel, at, userId, userName, before, after, comment}]}`; історія — з `lab_audit_log` (`CREATE`, `CREATE_AUTO`, `UPDATE`, `NC_TRANSITION`) | те саме |
| `POST /nonconformities` `{detectedAt?, detectedById?, source?, stage, severity?, description, orderId?, sampleId?, analyzerId?, testCode?, immediateCorrection?, rootCause?, correctiveAction?, responsibleId?, dueDate?}` | Реєстрація вручну → **201**, тіло як у `GET /{id}`, стан `OPEN`, номер присвоюється. `orderId` — id або номер замовлення; `sampleId` — id, штрихкод або зовнішній штрихкод (замовлення підставляється з пробірки); `analyzerId` — id або код; `detectedById` типово — поточний співробітник; `dueDate` типово — за важкістю | `NonconformityCreate` (`lab.nonconformity_create`): LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN |
| `PUT /nonconformities/{id}` (те саме тіло + `effectivenessNote?`) | Зміна полів: `null` — без змін, `""` — очистити. Джерело автоматичного запису не змінюється, автоматичне джерело вручну не обирається (400). Тіло відповіді — як `GET /{id}` | `NonconformityUpdate` (`lab.nonconformity_update`): LAB_ADMIN, LAB_DOCTOR |
| `POST /nonconformities/{id}/transition` `{to, comment?, correctiveAction?, effectivenessNote?}` | Перехід стану (тіло відповіді — як `GET /{id}`); `correctiveAction` / `effectivenessNote` можна передати разом із переходом; аудит `NC_TRANSITION` (`{status}` було → стало, коментар) | `NonconformityTransition` (`lab.nonconformity_transition`): LAB_ADMIN, LAB_DOCTOR |

**Стани й переходи:** `OPEN → IN_PROGRESS | ACTION_TAKEN | CANCELLED`; `IN_PROGRESS → ACTION_TAKEN | CANCELLED`; `ACTION_TAKEN → VERIFIED_EFFECTIVE | CLOSED_INEFFECTIVE | IN_PROGRESS`; `CLOSED_INEFFECTIVE → IN_PROGRESS` (повторне відкриття: очищає висновок, `verifiedById`, `verifiedAt`, `closedAt`; попередній висновок — в історії); `VERIFIED_EFFECTIVE`, `CANCELLED` — кінцеві. Умови: `ACTION_TAKEN` — потрібна `correctiveAction`; `VERIFIED_EFFECTIVE`, `CLOSED_INEFFECTIVE` — потрібен `effectivenessNote` (фіксуються `verifiedById`, `verifiedAt`, `closedAt`); `CANCELLED` — потрібен `comment` (причина); `CLOSED_INEFFECTIVE → IN_PROGRESS` — потрібен `comment`. DELETE немає.

**Помилки:** 400 — без `description` або `stage`, невідомий код `source/stage/severity/to`, ручний вибір `SAMPLE_REJECTION`/`QC_LOCKOUT`, невідомі замовлення / пробірка / прилад / співробітник, перехід без обов'язкового поля; 403 — немає права (реєстратор, кур'єр, медсестра не мають і читання); 404 — неіснуючий запис або запис іншої організації; 409 `NC_TRANSITION_NOT_ALLOWED` — перехід поза таблицею вище (`detail` перелічує дозволені); 409 `NC_CLOSED` — `PUT` запису в стані `VERIFIED_EFFECTIVE`, `CLOSED_INEFFECTIVE` або `CANCELLED`.

**Автоматична реєстрація** (у транзакції події-джерела, без дублів за `(source, source_ref)`; `detectedById` — співробітник, що виконав дію): відбраковка пробірки (`SampleService.RejectAsync`) → `SAMPLE_REJECTION`, `PREANALYTICAL`, `MEDIUM`, `source_ref = "{sampleId}:{barcode}"`, відповідь відбраковки додатково містить `nonconformityId`, `nonconformityNumber` (`null`, якщо запис уже був); lockout ВКЯ — за правилом Вестгарда (`POST /qc/results`) і ручний — `QC_LOCKOUT`, `ANALYTICAL`, `HIGH`, `source_ref = lockoutId`, один запис на lockout.

### 12.2. Конфіденційні та кодовані дослідження (ТЗ 28.7)

**Право** `ConfidentialResultsRead` (`lab.confidential_results_read`; типово LAB_ADMIN, LAB_DOCTOR). Конфіденційний тест — показник із `isConfidential = true` (довідник `/dictionaries/tests`, поле `isConfidential`) або будь-який тест анонімного замовлення.

**Поля DTO:**
- `OrderTestDto`: `isConfidential`, `resultMasked` (значення приховано від поточного користувача). Без права `result = {id, displayValue: "конфіденційно", flag: "NONE", referenceDisplay: "", enteredAt, verifiedAt, isAutoVerified, version}` — без числа, рядка, норм.
- `WorklistRowDto` (`/worklist`, `/results/{orderTestId}`, `/panic/pending`): `isConfidential`, `valueMasked`; без права `value: "конфіденційно"`, `numericValue`, `stringValue`, норми, `referenceDisplay`, дельта — `null`, `flag: "NONE"`. Введення результату (`PUT /results/{orderTestId}`) не обмежується.
- `OrderDto`: `isAnonymous`, `anonymousCode`, `hasConfidential` (є хоча б один конфіденційний тест або замовлення анонімне), `patientMasked`; при `patientMasked = true` `patient = {id: "", lastName = fullName = "Анонімно A-26-00001", firstName: "", gender}`.
- `OrderListItemDto`: `isAnonymous`, `anonymousCode`; без права `patientName = "Анонімно {код}"`, `patientAgeGender = null`. Пошук `search` у `/orders` і `/worklist` знаходить і за `anonymousCode`. Те саме маскування ПІБ — у пробірках (`SampleDto.patientName`) і журналах підрозділу (тести: `value: "конфіденційно"`, `flag: null`, `isConfidential`).
- `CreateOrderRequest.isAnonymous` (bool, типово `false`) → `anonymousCode` з нумератора; повторне замовлення (перезабір) успадковує код первинного.

**Бланк:** `GET /orders/{id}/report[.pdf]` — за замовчуванням у рядку конфіденційного тесту «видається особисто» (коментар не друкується); `?includeConfidential=true` — значення, лише з правом `ConfidentialResultsRead`, аудит `CONFIDENTIAL_READ` (`channel: "report"`). Анонімний пацієнт на бланку, етикетці, у друку робочого списку й робочих звітах — завжди кодом, без дати народження й телефону.

**403:** `?includeConfidential=true` без права; `GET /results/{orderTestId}/history` і `GET /results/{orderTestId}/attempts` для конфіденційного тесту без права.

**Аудит перегляду** `CONFIDENTIAL_READ` (`entity = lab_order`) — лише для власника права, один запис на замовлення: `after = {channel: order | result | worklist | panic | result-history | result-attempts | report, tests[], orderTestIds[], anonymousCode, anonymousIdentity}`; відкриття картки анонімного замовлення без результатів — запис про перегляд даних пацієнта.

**Портали й сповіщення:** кабінет пацієнта (`/portal/{patientId}/orders[/{id}]`) — конфіденційний тест `{value: "Результат конфіденційний — отримайте особисто", isConfidential: true, unit/referenceDisplay/flag: null, isAbnormal: false}`; анонімні замовлення не повертаються (список — без них, картка й `report.pdf` — 404); `/portal/{patientId}/history`, `/portal/{patientId}/trend/{testCode}` і внутрішні історія й тренд пацієнта конфіденційних тестів і анонімних замовлень не містять. Портали лікаря й клініки (`/partner/orders*`) — так само; `patientName` анонімного — код, `birthDate: null`, елемент списку має `isAnonymous`; `/partner/critical` конфіденційних тестів і анонімних замовлень не показує. Сповіщення «результат готовий» не створюється для анонімного замовлення і для замовлення лише з конфіденційними тестами (аудит `RESULT_PUBLISHED` містить `patientNotified`); прогресивна видача не повідомляє про конфіденційний тест.

**Події МІС** `RESULT_READY` і `COMPLETED`: payload без значень результатів (значення — лише в `RESULT_VALUES`, розд. 9.1, без конфіденційних), з ознакою `confidential: true | false` (`hasConfidential` замовлення).

Не змінювались (далі за ТЗ 28.7): пакет ЄСОЗ, send-out, `/panic-calls`, `/critical-alerts`; видача за кодом і PIN (FR-GAP-004.5) не реалізована.


## 13. qc: розширений ВКЯ (ISO 15189) і зовнішня оцінка якості (гілка wave/qc, 24.11.2026)

Міграція `W_qc`; таблиці `lab_qc_tea`, `lab_qc_event`, `lab_qc_calibrator_uncertainty`, `lab_qc_signature`, `lab_eqa_program`, `lab_eqa_analyte`, `lab_eqa_round`, `lab_eqa_sample`, `lab_eqa_result`, `lab_eqa_alternative`, `lab_comparability_study`, `lab_comparability_value`, `lab_method_validation`, `lab_qc_risk` (усі з `tenant_id` і RLS). Усі шляхи — під `/api/v1/lab`. Помилки — як у розд. 1; бізнес-коди: `EQA_CAPA_OPEN` (409, раунд із незакритою CAPA), `MV_CRITERIA_FAILED` (409, критерії верифікації не виконано).

**Права (нові):** `lab.qc_tea_manage`, `lab.qc_rules_apply`, `lab.qc_lot_accept`, `lab.qc_event_manage`, `lab.qc_uncertainty_manage`, `lab.qc_sign`, `lab.eqa_manage`, `lab.eqa_result_enter`, `lab.eqa_evaluate`, `lab.comparability_manage`, `lab.method_validation_manage`, `lab.qc_risk_manage`.

### 13.1. TEa, Sigma, правила (FR-QC-010…012, FR-QC-014)
- `GET/POST /qc/tea`, `POST /qc/tea/import-reference` (довідник CLIA), `GET /qc/tea/effective?testCode&analyzerId` — допустима загальна похибка, версії з датою набуття чинності; джерело `CLIA | BIOVAR | MANUFACTURER | CUSTOM`.
- `GET /qc/sigma?analyzerId&testCode&format=json|xlsx` — σ = (TEa% − |bias%|) / CV% на трійку (прилад, показник, рівень), клас, пропонований набір правил, точки діаграми рішень.
- `POST /qc/materials/{id}/apply-rules` `{ rules[], reason }` — застосування до `activeRules[]` з аудитом; `POST /qc/sigma/capa` — запис CAPA для показника зі Sigma нижче порога (ідемпотентно за `(source, sourceRef)`).
- Додаткові правила `2of3_2s, 3_1s, 7_T, 8_x, 12_x`, міжрівневі `2_2s_L`, `R_4s_L`; `violations[]` активного lockout; підписаний протокол розблокування.

### 13.2. Невизначеність (FR-QC-013)
`GET/POST /qc/calibrator-uncertainty`, `DELETE …/{id}`; `GET /qc/uncertainty?analyzerId&testCode` (u_Rw, u_cal, u_bias, U при k = 2); `POST /qc/uncertainty/reports`, `GET /qc/uncertainty/reports/{id}?format=json|pdf|xlsx`.

### 13.3. Карти, події, лот (FR-QC-015, FR-QC-016, FR-TND-031)
- `GET /qc/ewma?materialId&testCode&lambda&l`, `GET /qc/z-chart?analyzerId&testCode&days`, `GET /qc/cumulative`.
- `GET /qc/range-chart?testCode&materialId&analyzerId&days&subgroupSize` — R (n = 2…10) або MR (n = 1), `d3`, `d4`, `rBar`, `ucl`, `lcl`, `points[]`.
- `GET /qc/retrospective?analyzerId&testCode&from&to` — частоти правил, тренди, `lookBack[]` (вікно, кількість пацієнтських результатів, замовлення).
- `GET/POST/PUT/DELETE /qc/risks` — реєстр ризиків методики (`probability`, `severity` 1…5, `score`, `level`).
- `GET/POST /qc/events`, `DELETE /qc/events/{id}`; мітки на `GET /qc/levey-jennings` (`events[]`: калібрування, lockout, лот реагенту/контролю, ручні, події модулів-провайдерів `IQcChartEventProvider`).
- `POST /qc/materials/{id}/lot-change`, `GET /qc/materials/{id}/lot-stats`, `POST /qc/materials/{id}/accept-targets` — зміна лоту з тимчасовими цілями та їх прийняття за паралельним періодом.

### 13.4. Підписи (FR-GAP-042)
`GET/POST /qc/signatures` — електронний підпис документа (тип, `documentId`): ПІБ, посада, час, SHA-256 вмісту; підписи ставляться протоколу lockout, звіту про невизначеність, висновку зіставності.

### 13.5. ЗОЯ (FR-TL-001…007)
- `GET/POST/PUT /eqa/programs`, аналіти й сертифікат; `GET /eqa/reminders` (прострочені й найближчі раунди).
- `GET/POST /eqa/rounds`, `GET /eqa/rounds/{id}`, `PUT /eqa/results/{id}`, `POST /eqa/rounds/{id}/submit`, `POST /eqa/rounds/{id}/evaluation`, `POST /eqa/rounds/{id}/evaluation/import` (CSV звіту провайдера: `sampleCode;analyte;assigned;sigmaPt;peerMean;peerSd;participants;providerEvaluation`), `POST /eqa/rounds/{id}/close` (`justification`).
- Коннектор: QC-зразки зі штрихкодом `EQA-{yy}-{00000}` потрапляють у результати раунду (`valueSource = CONNECTOR`).
- Оцінка: z-score, SDI, % відхилення проти TEa; пріоритет оцінки провайдера; тренд (2 сумнівні поспіль або 2 з 3 з одного боку); незадовільний результат створює CAPA (`source = EQA`).
- `GET/POST/PUT /eqa/alternatives` — альтернативна оцінка (критерій TEa/2); `GET /eqa/annual-report?year&format=json|xlsx|pdf`.
- Зіставність: `GET/POST /qc/comparability`, `…/{id}/values`, `…/{id}/pull` (підтягування з ЛІС за штрихкодами), `…/{id}/conclude` (Бланд-Альтман, критерій TEa/2, Пассінг-Баблок).
- Верифікація методик (FR-GAP-033): `GET/POST/PUT /qc/method-validations`, `GET …/status`, `POST …/{id}/complete` (409 `MV_CRITERIA_FAILED`).

**Точка інтеграції з журналом ТО (equipmicro):** `QcEventService.RegisterAsync(...)` та інтерфейс `IQcChartEventProvider` — події обслуговування приладів додаються до міток карти без зміни контракту.
## 13. Обладнання, склад, мікробіологія, ПЛР/ІФА (потік equipmicro; міграція EF `W_equipmicro`)

Нові таблиці (RLS за організацією, `GRANT … TO lab_app`, власник `lab_migrator`): `lab_equipment_passport`, `lab_equipment_document`, `lab_equipment_event`, `lab_equipment_maintenance_plan`, `lab_equipment_downtime`, `lab_equipment_lookback`, `lab_result_attachment`, `lab_stock_item`, `lab_stock_level`, `lab_stock_movement`, `lab_stock_inventory`, `lab_stock_inventory_line`, `lab_purchase_request`, `lab_purchase_request_line`, `lab_cost_norm`, `lab_micro_code_map`, `lab_micro_expert_rule`, `lab_micro_infection_locus`, `lab_micro_instrument_profile`, `lab_assay_protocol`, `lab_plate_run`, `lab_plate_well`. Нові колонки: `lab_culture_order` (локалізація інфекції, `admission_at`, `specimen_taken_at`, `hospital_acquired*`), `lab_susceptibility_result` (`raw_interpretation`, `is_atu`, `applied_rule_code`, `rule_comment`, `hidden_on_report`, `rule_cancelled`), `lab_eucast_breakpoint` (ATU, ECOFF).

Нові права (`ApplicationOperations`, `lab.<snake>`): `EquipmentManage` (ADMIN, DOCTOR), `EquipmentEventCreate` (+TECH), `EquipmentReturnOverride` (ADMIN, DOCTOR), `StockManage` (ADMIN, DOCTOR), `StockMovement` (+TECH), `MicrobiologySettings` (ADMIN, DOCTOR), `MicrobiologyWhonetExport` (ADMIN, DOCTOR), `MicrobiologyInstrumentImport` (+TECH), `PlateAssaySettings` (ADMIN, DOCTOR), `PlateAssayRun` (+TECH). Перегляд — `LabStaff`; складські й мікробіологічні маршрути — модулі `reagents` / `microbiology`.

### 13.1. Обладнання `/equipment` (ТЗ 28.5, FR-GAP-032.1…6, FR-TL-017/018, FR-GAP-030)

Статус приладу `AnalyzerServiceStatuses`: `ACTIVE | MAINTENANCE | REPAIR | RETIRED | WRITTEN_OFF` (WRITTEN_OFF виключений з маршрутизації; REPAIR — причина недоступності «ремонт»).

| Метод і шлях | Призначення |
|---|---|
| `GET /equipment` | Список приладів: паспорт-скорочення, статус, технічний стан, бейдж ТО `maintenanceBadge` (`RED` прострочено, `YELLOW` не відмічено, `DUE` сьогодні, `NONE`) |
| `GET /equipment/{analyzerId}` | Картка `{analyzer, passport, techState{state,code,message,at,reagentLevels}, documents, downtime, maintenance[], allowedStatuses[]}` |
| `PUT /equipment/{analyzerId}/passport` | Паспорт (EquipmentManage): інвентарний/серійний №, виробник, модель, рік, постачальник, сервіс, введення, гарантія |
| `POST /equipment/{analyzerId}/documents` `{kind, fileName, contentType, contentBase64, note}`; `GET`/`DELETE /equipment/documents/{id}` | Документи (до 10 МБ) |
| `POST /equipment/{analyzerId}/status` `{to, reason?, justification?}` | Зміна статусу; відкриває/закриває простій, пише подію. Повернення в `ACTIVE` після `REPAIR`/`RETIRED` або події з впливом на результати потребує успішної останньої серії ВКЯ по кожному матеріалу й цілі після початку простою без активного lockout — інакше 409 `EQUIPMENT_QC_REQUIRED`; з `justification` і правом `EquipmentReturnOverride` дозволено. 409 `EQUIPMENT_STATUS_NOT_ALLOWED` — недозволений перехід |
| `GET /equipment/{analyzerId}/return-check` | `{qcRequired, canReturn, since, levels[], missing[]}` |
| `GET /equipment/{analyzerId}/qc-markers?from&to` | Мітки подій для карти Леві-Дженнінгса (сервісне/місячне ТО, калібрування, ремонт, інцидент, ПЗ, переміщення, повірка, повернення в роботу) — використовує потік `qc` |
| `GET /equipment/downtime-report?from&to&analyzerId` | Простої за період у хвилинах і за статусами |
| `GET /equipment/events?analyzerId&kind&from&to`, `GET /equipment/events/{id}` | Журнал і картка з історією змін (аудит) |
| `POST /equipment/events` | Запис (EquipmentEventCreate); лише ручні типи `MAINT_DAILY/WEEKLY/MONTHLY/SERVICE`, `CALIBRATION`, `REPAIR`, `INCIDENT`, `SOFTWARE`, `RELOCATION`, `VERIFICATION`; `affectsResults=true` — автоматична НК (`source=EQUIPMENT`, ключ — id події, ідемпотентно) і список look-back |
| `PUT /equipment/events/{id}` | Виправлення з `correctionReason` (обов'язково), `revision++`, тип/прилад не змінюються. `DELETE` — 405 `EQUIPMENT_EVENT_IMMUTABLE` |
| `POST /equipment/events/{id}/sign` | Підпис запису |
| `GET /equipment/events/{id}/lookback`; `POST /equipment/lookback/{itemId}/review` `{status: REVIEWED\|CORRECTED, note}` | Look-back: результати з приладу від останньої успішної ВКЯ (без неї — 7 діб) до події; `CORRECTED` потребує `note` |
| `GET/POST/PUT/DELETE /equipment/maintenance-plans`, `GET /equipment/maintenance-status`, `POST /equipment/maintenance-plans/{id}/complete` | Регламенти ТО з чек-листом; виконання лише при повністю відміченому чек-листі |
| `GET /results/{orderTestId}/attachments` | Графіки з приладу: `[{id, kind: IMAGE\|HISTOGRAM\|SCATTERGRAM, channel, dataUri\|series\|points}]` |
| `GET /results/{orderTestId}/traceability` | Простежуваність (FR-GAP-030) `{reagentLots[], calibration, controls[], controlsOk}` — обчислюється за журналами на момент вимірювання, окремо не зберігається |

Коннектор: `POST /connector/device-status` `{analyzerId, state: OK|WARNING|ERROR, code?, message?, reagentLevels?[{name, percent|remaining}], at?}` (подія `DEVICE_MESSAGE`, дедуплікація 10 хв); `POST /connector/result-attachments` `{analyzerId, barcode, testCode|analyzerCode, kind, channel, contentType, dataBase64 | series | points | hl7}`; HL7 OBX типу `ED` — зображення, `NA` — гістограма/скатерограма.

Послуги приладу (FR-EQP): `PUT /analyzers/{id}/services` приймає `biomaterialTypeId` (`0` — очистити); `GET /analyzers/{id}/services` повертає `biomaterialTypeId`; `POST /analyzer-services/bulk` `{analyzerIds[], profileIds[], isEnabled, dryRun}` → `{dryRun, affected, analyzers, results[]}` (вимкнення переназначає чергу); `GET /analyzer-services/matrix?departmentId` — фільтр приладів за підрозділом.

### 13.2. Склад і собівартість `/stock` (ТЗ 28.14, FR-REA-003, 005…008)

`GET|POST|PUT /stock/items` (категорії `REAGENT|TUBE|TIP|CUVETTE|CONTROL|CALIBRATOR|PPE|OTHER`; `packPrice`, `packSize`, розрахункова `unitValue`); `PUT /stock/items/{id}/levels` `[{divisionId?, minQty, maxQty}]`; `GET /stock/balances`, `GET /stock/movements`; `POST /stock/receipts` (для REAGENT/CONTROL/CALIBRATOR обов'язкові лот і термін, інакше 400), `POST /stock/transfers`, `POST /stock/write-offs` (`reason: DEFECT|EXPIRED|OTHER`; 409 `STOCK_INSUFFICIENT`), `POST /stock/auto-consume {from,to,divisionId?}` (за нормами × (1+повтори), ідемпотентно); інвентаризація `GET|POST /stock/inventories` (409 `STOCK_INVENTORY_OPEN`), `PUT …/{id}/counts`, `POST …/{id}/post` (коригування `INVENTORY_ADJUST`, акт з розбіжностями); `GET /stock/alerts` (`BELOW_MIN`/`EMPTY`) — разом з `/reagents/alerts` формує бейдж пункту меню «Реагенти»; заявки `GET /stock/purchase-requests[/{id}]`, `PUT …/{id}/lines`, `POST …/{id}/send`, `GET …/{id}/export` (CSV) — чернетка `PR-{yy}-{00000}` будується автоматично до максимуму, кратно упаковці; `GET|PUT /stock/cost-norms[/{testCode}]`; `GET /stock/cost-report?from&to&testCode` → `{rows[{testCode, patientTests, rerunPct, materialsPerTest, qcSharePerTest, costPerTest, price, margin, marginPct, totalCost}], totalCost}`.

### 13.3. Мікробіологія — розширення `/microbiology/*` (ТЗ 28.8, FR-MIC-009…013, FR-TND-019)

- `PUT /microbiology/cultures/{id}/infection` `{infectionLocusCode?, infectionType?, admissionAt?, specimenTakenAt?, hospitalAcquired?, resetHospitalAcquired?}` — «внутрішньолікарняна» автоматично при > 48 год від госпіталізації, лікар може змінити вручну (автовизначення вимикається) або скинути; `GET|POST|PUT /microbiology/infection-loci`. Дата госпіталізації з МІС не передається — задається вручну.
- Категорії: `S|I|R`, `ATU` (без автокатегорії), `WT|NWT` (ECOFF); у чутливості поля `rawInterpretation, isAtu, appliedRuleCode, ruleComment, hiddenOnReport, ruleCancelled, inferred`.
- Експертні правила: `GET|POST|PUT|DELETE /microbiology/expert-rules`, `POST …/load-eucast-starter`, `POST /microbiology/isolates/{id}/apply-rules`, `POST /microbiology/susceptibility/{id}/cancel-rule {reason}` (409 `MICRO_RULE_NOT_APPLIED`). Дії `SET_R | SET_CATEGORY | ADD_COMMENT | HIDE`; `inferUntested` додає рядок `INFERRED`.
- WHONET: `GET|POST|DELETE /microbiology/code-maps`, `GET /microbiology/whonet/preview?from&to`, `GET /microbiology/whonet/export` (UTF-8, TAB або `;`, псевдонім пацієнта HMAC-SHA256, ПІБ не вивантажується; незіставлені коди — у `unmapped` і заголовку `X-Whonet-Unmapped`).
- Прилади: `GET|POST|PUT /microbiology/instrument-profiles` (`vendor: VITEK2|VITEK_MS|PHOENIX|MALDI_BIOTYPER|BACTALERT|GENERIC`, `dataKind: AST|ID|BLOOD_CULTURE`, `format: CSV|ASTM`, `columns`), `POST /microbiology/instrument-import {profileCode, content}`.
- Статистика `GET /microbiology/statistics?from&to&departmentId&organismCode&firstIsolateOnly&minIsolates` → `{totals, pathogens[], susceptibility[{organism, antibiotics[{tested, s, i, r, susceptiblePct, …}]}], wards[], hospitalAcquired{cultures, sharePct, byOrganism[]}}` (FR-TND-019, бактеріологічна частина; патологічні результати й методики — потік `bench`).

### 13.4. ПЛР та ІФА `/plate-assays` (ТЗ 28.21, FR-TL-031/032)

### Генетика та вірусологія (FR-TL-033, wave tl)
`GET /genetics-virology/catalog` — типовий каталог (підрозділи `VIROLOGY`/`GENETICS`, показники `GV_*`, панелі `GV_PANEL_*`, протоколи `GV_PCR_*`) з ознакою `exists`; `POST /genetics-virology/provision` (право `PlateAssaySettings`) — ідемпотентно створює відсутнє → `{sections, tests, panels, protocols}`; `POST /genetics-virology/interpret {quantity?, copiesPerIu?, loq?, detected?, controlsValid?, criticalLog10?}` → `{status: QUANTIFIED|DETECTED_BELOW_LOQ|DETECTED_NOT_QUANTIFIED|NOT_DETECTED|INVALID, result, interpretation, iu, log10, critical, requiresRetest}`; `POST /genetics-virology/consent-check {patientId, testCodes[]}` → `{required, geneticTests[], granted, allowed}`. Згода: `PUT /patients/{id}/consents` з `kind=GENETIC_TESTING`; `POST /orders` з показником категорії `GENETICS` без чинної згоди → `409 GENETIC_CONSENT_REQUIRED` (анонімні замовлення — без перевірки). Конфігурація: `Demo:SeedData` (типово `false`) — демо-дані створюються лише явно; `Lab:SeedDemoData` — застарілий псевдонім.

`GET|POST|PUT /plate-assays/protocols` (`kind: PCR|ELISA`; PCR — `targets[{target, testCode, ctCutoff, slope?, intercept?, loq?, unit?}]`, `icTarget`, `icCtMin/Max`; ELISA — `testCode`, `cutoffFormula: NC_MEAN_PLUS|NC_MEAN_TIMES|CAL_MEAN_TIMES|FIXED`, `cutoffK`, `greyLow/greyHigh`, `ncMaxOd`, `pcMinOd`, `blankSubtract`); `POST /plate-assays/runs {protocolCode, fileName, content, layout?[{well, role: SAMPLE|NC|PC|CAL|BLANK, barcode}]}` — розрахунок серії; `GET /plate-assays/runs[/{id}]`; `POST /plate-assays/runs/{id}/apply` — перенесення валідних результатів через конвеєр результатів (`IsSystem`), повторно не дублює (409 `PLATE_RUN_INVALID` для невалідної серії). Інтерпретація лунки: `DETECTED | NOT_DETECTED | INVALID` (ПЛР), `POSITIVE | NEGATIVE | GREY_ZONE` (ІФА), `CONTROL_OK | CONTROL_FAIL`; `INVALID` і `GREY_ZONE` — `retestRequired`. ПЛР: «виявлено» при Ct ≤ порога, інакше «не виявлено» лише при Ct внутрішнього контролю в межах, кількість `10^((Ct−intercept)/slope)` (нижче LoQ — без числа). FR-TL-033 (генетика, вірусологія) модулем не проєктується до підтвердження попиту.
## Потік bench: робоче місце лаборанта й лікаря

Усі маршрути під `/api/v1/lab`. Права `lab.<snake>` (PermissionCatalog): `counting_template_manage`, `result_dictionary_manage`, `results_bulk_enter`, `result_interpretation_write`, `interpretation_template_manage`, `critical_value_manage`, `critical_value_approve`, `critical_escalation_manage`, `result_annul`.

| Метод і шлях | Призначення |
|---|---|
| `GET /counting-templates?appliesTo=&includeInactive=` | Шаблони підрахунку (власні + вбудовані `LEUKO_FORMULA`, `LEUKEMIA_FORMULA`, `MYELOGRAM`, `RETIC_1000`); відсотки до показників записуються з точністю кроку підрахунку (100 клітин — цілі, 200 і 500 — десяті, 400 — соті, 1000 — десяті: 15 з 1000 = 1,5 %) |
| `POST/PUT/DELETE /counting-templates[/{id}]` | Керування власними шаблонами (клітини: `code,name,key,percentTestCode,absoluteTestCode,excludedFromTotal`; ціль 10–2000) |
| `POST /counting-templates/{code}/replay` `{keys,target,layout}` | Повтор натискань: `cells[].count/percent`, `events` (`TICK,FIFTY,DONE,LOCKED,UNDO,UNKNOWN_KEY,FINISH`), `locked`, `total` |
| `POST /differential-counts` `{orderId,orderTestId?,templateCode,target?,keys\|counts,morphology,comment}` | Зберегти завершений підрахунок: `{written,failed,notInOrder,warnings,repeat}`; 400 якщо сума ≠ ціль |
| `GET /orders/{id}/differential-counts` | Історія підрахунків замовлення |
| `GET/POST/PUT/DELETE /result-dictionary`, `GET /result-dictionary/lookup?testCode=&q=`, `PUT /result-dictionary/free-text/{testCode}` `{allow}` | Словник результатів (код → значення, `isAbnormal`) |
| `POST /results/bulk` `{orderTestIds,numericValue\|stringValue,comment}` | Масове введення: `{requested,applied,appliedIds,failed}`; 400 для різних показників, 409 `BULK_CRITICAL_FORBIDDEN` |
| `GET /results/scan?barcode=&testCodes=` | Потокове введення: `rows`, `firstEmptyOrderTestId`, `complete`; 404 `UNKNOWN_BARCODE`, 409 `NO_TESTS` |
| `POST /results/{orderTestId}/annul` `{reason}` | Анулювання верифікованого результату (відкликання бланка, подія `RESULT_ANNULLED`); 409 `NOT_VERIFIED`/`NO_RESULT` |
| `GET /orders/{id}/interpretations`, `PUT /orders/{id}/interpretation`, `PUT /results/{orderTestId}/interpretation` `{text,templateId}`, `GET /results/{orderTestId}/interpretation-suggestions` | Інтерпретації лікаря, версії, підказки шаблонів |
| `GET/POST/PUT/DELETE /interpretation-templates` | Умовні шаблони (`flagCondition ANY\|H\|L\|A\|N\|C`, `valueFrom/To`, `secondTestCode`, `secondFlagCondition`) |
| `GET/POST/PUT/DELETE /critical-values`, `POST /critical-values/{id}/approve`, `POST /critical-values/import-defaults` | Довідник критичних значень (затверджені діють, зміна меж скидає затвердження) |
| `GET/PUT /critical-escalation-steps` | Ланцюг ескалації (до 5 ланок: `title,afterMinutes,employeeId,isActive`); `mode: CHAIN\|SINGLE` |
| `GET /critical-alerts/report` | Звіт: `total,acknowledged,median/p90 хв,withinTargetPct,escalated,byLevel,byTest` |
| `GET/PUT/DELETE /me/preferences[/{key}]` | Особисті налаштування користувача (ключ `^[a-z0-9._-]{1,64}$`, до 16 КБ; `GET /me/preferences?prefix=ui.` — список за префіксом). Налаштування інтерфейсу (FR-TND-011/012) — ключі `ui.*` зі значенням-рядком: `ui.locale` (`uk`|`en`), `ui.reportlang` (`uk`|`en`|`both`), `ui.theme` (`light`|`dark`|`contrast`), `ui.fontsize` (`small`|`medium`|`large`), `ui.density` (`compact`|`normal`|`comfortable`), `ui.startpage` (назва маршруту, `^[a-z0-9/_-]{1,64}$`); недопустиме значення → 400. Налаштування таблиць і вкладок (ТЗ розд. 33) перевіряються за схемою: `tbl.<маршрут>.<хеш колонок>` — `{ order: [назви колонок], hidden: [назви], widths: { назва: 30..1200 } }` (до 200 колонок, назви до 80 символів, інших полів немає); `mdi.tabs` — `{ tabs: [{ id, path, title }], active }` (до 20 вкладок; `path` — відносний шлях застосунку, що починається з «/», до 400 символів; чужі адреси `https://…`/`//…` відхиляються); `mdi.mode` — `replace`|`new`; порушення → 400. Інші ключі (збережені фільтри — `work.*`, `table.*`, `counter.*`) — довільний JSON. Експорт таблиці — `POST /export/table` (FR-TND-007): веб-клієнт передає лише видимі колонки в порядку екрана з українськими заголовками, рядки після фільтра й сортування, числові колонки — `type: "number"` |
| `GET/PUT /analytics/tat/norms` | Нормативи етапів TAT (хвилини 1–1440 або `null`); `GET /analytics/tat` додає `tiles` і `norms` |

Рядок `GET /worklist` містить `flagLabel/flagColor/flagIcon/flagBlink`, `statusLabel/statusColor/statusIcon`, `receivedAt`, `turnaroundHours`, `isOverdue`, `operatorComment`, `annulReason`; `GET /worklist?orderId=&testCode=&labSectionId=` для глибоких посилань. `PUT /results/{orderTestId}` для ручного числа поза фізіологічними межами без `comment` повертає 400 (поле `comment`). `DELETE /dictionaries/tests/{id}` для показника із залежностями повертає `deactivated:true` і `dependencyDetails`; зміна `resultType` показника з результатами потребує `confirmResultTypeChange:true` (409 `RESULT_TYPE_CHANGE_CONFIRM`). Міграція `W_bench`: таблиці `lab_counting_template`, `lab_differential_count`, `lab_result_dictionary_item`, `lab_result_interpretation`, `lab_interpretation_template`, `lab_critical_value`, `lab_critical_escalation_step`, `lab_user_preference`.

Додатково (потік bench, тендер): `PUT /results/{orderTestId}/flag` `{flag,comment}` — ручна зміна референтного прапорця лікарем (FR-TND-028; 400 без коментаря, 409 `FLAG_UNCHANGED`); `GET /analytics/abnormal?from=&to=&groupBy=test|section|day|method` — статистика патологічних результатів (FR-TND-019).

Додатково (FR-TND-026/027): `PUT /results/{orderTestId}` приймає `methodCode`+`methodReason` (причина обов'язкова, якщо методика відрізняється від автовизначеної; 400 якщо методики немає в довіднику `method-types`); `POST /results/{orderTestId}/rerun` приймає `methodCode` (потрібна `reason`); рядок робочого списку містить `methodCode`, `plannedMethodCode`, `groupCode`; `GET /results/{id}/attempts` і `/history` повертають `methodCode`; `GET /orders/{orderId}/test-groups` — групи показників зі статусом PENDING/IN_PROGRESS/RESULTED/VERIFIED і підпоказниками; довідник `tests` приймає `parentTestCode` (два рівні; 400 при порушенні); мапа параметрів приладу приймає `methodCode`.
## 12.3. Потік «звіти» (24.11.2026): CAPA-дії, конфіденційність, видача, конструктор, документи, етикетки (ТЗ 28.6, 28.7, 28.11, 28.12, 28.15, 28.21а)

Усі маршрути — `/api/v1/lab/…`. Право вказано в `ApplicationOperations` / `PermissionCatalog` (`lab.<snake>`); налаштування за замовчуванням — `db/seed/security.json`.

### Коригувальні дії CAPA (FR-GAP-034.4…034.8)

| Маршрут | Призначення | Право |
|---|---|---|
| `POST /nonconformities/{id}/actions` `{description, responsibleId?, dueDate?}` | Нова дія (номер `no` у запису) | `NonconformityUpdate` |
| `PUT /nonconformities/{id}/actions/{actionId}` `{status?, description?, responsibleId?, dueDate?, comment?}` | `DONE` — відповідальний або керівник; `CANCELLED` — лише з `comment` (400), виконана дія незмінна (409) | відповідальний / `NonconformityUpdate` |
| `POST/GET /nonconformities/{id}/actions/{actionId}/evidence` | Доказ виконання (multipart `file`), контрольна сума SHA-256 | як вище |
| `GET /nonconformities/my-actions`, `GET /nonconformities/badge` | Мої відкриті дії; лічильники для меню | персонал |
| `GET/PUT /nonconformities/settings` | `categories`, `processSteps`, `qualityManagerId` (відповідальний за якість) | LAB_ADMIN |
| `POST /nonconformities/reminders/run` | Нагадування за день до строку, ідемпотентно `{queued}` | LAB_ADMIN |
| `GET /nonconformities/review-report?from&to&format` | Звіт для аналізу керівництвом (`json`, `xlsx`, `pdf`, `docx`, `csv`) | LAB_ADMIN, LAB_DOCTOR |

Помилки: 409 `CAPA_ACTIONS_OPEN` (перехід у `ACTION_TAKEN` при відкритих діях); 403 при закритті без права `NonconformityClose` / ролі відповідального за якість.

### Конфіденційні дослідження та журнал доступу (FR-GAP-004.x, FR-GAP-005)

`POST /confidential/issue {code, pin}` (HTML-бланк; 409 `PIN_INVALID`, `PIN_LOCKED`, `PIN_ALREADY_USED`, `NOT_READY`) — право `ConfidentialResultsIssue`; `POST /orders/{id}/anonymous-pin/reset {reason?}` — `ConfidentialResultsRead`, відповідь `{pin}` показується один раз; `GET /result-access-log?from&to&orderId&patientId&employeeId&action&confidentialOnly&format` — `ResultAccessLogRead`. Налаштування: `PUT /payers/{id}` (`allowConfidentialPortal`), `PUT /settings/lab` (`confidentialPatientNotice`), довідник показників (`isConfidential`, `confidentialExternalAllowed`).

### Формати та журнал друку (FR-TND-008, FR-TND-029)

`GET /orders/{id}/report/file?format=pdf|html|docx|rtf|odt|ods|xlsx|csv|dbf|jpeg|png|xls|doc&variant&lang&codePage=866|1251` — бланк у вибраному форматі (`ReportFormats`); `xls` — справжня книга Excel 97–2003 (NPOI), `doc` — RTF-вміст у файлі `.doc` (Word відкриває за вмістом; бінарний Word-формат не створюється; FR-TND-041, ТЗ розд. 34); усі звітні маршрути (`/reports/{type}`, `/work/…`, `/report-designer/reports/{id}/run`, `/nonconformities/review-report`, `/result-access-log`) приймають той самий параметр `format` і `codePage`. `GET /orders/{id}/print-log` → `{items:[{at, employee, channel, action, version, comment}]}`.

### Пакетна видача й автовідправка (FR-GAP-070.1…070.3, FR-TND-018/030)

| Маршрут | Призначення | Право |
|---|---|---|
| `GET /report-batch/candidates?from&to&departmentId&doctorId&payerId&state=all|notPrinted|notSent&take` | Готові бланки `{total, items}` | `ReportBatchIssue` |
| `POST /report-batch/print {orderIds? | filter?, format=pdf|zip, titlePage?, title?, includeConfidential?}` | Один PDF із титульним аркушем або ZIP; заголовки `X-Printed`, `X-Skipped`, `X-Batch-Id`; 400 без `orderIds` і `filter`; 409 `BATCH_TOO_LARGE` (>300), `NOTHING_TO_PRINT` | `ReportBatchIssue` |
| `GET /report-deliveries?orderId&channel&status&from&to&take` | Журнал доставки | `ReportBatchIssue` |
| `GET/POST/PUT/DELETE /report-delivery-settings` `{targetType: CLIENT|DOCTOR, targetId, channel: PORTAL|EMAIL_LINK|EMAIL_ZIP|WEBHOOK, mode: EACH|EVERY_N_HOURS|AT_TIME, everyHours?, atTime?, format: SEPARATE|COMBINED, email?, webhookUrl?, isActive?}` | Одне налаштування на одержувача (409 при повторі) | `ReportDeliverySettings` |
| `POST /report-deliveries/run` → `{processed}` | Позачерговий прохід (фоновий процес `ReportsWaveWorker` робить те саме) | `ReportDeliverySettings` |

**Вебхуки автовідправки звітів (канал `WEBHOOK`) — захист від SSRF.** Правила для `webhookUrl` (перевіряються при збереженні налаштування — 400 з полем `webhookUrl` — і ще раз безпосередньо перед кожною відправкою):
- схема лише `https`; `http` — тільки якщо `Lab:Webhooks:AllowHttp=true`; інші схеми, логін/пароль в адресі, `localhost`/`*.localhost` заборонені;
- заборонені адреси (літеральні та ті, на які резолвиться хост — перевіряються ВСІ записи DNS, включно з IPv4-mapped IPv6): `0.0.0.0`, `127.0.0.0/8`, `::1`, `10/8`, `172.16/12`, `192.168/16`, `169.254/16` (у т.ч. metadata `169.254.169.254`), `100.64/10`, multicast/зарезервовані, `fc00::/7`, `fe80::/10`, `::`;
- захист від DNS rebinding: перед відправкою хост резолвиться повторно, з'єднання встановлюється саме на перевірену IP (`SNI`/`Host` лишаються з адреси), редиректи не виконуються (3xx вважається помилкою доставки), проксі вимкнено;
- таймаут запиту `Lab:Webhooks:TimeoutSeconds` (типово 20, 1–120) і ліміт розміру відповіді `Lab:Webhooks:MaxResponseBytes` (типово 65536); перевищення — помилка доставки;
- опційний allow-list `Lab:Webhooks:AllowedHosts` (масив або список через кому; підтримується `*.domain.ua`); якщо заданий — інші хости відхиляються.
Повідомлення про відмову — українською (у відповіді валідації та в `lastError` журналу доставки). Реалізація: `ReportWebhookGuard` (`Services/ReportWebhookGuard.cs`), тести `Services/ReportWebhookGuardTests.cs`.
| `POST /report-handover-acts {orderIds, payerId?, recipientName}`, `GET /report-handover-acts`, `GET /report-handover-acts/{id}/pdf` | Акт передачі `АП-РРРРММ-NNNN` | `ReportBatchIssue` |

Статуси доставки: `SENT`, `FAILED` (до 3 спроб), `SKIPPED`, `NOT_CONFIGURED` (поштову скриньку лабораторії не налаштовано), `QUEUED`, `PRINTED`.

### Конструктор звітів і розклад (FR-TL-019, FR-RPT-014, FR-TND-018)

`GET /report-designer/datasets` → набори `orders|tests|samples|qc|finance` із полями; `GET/POST/PUT/DELETE /report-designer/reports` `{name, dataset, roles?, definition:{columns, groupBy, aggregates:[{field, fn: count|sum|avg|median|min|max, as}], filters:[{field, op, value}], sort}}` — право `ReportDesigner` (перегляд — власник, ролі зі списку `roles`, адміністратор); `GET|POST /report-designer/reports/{id}/run?from&to&format` (POST приймає додаткові `filters`). `GET/POST/PUT/DELETE /report-schedules` `{name, reportType (каталожний або custom:{id}), params{periodDays|previousMonth}, frequency: DAILY|WEEKLY|MONTHLY, atTime, dayOfWeek?, dayOfMonth?, emails, format}`, `POST /report-schedules/{id}/run` → `{status, error, rows}`, `GET /report-schedules/{id}/preview?format` — право `ReportSchedules`.

### Шаблони бланків, етикетки, документи (FR-TL-020, FR-TL-021, FR-TND-009)

`GET /report-templates/{id}/history`; зміна чи видалення версії, що використана у виданих бланках, — 409 `TEMPLATE_IN_USE`. `GET /label-templates/fields`; `GET/POST/PUT/DELETE /label-templates` `{name, widthMm, heightMm, dpi, printerLanguage: ZPL|EPL|null, fields:[{field, x, y, fontSize, bold, barcodeType, barcodeHeight, text}], divisionId?, printerName?, isDefault?}` (право `LabelTemplates`), `GET /label-templates/{id}/preview.pdf`, `POST /label-templates/preview.pdf|preview.code`. `GET /documents?category`, `POST /documents` (multipart: `name`, `kind` DOCX|RTF|XLSX, `category`, `roles`, або `file`), `GET /documents/{id}/editor?version`, `PUT /documents/{id}` `{html | sheets, baseVersion, comment}` (409 `DOCUMENT_VERSION_CONFLICT`), `GET /documents/{id}/versions`, `POST /documents/{id}/versions/{n}/restore`, `GET /documents/{id}/file?version&format`, `DELETE /documents/{id}` — запис потребує `DocumentsEdit`. FR-TND-041: `POST /documents` приймає також `.doc` (Word 97–2003: текст і таблиці; RTF чи DOCX під розширенням `.doc` теж) і `.xls` (усі аркуші, значення клітинок) — вони перетворюються на DOCX/XLSX (відповідь містить `importedFrom`, `converted`; версія 1 має коментар «Імпортовано з …»); пошкоджений, зашифрований паролем або чужий за вмістом файл — 400. `GET /documents/{id}/file?format=` для XLSX: `xlsx|xls`; для DOCX: `docx|doc|rtf`; для RTF: `rtf|doc|docx` (інакше 400); `.xls` — справжній Excel 97–2003 (до 65 536 рядків і 256 стовпців, інакше 409), `.doc` — RTF-вміст.

### Форми зовнішньої звітності МОЗ і розріз за контрагентом (FR-TND-019, ТЗ розд. 34)

У каталозі `GET /reports` з'явилися типи `moh-volume` (МОЗ-Л1: обсяги за підрозділами та групами показників), `moh-period` (МОЗ-Л2: помісячно за підрозділами), `moh-payer` (МОЗ-Л3: зведення за контрагентом). Маршрут `GET /reports/{type}?from&to&source&department&format=json|xlsx|xls|csv|docx|doc|pdf|dbf…` (право `WorkReportsRead`, права на звіти — як у решти каталогу); рядки мають нумерацію `nr` і підсумковий рядок `totalRow`. Звіти можна ставити в розклад (`report-schedules`, `reportType` = тип каталогу). `GET /analytics/abnormal?groupBy=payer` — статистика патологічних результатів за контрагентом (платником) направлення; ключ «Без контрагента (пацієнти)» — направлення без платника.

### Друковані форми з єдиною шапкою (FR-PRN-005)

`GET /qc/lockouts/{id}/protocol`, `GET /logistics/manifests/{id}/print`, акт утилізації біобанку та бланк мікробіології використовують `PrintedForms.Header` (атрибут `data-form-header="lab"`).
## 13. Реєстрація, преаналітика, простій, офлайн-пункт, штативи (хвиля prean, R2)

Усі шляхи — під `/api/v1/lab/`. Нові таблиці (міграція `W_prean`, усі з `tenant_id` і RLS): `lab_collection_point_profile`, `lab_order_consent`, `lab_order_referral`, `lab_courier_scan`, `lab_reserve_barcode_range`, `lab_downtime_incident`, `lab_manipulation`, `lab_order_manipulation`, `lab_work_rack`, `lab_work_rack_position`, `lab_offline_sync`. Нові колонки: `lab_biomaterial_type` (collection_site, min_volume_ml, patient_preparation), `lab_tube_type` (manufacturer, catalog_number, min_volume_ml, pediatric_alternative_id, photo_url), `lab_order_sample` (collection_point_id, patient_id_method, is_cold_chain_violated, thaw_cycles, is_reserve_barcode), `lab_order` (is_backdated, backdated_reason), `lab_order_test` (planned_ready_at), `lab_test_definition` (execution_weekdays, turnaround_hours), `lab_courier_checkpoint` (latitude, longitude), `lab_settings` (require_two_patient_identifiers, duplicate_order_window_hours, require_transfer_consent).

### 13.1. Пункти забору, ідентифікація, дозамовлення, дублікати (FR-PRE-001…003, FR-GAP-002/054/055, FR-REG-004/010/033)

| Метод і шлях | Призначення |
|---|---|
| `POST collection-points {code, name, phone?, …профіль}` (створює підрозділ типу `COLLECTION_POINT` через довідник підрозділів + профіль; `CollectionPointEdit`), `PUT collection-points/{id}/active {isActive}` (вимкнення блокується, якщо з пункту є відкриті маніфести — 409 `POINT_HAS_OPEN_MANIFESTS`) |
| `GET collection-points`, `GET/PUT collection-points/{id}` | профіль пункту: адреса, графік, медсестра, маршрут кур'єра, типовий набір тари (право `CollectionPointEdit`) |
| `POST samples/{barcode}/collect` | чек-лист `{idMethod: NAME_DOB\|NAME_DOCUMENT, birthDate, documentType, documentNumber}`; невідповідність дати народження — 409 `PATIENT_ID_MISMATCH`; `collectionPointId` |
| `POST orders/duplicate-check` | `{patientId, testIds, profileIds, windowHours}` → список дублікатів (`testCode`, `orderNumber`); при створенні замовлення — `duplicateWarnings` (не блокує) |
| `POST orders/{id}/tests` | дозамовлення: перевірка стабільності біоматеріалу й залишку об'єму, `warnings`, аудит `ADD_ON` |
| `GET dictionaries/order-matrix?patientId=` | матриця призначень із `patientContext` (останні замовлення й коди) |
| `GET orders?cito=true` | фільтр CITO; SLA CITO = 45 хв (`slaMinutes` у `/analytics/tat`) |

`SampleDto.sampleWarnings` — порушення холодового ланцюга, гемоліз, ліпемія, жовтяниця, згусток, малий об'єм, кількість циклів дефростації.

### 13.2. Згоди, групове е-направлення (FR-REF-003/005)

`GET/POST orders/{id}/consents`, `POST orders/{id}/consents/{cid}/revoke` (право `OrderConsentManage`); `recipientKind` = CLINIC \| INSURER \| EXTERNAL_LAB. Без чинної згоди (за налаштуванням `requireTransferConsent`) передача блокується кодом 409 `CONSENT_REQUIRED` (портал клініки, зовнішня лабораторія, рахунок страховій). `POST orders` приймає `additionalEhealthReferralNumbers`; `GET orders/{id}/referral-group` — склад групи.

### 13.3. PWA кур'єра (FR-GAP-071)

`POST courier/scans {deviceId, events:[{clientEventId, code, action: PICKUP\|STOP\|ARRIVAL, latitude, longitude, temperature, scannedAt}]}` → `{accepted, duplicates, rejected, results[]}`. Подія ідемпотентна за `clientEventId`; відхилена подія теж записується. `GET courier/scans`. Код — номер маніфесту, штрихкод контейнера або пробірки. Право `CourierSync`.

### 13.4. Біобанк і мікробіологія (FR-BIO-004/005, FR-SMP-027)

`GET biobank/cells/{id}/passport`; у `GET biobank/racks/{id}/cells` кожна комірка має `color` (сірий порожня, чорний прострочена, помаранчевий < 30 діб, червоний сироватка, синій ЕДТА, зелений плазма, жовтий сеча). Видача (`retrieve`) збільшує `thawCycles`. У DTO мікробіології — `primarySampleId`/`primaryBarcode`, у ізолята — `cultureId`.

### 13.5. Простій (FR-TL-022…024) і офлайн-пункт (FR-TND-006)

| Метод і шлях | Призначення |
|---|---|
| `GET downtime`, `GET downtime/forms/{referral\|registration-journal\|results-journal}` | СОП із реєстру й порожні паперові форми (HTML) |
| `GET/POST downtime/reserve-ranges`, `POST .../{id}/close`, `GET .../{id}/labels` | резервні діапазони штрихкодів пункту (право `ReserveBarcodeIssue`), наклейки Code128 |
| `POST orders` з `backdated: {collectedAt, reserveBarcodes[], reason}` | реєстрація заднім числом (право `DowntimeBackdatedEntry`); `isBackdated=true`; повторний штрихкод — 409 `BARCODE_IN_USE` |
| `GET/POST downtime/incidents`, `PUT .../{id}`, `GET .../{id}/reconciliation`, `POST .../{id}/reconcile` | екран «Після простою»; звірка створює CAPA (джерело «ІТ») |
| `POST downtime/offline-sync {deviceId, items:[{clientId, order}]}` | пакет офлайн-реєстрацій. Відповідь `{accepted, duplicates, conflicts, rejected, results[{clientId, result: OK\|DUPLICATE\|CONFLICT\|REJECTED, conflictCode, orderId}]}`; ідемпотентно за `clientId` |
| `GET downtime/offline-sync?status=&unresolvedOnly=`, `GET .../{id}`, `GET .../summary` | журнал синхронізації й екран звірки |
| `POST downtime/offline-sync/{id}/resolve {action: RETRY\|DISMISS, order, note}` | повтор виправленої реєстрації або закриття конфлікту з поясненням (право `OfflineSyncManage`) |

Типи конфліктів `conflictCode`: `REFERRAL_USED`, `BARCODE_IN_USE`, `PATIENT_ID_MISMATCH`, `OTHER`.

### 13.6. Планова дата готовності, маніпуляції, повідомлення про відбракування, штативи (FR-TND-022…025)

- `OrderTestDto.plannedReadyAt` — планова дата готовності кожної послуги. CITO — реєстрація + 45 хв; інакше перший дозволений день виконання (`execution_weekdays`, виробничий календар) плюс `ceil(turnaround_hours / 24) − 1` діб, 17:00 за Києвом; для send-out додається строк зовнішньої лабораторії. Перераховується при повторному виконанні (`rerun`) і зміні маршруту (send-out).
- `GET/POST manipulations`, `PUT manipulations/{id}` (право `ManipulationEdit`): `{code, name, biomaterialTypeId, tubeTypeId, price, serviceCode, isActive}`. Під час реєстрації для кожної проби обирається найточніша маніпуляція (біоматеріал + тара); одна на замовлення. `OrderDto.manipulations` — для листа забору; рядки «Маніпуляція: …» у нарахуваннях рахунку.
- `POST samples/{barcode}/reject`: відповідь містить `notified` — кількість створених повідомлень `SAMPLE_REJECTED`/`RECOLLECTION_REQUIRED` (пацієнт SMS/e-mail/Viber, лікар-направник). Для конфіденційних і анонімних замовлень повідомлення не створюються.
- Робочі штативи: `GET/POST work-racks`, `PUT work-racks/{id}`, `GET work-racks/{id}`, `GET work-racks/{id}/map` (HTML), `GET work-racks/{id}/worklist` (проби за позиціями з дослідженнями, закріпленими за приладом штатива; `pendingTests`), `POST work-racks/{id}/place {barcode, position?}` (для штатива аналізатора відкриті дослідження проби, що їх прилад вміє за картою параметрів, закріплюються за ним — `assignedTests[]`, подія етапу ON_ANALYZER; для штатива аналізатора `analyzerId` обов'язковий і має існувати; без `position` — наступна вільна; 409 `RACK_POSITION_TAKEN`, `RACK_FULL`, `SAMPLE_ALREADY_IN_RACK`), `GET work-racks/lookup?rackId=&position=` або `?barcode=`, `POST work-racks/{id}/release?barcode=\|position=` (без параметрів — увесь штатив). Право `WorkRackManage`.

### 13.7. SignalR-табло черги (FR-QUE-006)

Хаб `/hubs/queue-board`; після кожної зміни талона сервер розсилає подію `boardChanged` (`{reason, roomId, at}`) групі організації; клієнт повертається до опитування 3 с, якщо з'єднання недоступне.

### 13.8. PWA, сповіщення клініці, довідник показників (FR-TND-006, FR-GAP-071, FR-REF-004, FR-TND-022)

- `GET /pwa-sw.js` — service worker (кеш оболонки застосунку; `/api/` і `/hubs/` не кешуються), `GET /pwa.webmanifest` — маніфест. Реєструються зі сторінок «Простій ЛІС» і «Сканування кур'єра».
- Критичний результат у замовленні з платником `kind=CLINIC`: у чергу сповіщень (`lab_patient_notification`, `recipient_type=CLINIC`, `recipient_employee_id` = id платника) ставляться e-mail і SMS за контактами платника; текст без значень результатів; ключ ідемпотентності `crit:{resultId}:clinic:{канал}`.
- `PUT dictionaries/tests/{id}`: `executionWeekdays` («1,3,5», 1 = пн), `turnaroundHours` (1–8760); помилка — 400 з полем.
## 13. Хвиля dict: знижки, ліміти, кошик, експорт/імпорт, користувацькі поля, політика зберігання (`/api/v1/lab`; 24.11.2026)

| Метод і шлях | Права | Призначення |
|---|---|---|
| `GET/POST/PUT/DELETE discounts[/{id}]` | DiscountManage | Довідник знижок (соціальні, акції, промокоди; строк і ліміт використань) |
| `POST/DELETE orders/{id}/discount` | OrderDiscountApply / OrderDiscountManual | Застосувати знижку (ручна — з причиною) або зняти; аудит `ORDER_DISCOUNT` |
| `GET payers/{id}/credit` | читання | Кредитний ліміт і заборгованість; створення замовлення понад ліміт у режимі блокування — 409 `CREDIT_LIMIT_EXCEEDED`, `PayerCreditOverride` дозволяє з причиною |
| `GET payers?kind=&managerId=&mine=` | читання | Список контрагентів із менеджером і `agentRewardPct` |
| `GET payers/{id}/statistics` | читання | Статистика контрагента: направлення, дослідження, суми, борг, TAT, відмови, агентська винагорода |
| `GET/POST/PUT/DELETE biobank/retention-policies[/{id}]` | RetentionPolicyManage | Політики зберігання: підрозділ/біоматеріал → доби, температура |
| `GET biobank/disposal-due?date=&sectionId=` | читання | Список «до утилізації» |
| `POST/GET biobank/disposal-acts[/{id}[/html]]` | SampleDisposalAct | Акт утилізації (`АУ-yymm-#####`), списання комірок, друк; `commissionEmployeeIds[]` при створенні, поля `status` (COMPOSED \| SIGNED), `commission[{employeeId, name, role, signedAt}]`, `signedAt` |
| `PUT biobank/disposal-acts/{id}/commission {employeeIds}` · `POST biobank/disposal-acts/{id}/sign` | SampleDisposalAct | Комісія (щонайменше 2 особи, до підписання) і підпис члена комісії; усі підписали → SIGNED |
| `POST biobank/cells/place-batch {rackId, barcodes[≤200]}` | BiobankPlace | Масове розміщення сканером: кожна проба — у наступну вільну комірку за рядками; результат `{total, placed, failed, results[{barcode, ok, coordinate?, message?}]}` |
| `GET performer-acts/{performerId}[/html]; GET partner-settlements` | читання | Акт виконавця й взаєморозрахунки з партнерами |
| `GET finance/reports/margin?includeReagents=` | читання | Маржа з собівартістю реагентів |
| `GET admin/recycle-bin[/kinds]; POST admin/recycle-bin/{entity}/{id}/restore; DELETE admin/recycle-bin/{entity}/{id}` | RecycleBinManage / RecycleBinPurge | Кошик, відновлення (аудит `RESTORE`), остаточне видалення (`PURGE`) |
| `POST export/table; GET orders/export; GET dictionaries/{name}/export?format=xlsx` | читання | Експорт у XLSX/CSV |
| `POST import/preview; POST import/run?entity=&dryRun=` | DataImportWizard | Майстер імпорту: `entity` = `dictionary:<name>`, `payers`, `orders`, `results` |
| `GET settings/numerators/overview|preview; GET/PUT settings/status-colors; GET settings/form-defaults` | LabSettingsUpdate | Нумератори, кольори статусів, значення за замовчуванням |
| `custom-dictionaries[/{id}[/items[/{itemId}]]]; custom-fields[/{id}]` | CustomFieldsManage | Користувацькі довідники й поля |
| `GET/PUT custom-fields/{entity}/{entityId}/values; GET custom-fields/{entity}/search|summary` | CustomFieldValueEdit | Значення полів, фільтр і групування |
| `POST interventions/sync` | адмін | Синхронізація інтервенцій з каталогу послуг МІС |
| `GET portal/{patientId}/trend/{testCode}/view` | портал | Тренд для графіка: точки, референс, межі |
## 13. Інфраструктура: моніторинг, резервні копії, майстер першого запуску, філії (хвиля infra, 24.11.2026)

Нові права (лише LAB_ADMIN): `lab.monitoring_read`, `lab.monitoring_manage`, `lab.patient_data_export`, `lab.first_run_setup`.

### 13.1. Моніторинг `/monitoring/*` (FR-GAP-074) і метрики

| Метод | Шлях | Опис |
|---|---|---|
| GET | `/monitoring/status` | `{gateway{…, connectors[], analyzers[]}, backup{configured, lastBackupAt, lastBackupFile, lastBackupSizeBytes, lastVerifyAt, lastVerifyOk, lastVerifyError, verifiedTables, verifiedRows, backupAgeHours, level(OK/PROBLEM/NOT_CONFIGURED), message}, openAlerts[{kind,count}], thresholds, metricsEnabled}` (право `monitoring_read`) |
| GET | `/monitoring/alerts?open=` | сповіщення адміністратору: `{id, kind, kindLabel, severity(WARNING/CRITICAL), objectId, objectName, message, value, raisedAt, lastSeenAt, resolvedAt, isOpen, acknowledgedAt, acknowledgedById, notifyStatus(SENT/FAILED/NOT_CONFIGURED), notifiedAt, notifyError}` |
| POST | `/monitoring/alerts/{id}/ack` | позначити побаченим (право `monitoring_manage`); закривається сповіщення лише коли зникає умова |
| POST | `/monitoring/check` | перевірити умови зараз → `{raised, resolved, open, checkedAt}` |
| GET | `/metrics` (поза `/api`) | Prometheus text 0.0.4; `Authorization: Bearer <Monitoring:MetricsToken>` або `?token=`; без налаштованого токена — 404, хибний — 401 |

Види сповіщень: `CONNECTOR_OFFLINE`, `BUFFER_OVERFLOW` (поріг `Monitoring:BufferThreshold`, 100), `ANALYZER_STOPPED` (`AnalyzerStoppedMinutes`, 15), `BACKUP_STALE` (`BackupMaxAgeHours`, 26), `BACKUP_VERIFY_FAILED` (`VerifyMaxAgeDays`, 8). Лист — на `Monitoring:AlertEmails` або e-mail з реквізитів; фонова перевірка раз на `CheckIntervalSec` (60) по всіх організаціях. Стан резервних копій читається з `Monitoring:BackupStatusDir` (`backup_last.json`, `verify_last.json`, які пишуть `tools/deploy/pg-backup.sh` і `pg-backup-verify.sh`).

Метрики (мітка `tenant` у метрик організації): `medlink_lis_up`, `medlink_lis_uptime_seconds`, `medlink_lis_process_working_set_bytes`, `medlink_lis_http_requests_total{method,status}`, `medlink_lis_http_request_duration_seconds_sum/_count`, `medlink_lis_db_up`, `medlink_lis_backup_last_success_timestamp_seconds`, `medlink_lis_backup_age_hours`, `medlink_lis_backup_verify_ok`, `medlink_lis_analyzers_active`, `medlink_lis_analyzers_online`, `medlink_lis_analyzer_online{analyzer_id,analyzer}`, `medlink_lis_connector_online{connector_id,connector,status}`, `medlink_lis_connector_heartbeat_age_seconds`, `medlink_lis_connector_buffered_items`, `medlink_lis_monitoring_alerts_open`.

### 13.2. Майстер першого запуску `/setup/first-run` (FR-ADM-007, FR-TEN-004)

| Метод | Шлях | Опис |
|---|---|---|
| GET | `/setup/first-run` | `{isFirstRun, isEmpty, completed, total, steps[{code(requisites/dictionaries/first-order), title, hint, done, route}], counts{biomaterials,sections,tests,profiles,orders}}` (право `first_run_setup`) |
| POST | `/setup/first-run/dictionaries` | копіює системний шаблон довідників у поточну організацію лише в порожні групи → `{copied{…}, skipped[], status}`; ключі нові (цілі — з послідовності `lab_dictionary_int_id_seq`, GUID — нові); повторний виклик безпечний |

### 13.3. Вивантаження даних пацієнта (FR-GAP-073)

`GET /patients/{id}/export` (право `patient_data_export`) → `{exportedAt, format: "medlink-lis-patient-export/1", patient, identifiers, consents, orders, samples, orderTests, results, resultHistory, notifications, insurances, counts}`; заголовок `Content-Disposition: attachment`; запис аудиту `PATIENT_EXPORT`; чужої організації пацієнт → 404.

### 13.4. Зведення по філіях (FR-GAP-075)

`GET /analytics/branches?from=&to=` (право `ReportsRead`) → `{from, to, rows[{divisionId, name, code, orders, tests, resulted, released, cito, revenue}], totals}`; філії — відділення (`tn_division`) поточної організації, без замовлень — з нулями.

### 13.5. Інші зміни контракту

- `POST/PUT /dictionaries/tests`: `labSectionId` обов'язковий (400 з полем `labSectionId`; при редагуванні очистити не можна) — FR-SEC-002.
- Коннектор: перед ACK приладу повідомлення пишеться в `inbound_journal` буфера; `measuredAt` у пакетах — завжди UTC (`…Z`) — FR-CON-001, FR-CON-006.
## 13. Платформа: обслуговування БД, оновлення, облік, підтримка, десктопний клієнт (потік tndplat; FR-TND-002, 005, 021, 036, 038)

Усі маршрути — під `/api/v1/lab`; помилки у форматі розд. 3. Автентифікація як в інших розділах, крім `desktop-client` (анонімний).

### 13.1. Обслуговування БД `/system/db/*` (право `lab.db_maintenance_manage`, LAB_ADMIN)

| Метод і шлях | Призначення |
|---|---|
| `GET /system/db/overview` | остання копія, розклад (`scheduleHours`, `retention`), кількість рядків аудиту й архіву, чи доступний VACUUM (`vacuumAvailable`) |
| `GET /system/db/backups` | `{items:[{id, createdAt, kind: MANUAL\|SCHEDULED\|PRE_UPDATE, fileName, sizeBytes, tableCount, rowCount, sha256, status: OK\|FAILED, error, verifyStatus, verifyMessage, verifiedAt, note}]}` |
| `POST /system/db/backups` | тіло `{note?}`; створює zip (`manifest.json` + CSV по таблицях організації); 200 із записом копії |
| `GET /system/db/backups/{id}/download` | файл копії |
| `POST /system/db/backups/{id}/verify` | перевірка суми й відновлення в тимчасові таблиці: `{ok, tables, rows, problems[]}`; бойові дані не змінюються |
| `DELETE /system/db/backups/{id}` | 204; видаляє файл і запис |
| `POST /system/db/integrity` | `{ok, checkedForeignKeys, checkedAt, issues:[{severity, message}]}`: недійсні індекси, неперевірені обмеження, рядки без батьківського запису, відсутні файли копій |
| `GET /system/db/table-sizes` | `{databaseBytes, schemaBytes, items:[{table, totalBytes, dataBytes, estimatedRows}]}` |
| `POST /system/db/vacuum` | тіло `{mode: ANALYZE\|VACUUM_ANALYZE}`; 400 при іншому режимі; `{tables, seconds, mode}` |
| `POST /system/db/archive` | тіло `{years}` (1…50); переносить записи аудиту старші за N років у `lab_audit_log_archive`: `{moved, archiveTotal}` |

### 13.2. Версія й оновлення (право `lab.system_update_manage`, LAB_ADMIN)

| Метод і шлях | Призначення |
|---|---|
| `GET /system/version` | `{version, buildDate, dotnet, database, appliedMigrations, pendingMigrations[], changes:[{version,date,items[]}], pendingUpdate, feedConfigured, packageDir}` |
| `POST /system/updates/check` | шукає пакети в каталозі й (за `Lab:Updates:FeedUrl`) на сервері оновлень: `{available:[{version, name, source: LOCAL\|FEED, releaseDate, minVersion, changes[], sha256, downloaded}], feedError}`; пише запис CHECK |
| `POST /system/updates/install` | тіло `{packageName}` або `{version}` (з сервера оновлень; завантаження з перевіркою SHA-256, 409 при розбіжності); створює копію `PRE_UPDATE`, готує `pending/apply.json`; застосовує скрипт `apply-update` на сервері |
| `POST /system/updates/cancel` | скасовує підготовлене оновлення |
| `GET /system/updates?kind=&page=&pageSize=` | журнал: `CHECK`, `STAGED`, `APPLIED`, `FAILED`; для `APPLIED` — `migrations` і `dataPreserved` (порівняння кількості шаблонів, тестів, приладів, замовлень до й після) |

### 13.3. Ліцензування й облік (`GET /system/licensing`, лише адміністратор)

`{policy, warnings[], usage:{concurrentNow, sessionWindowMinutes, peakToday, peak30Days, registeredUsers, activeAnalyzers, connectors}, contract:{maxUsers, maxConnections, maxAnalyzers, holder, validTo, technicalLimits:false}, daily:[{day, peakConcurrent, distinctUsers, requests}]}`. Сеанс визначається заголовком `X-Session-Id` (веб-клієнт ставить його сам), інакше співробітником. Договірні значення (`Lab:License:*`) лише інформують; запити ніколи не відхиляються.

### 13.4. Звернення до підтримки `/support/*` (читання й створення — будь-який співробітник; зміна стану — право `lab.support_manage`)

| Метод і шлях | Призначення |
|---|---|
| `GET /support/info` | регламент (`plannedWorkdays: 5`, `urgentHours: 2`), канали з `Lab:Support:*`, версія ЛІС |
| `POST /support/requests` | тіло `{subject (3–300), description (10–4000), severity: PLANNED\|URGENT, phone?, contactEmail?, browser?, recentErrors?, page?}`; 201; номер `SUP-{yy}-{00000}`, `responseDueAt` (2 год або 5 робочих днів), лист на `Lab:Support:Email`; `deliveryStatus`: `SENT`, `FAILED` (звернення збережено), `NOT_CONFIGURED` |
| `GET /support/requests?status=` | автор бачить свої, адміністратор — усі |
| `GET /support/requests/{id}` | картка (чуже — 404 для не-адміністратора) |
| `PUT /support/requests/{id}/status` | тіло `{status: NEW\|IN_PROGRESS\|RESOLVED\|CLOSED, note?}` |

### 13.5. Десктопний клієнт `/desktop-client/*` (анонімно)

`GET /desktop-client/manifest` — `{version, file, sha256, url, releaseDate, notes, sizeBytes}` за `client.json` у каталозі `{PackageDir}/desktop/` (404, якщо оновлення клієнта на сервері немає; сума обчислюється, якщо її не вказано); `GET /desktop-client/download/{file}` — інсталятор (400 для небезпечного імені, 404 якщо файла немає). Оболонка перевіряє маніфест при запуску й пропонує оновлення.

### 13.6. Міграція й права

Міграція `W_tndplat`: `lab_db_backup`, `lab_audit_log_archive`, `lab_system_update`, `lab_support_request`, `lab_usage_daily` (усі з `tenant_id`, RLS). Права: `DbMaintenanceManage`, `SystemUpdateManage`, `SupportManage`.
## 13. Коннектор: драйвер БД, сканер, початок аналітики, оновлення (потік tndconn; FR-TND-032…035)

**Налаштування аналізатора** (`POST/PUT /analyzers`, відповідь `GET /analyzers/{id}`, `GET /connector/config`): `connectionMode` тепер `TCP | COM | FILE | DB`.
- `dbPoll` (режим `DB`): `{provider: odbc|sqlite|npgsql, connectionString, pollSec ≥ 2, resultsQuery, columns{}, markReadSql?, tasksInsertSql?, batchSize}`. Валідація: рядок підключення й запит обов'язкові. У відповідях для UI пароль (`Pwd=`/`Password=`) маскується як `***`; при збереженні маска замінюється збереженим паролем. Коннектор отримує рядок повністю.
- `scanner` (будь-який режим): `{mode: COM|HID, comPort?, baudRate, firstPosition, maxPositions 1–500, sampleIdFormat}`.
- Зберігається в `lab_analyzer.driver_config_json`.

**Нове в API коннектора:**

| Метод | Шлях | Тіло | Відповідь |
|---|---|---|---|
| POST | `/connector/orders/dispatched` | `{analyzerId, dispatchedAt, barcodes[]}` | `{marked, at}`: тестам проб, що очікують на цьому приладі, ставиться `analysisStartedAt` (джерело `DISPATCH`; для RERUN перезаписується). Чужий аналізатор — 403 |
| GET | `/connector/qc/materials?analyzerId=` | — | `AnalyzerQcMaterialDto[] {lot, level, name, expiryDate?, targets:[{analyzerCode, testCode, mean, sd, unit?}]}` — активні непрострочені контрольні матеріали приладу; ціль у одиницях приладу за картою параметрів (`mean = (targetMean − offset) / factor`, `sd = |targetSd / factor|`), показники без рядка карти й матеріали без цілей пропускаються. Без `analyzerId` — 400; прилад іншої інсталяції — 401; невідомий — 404. Емулятор стенду (`--qc-lots lis`) запускає контроль саме цими лотами (ПР-10) |
| GET | `/connector/update/latest` | — | `ConnectorUpdateManifestDto {version, fileName, sha256, signature, sizeBytes, notes, publishedAt}` або 204 (канал порожній) |
| GET | `/connector/update/package/{version}/{fileName}` | — | zip пакета (ім'я лише з каналу) |

- `AnalyzerResultItemDto.startedAt` — час початку аналітичного процесу з повідомлення приладу (джерело `INSTRUMENT`, пріоритет над `DISPATCH`).
- `ConnectorHeartbeatRequest.updateStatus` (`OK | ROLLED_BACK | REJECTED | INSTALLED …: опис`); `ConnectorHeartbeatResponse.latestVersion`, `updateAvailable`; нова команда сервера `UPDATE` (`POST /connectors/{id}/commands {type:"UPDATE"}`) — негайна перевірка каналу.
- `GET /connectors`, `GET /connectors/{id}`: додано `latestVersion`, `updateAvailable`, `updateStatus`, `updateStatusAt`.
- Тест/замовлення (`GET /orders/{id}`, `GET /results/{orderTestId}`, робочий список): `analysisStartedAt`, `analysisStartSource` (`INSTRUMENT | DISPATCH`).
- `GET /analytics/tat`: додатково `analytics {stage:"started→resulted", n, medianMin, p90Min}`; `stages`/`waterfall` без змін (5 етапів).

**Канал оновлень сервера:** конфігурація `Lab:ConnectorUpdateDir`; структура `<dir>/<версія>/manifest.json` + `<dir>/<версія>/<файл>.zip`. Підпис: RSA-SHA256 (PKCS#1 v1.5) над UTF-8 рядком `версія|sha256`; відкритий ключ — у налаштуваннях коннектора (`Update:PublicKeyPem` або `Update:PublicKeyFile`), додатково `Update:AutoUpdate`, `Update:CheckMinutes`, `Update:ConfirmTimeoutSec`.

**Програми для підключення приладів (потік R4, 02.12.2026).** Права — `ConnectorCreate` (`gateways.manage`).

| Метод | Шлях | Відповідь |
|---|---|---|
| GET | `/connector-installers` | `ConnectorInstallerDto[] {id, title, platform: Windows\|Linux, kind: exe\|zip\|deb\|tar.gz, version, fileName, sha256, sizeBytes, notes, publishedAt}`; порожній масив, якщо `Lab:InstallerDir` не задано |
| GET | `/connector-installers/{id}/download` | файл інсталятора (`application/octet-stream`); 404 — немає запису або файла |

Каталог `Lab:InstallerDir`: `catalog.json` (масив записів як вище; `sizeBytes` береться з файла, порожній `sha256` обчислюється) + файли пакетів у тому ж каталозі (ім'я файла без шляху). Записи без файла ігноруються. Скрипти: `tools/deploy/make-installer-catalog.ps1`, `tools/deploy/upload-connector-installers.sh`.

**CLI коннектора:** `gen-update-key --out DIR`, `sign-package --zip F --version X.Y.Z --key private.pem --out DIR`, `apply-update` (службова), `rollback-update`; для сканера — сторінка `http://localhost:5088/scan`, `POST /api/scan?analyzer=&barcode=`, `POST /api/scan/reset?analyzer=`, `GET /api/scan/rack?analyzer=`.
## 13. Права за групами й диспетчерський пост (потік tndrights; FR-TND-014, FR-TND-015; 24.11.2026)

Префікс `/api/v1/lab`. Таблиці `lab_employee_role`, `lab_access_rule`, `lab_dispatch_panel`, `lab_dispatch_settings` (міграція `W_tndrights`, RLS за організацією).

### 13.1. Права доступу `/access/*` (ТЗ 29.3.3)

| Метод і шлях | Право | Призначення |
|---|---|---|
| `GET /access/me` | будь-який співробітник | `roles` (основна й додаткові), `allowedSectionIds` (порожньо — усі), `hiddenReports`, `dictionaries`, `groups` (`{<код групи>: {read, write}}` лише для груп із правилами) |
| `GET /access/employees` | `AccessRulesManage` | співробітники: `labRole`, `extraRoles`, `sectionIds` |
| `PUT /access/employees/{employeeId}` | `AccessRulesManage` | тіло `{extraRoles?: string[], sectionIds?: string[]}`; повна заміна переданого; основна роль у додаткових не зберігається; видати роль LAB_ADMIN не можна; аудит `EMPLOYEE_ROLES`, `EMPLOYEE_SECTIONS` |
| `GET /access/rules` | `AccessRulesManage` | `{rules, catalog: {roles, sections, reports, dictionaries, groups: [{code, title}]}}` |
| `PUT /access/rules` | `AccessRulesManage` | тіло `{resourceType: SECTION, REPORT, DICTIONARY або GROUP, resourceCode, rules: [{subjectType: ROLE або EMPLOYEE, subjectId, canRead, canCreate, canUpdate, canDelete}]}`; повна заміна правил ресурсу, порожній список знімає обмеження; аудит `ACCESS_RULES` |

Семантика: для підрозділів — білий список за суб'єктом, правила співробітника сильніші за правила ролі, без правил доступні всі, LAB_ADMIN не обмежується; для звітів і довідників — білий список ролей, без правил діє звичайна політика.

**Групи функцій (`resourceType = GROUP`, FR-TND-014, 24.11.2026).** `resourceCode` — код групи з `catalog.groups`: `batches` (`/worklist/batches*`), `microbiology` (`/microbiology/*`), `pathology` (`/pathology/*`, `/cytology/*`), `equipment` (`/equipment*`, `/calibrations*`), `qc` (ВКЯ, `/qc/*`), `eqa` (ЗОЯ, `/eqa/*`), `warehouse` (`/stock/*`, `/reagents/*`). Білий список ролей: є правила групи — маршрути групи доступні лише вказаним ролям (основна або додаткова); перегляд (GET/HEAD) вимагає будь-якого прапорця, зміна даних (POST/PUT/PATCH/DELETE) — `canCreate`, `canUpdate` або `canDelete`; інакше 403 з текстом «Група «…»: для вашої ролі не дозволено …». Без правил діє звичайна політика, LAB_ADMIN не обмежується. Перевірка — глобальний фільтр `RightsGroupFilter` за шаблоном маршруту, поверх прав операцій. Міграції БД не потрібні (використовується `lab_access_rule`). Порушення дає 403 з текстом причини. Підрозділ перевіряється для робочого столу, підсумку, роботи й маршрутів із `orderTestId`; звіт — для `reports/{type}`, каталогу й `reports/cumulative`; довідник — для `dictionaries/{name}` (список, картка, експорт, створення, зміна, видалення).

`GET /context/me` додатково повертає `labRoles` — усі ролі співробітника (основна й додаткові). Права операцій додаткових ролей додаються до прав профілю основної ролі й діють одразу.

Нові права: `AccessRulesManage` (`lab.access_rules_manage`), `DispatchConfigure` (`lab.dispatch_configure`) — LAB_ADMIN.

### 13.2. Диспетчерський пост `/dispatch/*` (ТЗ 29.3.3)

| Метод і шлях | Право | Призначення |
|---|---|---|
| `GET /dispatch/board` (право `DispatchRead`) | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, LAB_HEAD | `{generatedAt, refreshSeconds, summary: {openOrders, overdue, cito}, panels: [...]}` у порядку з налаштувань; вимкнені панелі не повертаються |
| `GET /dispatch/config` | персонал лабораторії | `{refreshSeconds, defaultSlaHours, citoSlaHours, panels: [{code, title, defaultTitle, isEnabled, displayOrder, warnMinutes, critMinutes, maxRows}]}` |
| `PUT /dispatch/config` | `DispatchConfigure` | часткова зміна; 400 при виході за межі: інтервал 10…60 с, SLA 1…720 год, CITO-SLA 1…72 год, пороги 0…10080 хв і критично не менше за увагу, рядків 1…200, невідомий код панелі; аудит `DISPATCH_CONFIG` |

Коди панелей: `STAGES`, `OVERDUE`, `CITO`, `ANALYZERS`, `SECTIONS`, `CRITICALS`, `QUEUE`. Кожна панель має `code`, `title`, `severity` (`ok`, `warn`, `crit`) і власні дані (`stages`, `items`). Строк виконання — час реєстрації плюс найменший `TurnaroundHours` профілів направлення (або типовий SLA); для CITO береться менше з профілю й CITO-SLA. Поріг «увага» панелі «Прострочені» — пільговий період після строку. Елемент панелі `CRITICALS` (`items[]`): `alertId, orderId, orderNumber, testCode, testName` (назва показника з довідника; екран показує її, код — лише в підказці), `flag, status, statusLabel, detectedAt, ageMinutes, doctorName, doctorNotifiedAt, escalatedAt, escalateAt, severity`.

## 13. Зовнішні інтеграції: міст eHealth, підпис КЕП через віджет, фіскалізація, пакет і десктоп (потік ext; хвиля 2, 24.11.2026)

Принцип: наша сторона реалізована повністю, зовнішня система — за інтерфейсом. Якщо інтеграцію не підключено, API повертає зрозумілий код і дія блокується; детерміновані тест-дублери існують лише в тестах.

### Міст до бібліотеки eHealth MedLink (FR-EHE-001)
- Порт `IEhealthLibrary` (проєкт бібліотеки підключається реєстрацією реалізації в DI); типова реалізація `NotConnectedEhealthLibrary` — кожен виклик дає 501 з кодом `Config` («бібліотеку eHealth не підключено»).
- `MedLinkEhealthGateway` (при `MedLink:Enabled`) делегує всі операції шлюзу через порт. Порядок перевірок: прапорець операції (`Disabled`) → «не підключено» (501). Кожен виклик записується в журнал обміну (`GET /ehealth/exchange-log`: метод `LIB`, адреса `medlink-library/<операція>`, статус, тривалість). Помилки, що не є `EhealthException`, стають `Transient` (повтор через outbox із наявним backoff).

### Підпис КЕП через віджет (FR-SGN-002/003/005/024/025)
Налаштування (секція `Signature`): `Provider` (`WIDGET`), `WidgetUrl`, `WidgetOrigins[]`, `RequireForRelease`. Origin віджета додається до CSP (`script/frame/connect-src`). Права: `lab.signature_sign` (ADMIN, DOCTOR, TECHNICIAN), `lab.signature_manage` (ADMIN, DOCTOR).

| Маршрут | Право | Опис |
|---|---|---|
| `GET /signatures/settings` | персонал | `{state: connected\|not-connected, provider: {code, label, connected, missing[]}, widgetUrl, widgetOrigins[], requireForRelease}` |
| `POST /signatures/prepare` | `SignatureSign` | `{subjectType: "ORDER", subjectId}` → `{contentBase64, contentSha256, preview, alreadySigned, activeSignatureId}`; замовлення має бути COMPLETED/RELEASED (інакше 409 `order-not-ready`) |
| `POST /signatures` | `SignatureSign` | `{subjectType, subjectId, signedData, widgetOrigin, signer?, widgetReceipt?, resign?, reason?}`; перевірки: origin (422 `widget-origin-not-allowed`), вміст/підпис (422 `signature-invalid`), чинність сертифіката, повторний підпис без `resign` (409 `already-signed`), `resign` без причини (400). Повертає запис із квитанцією (`receipt`: профіль, SHA-256 вмісту й підпису, origin, `widgetReceipt`) |
| `GET /signatures?subjectType&subjectId` | персонал | список підписів, новіші першими |
| `GET /signatures/{id}?includeData=true` | персонал | запис (опційно з підписаними даними) |
| `POST /signatures/{id}/verify` | `SignatureManage` | повторна перевірка; змінений вміст дає `verifyStatus = INVALID` |
| `POST /signatures/{id}/revoke` | `SignatureManage` | `{reason}`; статус REVOKED |

Стани запису: `ACTIVE`, `SUPERSEDED` (замінений при повторному підписанні), `REVOKED`. Коди: `signature-provider-not-configured` (віджет не налаштовано — підпис заблоковано), `signature-required` (видача без підпису при `RequireForRelease`, 409), `signature-stale` (вміст змінився після підпису, 409).
Протокол `postMessage` (UI «Підпис КЕП»): ЛІС → віджет `{type:'medlink.sign.request', contentBase64, contentSha256}`; віджет → ЛІС `{type:'medlink.sign.result', signedData, signer:{drfo,name,certSerial,validTo}, receipt?}` або `{type:'medlink.sign.error', message}`. Приймаються лише повідомлення від вікна віджета з origin зі списку `widgetOrigins`. Провайдер — інтерфейс `ISignatureProvider` (`Code`, `Label`, `Describe()`, `VerifyAsync`); типовий `BrowserWidgetSignatureProvider`.

### Фіскалізація (FR-BIL-003)
- `IFiscalProvider : IFiscalAdapter` (`Describe()` → підключено/чого бракує/чи підтримує офлайн-чергу). Реалізація пристрою — `IFiscalDeviceClient`; типова `NotConnectedFiscalDeviceClient` кидає `fiscal-provider-not-connected`. Адаптер `MANUAL` лишається.
- Каса має `offlineQueueEnabled`. Оплата при режимі фіскалізації ≠ NONE і непідключеному провайдері: 409 `fiscal-provider-not-connected` (оплата не проводиться). Якщо провайдер тимчасово недоступний: з офлайн-чергою чек лишається PENDING з `isOffline = true`, `attempts`, `nextAttemptAt`; без черги — 503 `fiscal-unavailable`.
- Нові маршрути: `POST /cash/fiscal-receipts/process-queue` (`{force?}` → `{processed, confirmed, failed, queued}`), `GET /cash/fiscal-journal?receiptId&limit` (кожна спроба: дія SALE/REFUND/RETRY, результат, помилка, тривалість). `POST /cash/fiscal-receipts/{id}/retry` дозволено для FAILED і PENDING+offline. Фоновий воркер `Lab:Fiscal:WorkerEnabled`; до 10 спроб, затримка 2^n хв (макс. 60).
- `GET /cash/fiscal-adapters` додатково повертає `connected`, `missing`, `supportsOfflineQueue`.

### Каса ЛІС: оплата, повернення, звіти зміни, точки розширення (2026-12-01)
- `POST /orders/{id}/payments` (`PaymentAdd`) додатково приймає `refundMethod` (`CASH`|`CARD`, для `method=REFUND`), `cashReceived` (лише `CASH`, ≥ `amount`; у відповіді `payments[].change`), `terminalAuthCode` (≤16), `terminalRrn` (≤32), `cardMask` (≤24, цифри/`*`/пробіли). Через касу (`registerId`) оплата `CARD` і повернення на картку потребують `terminalAuthCode`, якщо платіжний термінал не налаштовано (400 `terminalAuthCode`). Оплата закриває борг (`paidAmount`), збій ПРРО її не скасовує — чек лишається `FAILED`/`PENDING`.
- Коди 409: `TERMINAL_DECLINED`, `TERMINAL_TIMEOUT`, `TERMINAL_UNAVAILABLE` (оплата не проведена; касир може провести вручну з кодом авторизації).
- `GET /cash/payment-terminal` (`PaymentAdd`) → `{configured, caption}`. `GET /cash/adapters` → `[{code, caption, configured}]`; касу з неналаштованим реєстратором зберегти не можна.
- `GET /cash/shifts/{id}/report` (`CashRead`) — X-звіт відкритої / звіт закритої зміни: підсумки (`salesCash/Card/Transfer`, `refundsTotal`, `discountsTotal`, `netTotal`, `expectedCash` — без повернень на картку, `unfiscalized`) і `operations[]` (квитанція, час, спосіб, сума, замовлення, пацієнт, касир, код авторизації/RRN/маска, фіскальний стан і номер).
- Відкриття зміни на касі з фіскалізацією повертає також `fiscalShiftStatus`, `fiscalShiftError`; Z-звіт (`close`, `z-report`) — `fiscalShiftStatus`, `fiscalShiftReport` (номер Z у ПРРО), `fiscalShiftError`, `fiscalZReport`.
- Точки розширення (`Services/Cash/CashExtensionPoints.cs`, простір `MedLink.LIS.Api.Services.Cash`); HTTP-реалізації провайдерів — `Services/Cash/External/*`, реєстрація в DI як відповідний інтерфейс:
  - `IPaymentTerminal` (`Code`, `Caption`, `IsConfigured`, `InitiateAsync(PaymentTerminalRequest)`, `GetStatusAsync(transactionId)`, `RefundAsync(PaymentTerminalRefundRequest)`; статуси `APPROVED|DECLINED|PENDING|ERROR`). Обирається за `Lab:Cash:Pos:Provider` (`PaymentTerminalResolver`); поля `BaseUrl`, `MerchantId`, `TerminalId`, `ApiKey`, `Currency`, `TimeoutSeconds`, `StatusPollSeconds`, `MaxWaitSeconds`, `CallbackSecret`, `CallbackBaseUrl`, `Registers{кодКаси: terminalId}`. Реалізація `ACQUIRING` — POS-термінал платіжного провайдера (`PosTerminalClient`). Без провайдера — ручне підтвердження.
  - `IFiscalRegistrar` (`OpenShiftAsync`, `FiscalizeAsync` — продаж і повернення за `Kind`, `GetReceiptStatusAsync`, `CloseShiftAsync` — Z-звіт); обирається в картці каси (`adapterCode`), типовий `MANUAL`. Конфіг `Lab:Cash:Fiscal:*` (`Provider`, `BaseUrl`, `LicenseKey`, `CashierLogin`, `CashierPassword`, `CashierPinCode`, `TimeoutSeconds`, `PollAttempts`, `PollDelayMs`, `Registers{кодКаси: ключ ліцензії}`). Реалізація `CHECKBOX` — ПРРО за протоколом Checkbox (`PrroCheckboxClient`). Ідентифікатор зміни ПРРО — `lab_cash_shift.fiscal_shift_ref`, чека — `lab_fiscal_receipt.external_ref`.
- Міграція `0048_fxreg_cash_terminal`: `lab_payment.terminal_auth_code/terminal_rrn/card_mask/cash_received`, `lab_fiscal_receipt.external_ref`, `lab_cash_shift.fiscal_shift_ref`.
- `POST /intervention-map/auto` (`InterventionMapEdit`) — додає лабораторні послуги каталогу MedLink у словник інтервенцій і зіставляє неспівставлені з профілями (послуга каталогу профілю → код → назва) → `{addedInterventions, mapped, items, unmatched}`; виконується один раз під час ініціалізації організації.
- Реєстр пацієнтів (UI `/patients`) використовує наявні `GET/POST/PUT /patients`, `/patients/{id}/history`, `/patients/duplicates`, `/patients/{id}/duplicates`, `/patients/{id}/consents`, `merge-preview`/`merge`.

### Офлайн-пакет і десктоп (FR-TND-001/002)
- `GET /desktop-client/manifest` завжди обчислює SHA-256 інсталятора; якщо `client.json` декларує інший `sha256` — 422 `desktop-package-corrupted`.
- `tools/offline-package/verify-package.sh <каталог|архів>` перевіряє SHA-256 архіву, `manifest.json`, `SHA256SUMS` і відсутність сторонніх файлів; `build-offline-package.sh` включає `desktop/` і поля `components`, `integrity`.

### Прапорці рішень (FR-PKG-005, FR-TEN-007)
`GET /features/pending-decisions` (співробітник): `{packageReferralMode: {configured, effective, implemented}, patientPortalScope: {...}}`. Конфігурація `Features:PackageReferralMode` (OFF|PER_SERVICE|GROUP, типово OFF), `Features:PatientPortalScope` (ORG_ONLY|SHARED_PERSON, типово ORG_ONLY). Поведінка за замовчуванням не змінюється; див. `docs/EXT_PENDING_DECISIONS.md`.

## 14. Демонстраційні дані (Demo:SeedData, Demo:Extended; рішення власника від 25.11.2026)

Конфігураційні ключі (не API, але змінюють вміст відповідей списків):

| Ключ | Типово | Дія |
|---|---|---|
| `Demo:SeedData` (псевдонім `Lab:SeedDemoData`) | `false` | `true` — при старті створює демо-дані (замовлення, результати, ВКЯ, біобанк, направлення МІС, патоморфологія, цитологія) для сидової організації `Lab:TenantId`. У бойовій конфігурації лишається `false` |
| `Demo:Extended` | `true` (діє лише з `Demo:SeedData=true`) | розширений демо-сід усіх модулів меню (`DemoExtendedSeeder`); `false` — лише базовий набір |

Властивості: ідемпотентно (маркери `lab_seed_marker` з кодами `demo.ext.*`), лише в області сидової організації (RLS: інші організації демо не бачать), не змінює контракт ендпоінтів. Демо вмикає додаткові модулі `preanalytics`, `finance`, `queue`, `doctorPortal`, `clinicPortal` (`GET /settings/lab` → `modules`); без демо-режиму вони лишаються вимкненими. Ключі партнерських порталів у демо — хеші без відновлюваного значення (вхід за ними неможливий; для перевірки порталу видайте ключ `POST /partner-access`).
## 14. Локальний вхід, міграція TerraLab, парк приладів, боти підтримки (потік integ; хвиля 3, 25.11.2026)

### Локальні облікові записи (FR-TND-039; `docs/LOCAL_AUTH.md`)
Лише при `Auth:Mode=Local` (інакше всі маршрути `/auth/local/*` — 404). Публічні: `GET /auth/local/policy`, `POST /auth/local/login` `{login, password, tenantId?}` → `200 {status:"OK", access_token, token_type, expires_at, sub}` | `200 {status:"MUST_CHANGE_PASSWORD"}` | 401 | 403 | 423; `POST /auth/local/change-password` `{login, oldPassword, newPassword, tenantId?}`; `POST /auth/local/logout`; `POST /auth/local/bootstrap` `{token, tenantId?, employeeId?, fullName?, email?, phone?, login, password}` (токен `Auth:Local:BootstrapToken`, лише поки немає облікових записів) → `201 {status:"CREATED", accountId, login, employeeId, employeeCreated, labRole:"LAB_ADMIN"}`. Якщо в організації немає активного співробітника з роллю `LAB_ADMIN` (чистий сервер) — за `fullName` (прізвище й ім'я обов'язкові) створюються `cmn_person`, `org_employee` + `lab_employee_settings` (LAB_ADMIN), `id_membership`, `sys_user_profile` (лише профіль LAB_ADMIN) і обліковий запис (`employeeCreated=true`); якщо такий співробітник є — потрібен його `employeeId` (як раніше). Коди: 400 (немає ПІБ / `employeeId`, слабкий пароль, логін, кілька організацій без `tenantId`), 403 (токен не задано / невірний), 409 (облікові записи вже є), 429 `bootstrap-throttled` (після `MaxFailedAttempts` невірних токенів з адреси або 4× з усіх — на `LockoutMinutes`, навіть із правильним токеном). У режимі `Local` без `Demo:SeedData` тестові співробітники/пацієнти `org.json` не сідуються. `GET /auth/config` додатково повертає `mode`, `localEnabled`.
Адміністрування (`lab.local_users_manage`, LAB_ADMIN): `GET/POST /local-users`, `PUT /local-users/{id}`, `POST /local-users/{id}/reset-password` (повертає тимчасовий пароль один раз), `POST /local-users/{id}/revoke-sessions`. Токен `ll1_…` перестає діяти, щойно вимкнено обліковий запис або співробітника (`lab_employee_settings.is_active=false`, `record_state=4`).
Співробітники в режимі `Local`: наявні `POST/PUT /settings/users` (`/dictionaries/employees`; `EmployeeSave`, LAB_ADMIN) дозволені навіть за ввімкненого моста з МІС; у режимі `Oidc` з мостом — як і раніше 409 `MIS_OWNED`. Нових операцій і прав немає.

### Міграція з TerraLab (FR-TND-040; `docs/TERRALAB_MIGRATION.md`)
`GET /migration/terralab/catalog`; `POST /migration/terralab/runs` `{fileName?, content, kind?, dryRun}` (`lab.legacy_migration_manage`) → `{id, mode: DRY_RUN|APPLY, applied, totals:{<сутність>:{total,created,linked,skipped,errors}}, report:[{entity, sourceKey, action: CREATE|LINK|SKIP|ERROR, targetKey, reason}]}`; `GET /migration/terralab/reports`, `GET /migration/terralab/reports/{id}`. Лише адміністратор. Ідемпотентно (`lab_migration_map`), пробний прогін нічого не змінює.

### Парк приладів (FR-TND-042)
`GET /fleet/template`, `GET /fleet/profiles`, `GET /fleet/checks`, `GET /fleet/checks/{id}`, `GET /fleet/checks/{id}/report.csv`, `GET /fleet/passport?checkId&line` (HTML), `POST /fleet/checks` `{name?, fileName?, csv, save?}` (`lab.fleet_check_run`) → `201 {id, summary:{devices, profileFound, noProfile, needsUsbVcom}, items:[{line, name, status: PROFILE_FOUND|NO_PROFILE|NEEDS_USB_VCOM, profileCode, matchScore, recommendation, ...}]}`. CLI: `LabConnector fleet-check <файл.csv> [--json] [--out звіт.csv] [--strict] [--template]`.

### Боти підтримки (FR-TND-043; `docs/SUPPORT_BOTS.md`)
Публічний вебхук `POST /support-bots/{telegram|viber}/{tenantId}` (підпис месенджера; без нього/«не підключено» — 404). Адміністратору: `GET /support/bots` (стани каналів `CONNECTED|NOT_CONNECTED`, токени не віддаються), `POST /support/bots/{channel}/webhook` (`lab.support_manage`), `GET /support/requests/{id}/messages`, `POST /support/requests/{id}/reply` `{text, status?}` → `{deliveryStatus: SENT|FAILED|NOT_CONNECTED}`; 409, якщо звернення створено не через бот.


## 15. Ресурсна модель послуги і технологічна карта (потік W4_route; ТЗ розд. 40)

Права: перегляд — лабораторний персонал; `lab.service_resource_manage` (ADMIN, DOCTOR) — ставки й ресурси; `lab.route_manage` (ADMIN, DOCTOR) — карти; `lab.route_control` (ADMIN, DOCTOR, TECHNICIAN) — реакції, причини, закриття й ескалація порушень, запуск ескалації; `lab.route_analytics_export` (ADMIN, DOCTOR) — CSV журналу подій. Таблиці: `lab_resource_rate`, `lab_service_resource`, `lab_route_map`, `lab_route_step`, `lab_route_deviation` (усі з `tenant_id`, RLS).

### Ресурси послуги (FR-RES)
- `GET /service-resources?search&onlyConfigured` — показники з `resources`, `minutes`, `personnelCost`, `equipmentCost`, `resourceCost`.
- `GET /service-resources/rates?kind` / `PUT /service-resources/rates` `{kind: POSITION|EQUIPMENT|ROOM, code, name, hourlyRate, isActive, note}` / `DELETE /service-resources/rates/{id}`.
- `GET /service-resources/{testCode}` — картка: `resources[]`, `materials[]` (з норм витрат складу), `personnelPerTest`, `equipmentPerTest`, `roomPerTest`, `materialsPerTest`, `totalPerTest`, `missingRates[]`.
- `PUT /service-resources/{testCode}` — тіло: масив `{kind: PERSONNEL|EQUIPMENT|ROOM, stage: COLLECTION|PREPARATION|ANALYSIS|VERIFICATION|OTHER, resourceCode, analyzerId, competencyKind, competencyCode, minutes, positionsPerSeries, conditions}`; повна заміна набору.
- `GET /service-resources/{testCode}/competency-check?employeeId` — `checks[]` `{position, competencyKind, competencyCode, allowed, reason, eligible[]}`.
- Звіт `GET /stock/cost-report` доповнено полями `personnelPerTest`, `equipmentPerTest`, `roomPerTest`.

### Технологічні карти (FR-ROU)
- `GET /route-maps`, `GET /route-maps/options`, `GET /route-maps/{id}`, `POST /route-maps` (201), `PUT /route-maps/{id}`, `DELETE /route-maps/{id}`; тіло `{code, name, sectionCode, testCode, isDefault, isActive, escalationMinutes, note, steps[{stageCode, name, isRequired, divisionId, roleCode, competencyKind, competencyCode, analyzerId, altAnalyzerIds[], normMinutes, normWaitMinutes, toleranceMinutes, checklist[{text, required}], reactions[{trigger: HEMOLYSIS|ANALYZER_DOWN|CITO|OVERDUE, action: RECOLLECT|ALT_ANALYZER|SEND_OUT|PRIORITY|ESCALATE, altAnalyzerId, note}]}]}`.
- `GET /route-exec/samples/{barcode}` — маршрут проби: `steps[]` (норма, факт, `state` DONE|CURRENT|PENDING|SKIPPED, виконавець, прилад, прострочення), `suggestions[]`, `deviations[]`. `POST /route-exec/samples/{barcode}/reactions` `{stageCode, trigger, action, altAnalyzerId, note}` (201).
- Контроль: `GET /route-control/monitor?sectionCode&routeId`, `POST /route-control/run`, `GET /route-deviations?status=open|resolved&kind&from&to`, `PUT /route-deviations/{id}/reason` `{reason}`, `POST /route-deviations/{id}/resolve` `{note}`, `POST /route-deviations/{id}/escalate`.
- Аналіз: `GET /route-analytics/bottlenecks`, `/compare` (`from`, `to`, `routeId`, `sectionCode`), `/what-if?stageCode&capacityFactor|extraShiftHours&baseShiftHours`, `/events.csv` (UTF-8 з BOM; колонки `case_id,activity,timestamp,resource,instrument,route,section,order_number,is_cito,source,deviation`).
- Реєстрація стадії проби (`POST /samples/{barcode}/stage`) за наявності карти перевіряє порядок, прилад і допуск виконавця; причину відхилення можна передати в `data.deviationReason`.
- Фоновий процес ескалації — `Lab:RouteControlIntervalSeconds` (60 с).
## 16. Зайнятість ресурсів `/utilization/*` (FR-UTL-001…010)

Лише читання наявних даних (нових таблиць і міграцій немає): результати приладів і час аналізу (`lab_result`, `lab_order_test.analysis_started_at`), стадії проб (`lab_sample_stage_event`), журнал аудиту, простої, блокування за ВКЯ, події ТО/ремонту/калібрування й плани ТО, електронна черга, списання реагентів і норми витрат складу. Час групується за годинами доби за Києвом. Права: `UtilizationRead` (`lab.utilization_read`) — перегляд, `UtilizationExport` (`lab.utilization_export`) — експорт; обидва — LAB_ADMIN і LAB_DOCTOR. Політика контролера — лікар (адміністратор входить).

Спільні параметри запиту (усі необов'язкові): `from`, `to` (типово останні 14 діб; `to` без часу — весь день; максимум 92 доби, інакше 400), `dayStart`/`dayEnd` (робочі години доби, типово з `lab_settings.working_hours`, інакше 8–20), `capacity` (показників на годину приладу, 40), `minutesPerAction` (хвилин на одну дію персоналу, 2.5), `shiftHours` (8), `lowPct`/`highPct` (межі завантаження, 25/85; нижня < верхньої), `peakFactor` (пік = година зі значенням ≥ середнього за робочі години × коефіцієнт, 1.5), `dayFrom`/`eveningFrom`/`nightFrom` (початки змін, 7/15/23; різні), `windowDays` (вікно темпу реагентів, 28), `horizonDays` (горизонт прогнозу, 30), `analyzerId`, `kind` (для теплової карти). Параметр `format=json|csv|xlsx` (не `json` потребує `UtilizationExport`; ім'я файлу `utilization-<розділ>`), як у звітах.

| Метод | Маршрут | Відповідь |
|---|---|---|
| GET | `/utilization/equipment` | `{parameters, rows:[{id, code, name, serviceStatus, tests, testsPerWorkHour, activeHours, workHours, utilizationPct, level (LOW\|NORMAL\|HIGH), avgAnalysisMinutes, peakHour, peakHours[], quietHour, hourly[24], downtimeHours, lockoutHours, maintenanceHours, unavailableHours, availabilityPct, maintenanceInPeak, plansInPeak[]}], totals}` — простої, ТО й lockout об'єднуються як об'єднання інтервалів без подвійного обліку |
| GET | `/utilization/staff` | `{parameters, shifts:[{code DAY\|EVENING\|NIGHT, label, hours, actions, minutes, employees, employeeShifts, loadPct, level}], roles[], employees:[{id, name, role, roleLabel, actions, estimatedMinutes, activeDays, avgActionsPerActiveDay, loadPct, level, peakHour, hourly[24], shifts{}, kinds{}}], hourly[24], totals}` — дії: забір/прийом проб, стадії, введення й верифікація результатів, виклики черги, журнал обладнання, решта журналу аудиту; хвилини = дії × `minutesPerAction` |
| GET | `/utilization/collection-points` | `{parameters, points:[{id, name, collected, perWorkHour, peakHour, peakHours[], hourly[24], rejected, avgTransitMinutes}], queueByHour[], queueByService[], queueHourlyByService[], totals}` (талони, очікування середнє й p90, порушення SLA) |
| GET | `/utilization/forecast/reagents` | `{parameters, windowDays, horizonDays, lots:[{analyzerId, analyzerName, reagentName, testCode, lots, remaining, initial, minimum, belowMinimum, dailyRate, rateSource (LOTS\|RESULTS\|NONE), daysLeft, runOutDate, earliestExpiry, expiredUnits, wasteUnits, suggestedOrder, severity (CRITICAL\|WARNING\|OK)}], stockItems:[{itemId, code, name, unit, balance, dailyRate, daysLeft, suggestedOrder, severity}], totals}` — темп зі списань лотів за вікно, інакше за кількістю результатів × `UnitsPerTest`; симуляція FEFO для невикористаного до кінця терміну залишку; CRITICAL — запасу менш ніж на 7 діб, WARNING — менш ніж на горизонт |
| GET | `/utilization/recommendations` | `{parameters, items:[{code, severity (CRITICAL\|WARNING\|INFO), resourceType, resourceId, resourceName, title, detail, params{}}], totals}`, критичні першими |
| GET | `/utilization/heatmap?kind=equipment\|staff\|collection-points\|queue` | `{parameters, kind, unit (tests\|actions\|samples\|tickets), hours[24], rows:[{key, label, cells[24], total, peakHour}], columnTotals[24], max, days, workHours[], peakHours[]}`; інший `kind` → 400 |

Коди правил рекомендацій: `UTL-EQ-HIGH`, `UTL-EQ-IDLE`, `UTL-EQ-LOW`, `UTL-EQ-MAINT-PEAK` (ТО/калібрування/ремонт або плани ТО у пікові години), `UTL-EQ-LOCKOUT`, `UTL-EQ-DOWNTIME`, `UTL-SCHEDULE-MAINT` (найтихіша година для планового ТО), `UTL-STAFF-SHIFT-HIGH`, `UTL-STAFF-SHIFT-LOW`, `UTL-STAFF-PEAK`, `UTL-STAFF-EMP-HIGH`, `UTL-CP-PEAK`, `UTL-QUEUE-SLA`, `UTL-RGT-RUNOUT`, `UTL-RGT-WASTE`. Помилки валідації повертаються як 400 з повідомленням (`ApiMessages`).

SPA: екран «Зайнятість ресурсів» (`/laboratory/utilization`, меню «Аналітика», роль лікар/адміністратор) — вкладки «Обладнання», «Персонал», «Пункти забору й черга», «Реагенти», «Теплові карти», «Рекомендації». Демо-дані: `DemoUtilizationSeeder` (маркер `demo.utilization`, лише `Demo:Extended`).


---

<a id="fb-integration"></a>
## 17. Лінія `fb-integration` (28.11.2026): що з контракту реалізовано, нові ендпоїнти, міграції `0029`–`0041`

Цей розділ — нормативний для гілки `fb-integration` (репозиторій `LABA_FB_INT`, HEAD `f0f3410`); у разі розбіжності з розд. 0–16 чинний він. Розд. 0–16 описують лінію `claude/rb-wave-merge`. Усі зміни контракту — лише тут. Скріншоти — TODO.

### 17.1. Правила читання розд. 0–16

1. **Базовий шлях** — `/api/v1/lab` (`LisControllerBase`); винятки мають власний `[Route]`: `system/*`, `support/*`, `migration/terralab/*`, `fleet/*`, `api/support-bots/{channel}/{tenantId}` (поза `/lab`, без входу).
2. **Права.** Усюди, де розд. 0–16 пишуть `lab.snake_case`, у `fb-integration` діє ключ `PascalCase` з `ApplicationOperations` (`lab.db_maintenance_manage` → `DbMaintenanceManage`) і ролі Артема (12 ролей). Права вішаються атрибутом `[OperationRight(nameof(ApplicationOperations.X))]` на кожен ендпоїнт, що змінює дані; відповідь без права — 403. Перелік 87 нових прав і ролей — `ТЗ_ЛІС_MedLink_v4.md`, п. 42.5.
3. **Ізоляція.** Усі нові таблиці — тенантні (`tenant_id`, RLS за політикою `tenant_isolation`).
4. **Міграції.** EF Core Артема, нумерація `0001`–`0040`; `W_*`, `W2`–`W4` з розд. 12–16 у лінії не існують (таблиці перенесено в `0029`–`0040`).
5. **Вхід.** Лише сервер ідентифікації й вхід стенда; `/api/auth/*`, `Auth:Mode`, `LocalAuthController` відсутні.
6. **Цитологія** — справа ПГД (`pathology/cases`, група `cyto`); розділ «Цитологія `/cytology/*`» не діє.

### 17.2. Ендпоїнти пакетів 3.3–3.10 і етапу 4

Перелік виведено з коду контролерів (маршрут → `[OperationRight]`). Порожнє право — достатньо входу й профілю.

#### 3.3 Обладнання, склад

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `equipment` | — |
| GET | `equipment/{analyzerId}` | — |
| PUT | `equipment/{analyzerId}/passport` | EquipmentManage |
| POST | `equipment/{analyzerId}/documents` | EquipmentManage |
| GET | `equipment/documents/{id}` | — |
| DELETE | `equipment/documents/{id}` | EquipmentManage |
| POST | `equipment/{analyzerId}/status` | EquipmentManage |
| GET | `equipment/{analyzerId}/return-check` | — |
| GET | `equipment/{analyzerId}/qc-markers` | — |
| GET | `equipment/downtime-report` | — |
| GET | `equipment/events` | — |
| GET | `equipment/events/{id}` | — |
| POST | `equipment/events` | EquipmentEventCreate |
| PUT | `equipment/events/{id}` | EquipmentEventCreate |
| POST | `equipment/events/{id}/sign` | EquipmentEventCreate |
| DELETE | `equipment/events/{id}` | — |
| GET | `equipment/events/{id}/lookback` | — |
| POST | `equipment/lookback/{itemId}/review` | EquipmentEventCreate |
| GET | `equipment/maintenance-plans` | — |
| POST | `equipment/maintenance-plans` | EquipmentManage |
| PUT | `equipment/maintenance-plans/{id}` | EquipmentManage |
| DELETE | `equipment/maintenance-plans/{id}` | EquipmentManage |
| GET | `equipment/maintenance-status` | — |
| POST | `equipment/maintenance-plans/{id}/complete` | EquipmentEventCreate |
| GET | `results/{orderTestId}/attachments` | ResultsRead |
| GET | `results/{orderTestId}/traceability` | ResultsRead |
| POST | `connector/device-status` | — |
| POST | `connector/result-attachments` | — |
| GET | `stock/items` | — |
| POST | `stock/items` | StockManage |
| PUT | `stock/items/{id}` | StockManage |
| PUT | `stock/items/{id}/levels` | StockManage |
| GET | `stock/balances` | — |
| GET | `stock/movements` | — |
| POST | `stock/receipts` | StockMovement |
| POST | `stock/transfers` | StockMovement |
| POST | `stock/write-offs` | StockMovement |
| POST | `stock/auto-consume` | StockMovement |
| GET | `stock/inventories` | — |
| POST | `stock/inventories` | StockMovement |
| GET | `stock/inventories/{id}` | — |
| PUT | `stock/inventories/{id}/counts` | StockMovement |
| POST | `stock/inventories/{id}/post` | StockMovement |
| GET | `stock/alerts` | — |
| GET | `stock/purchase-requests` | — |
| GET | `stock/purchase-requests/{id}` | — |
| PUT | `stock/purchase-requests/{id}/lines` | StockManage |
| POST | `stock/purchase-requests/{id}/send` | StockManage |
| GET | `stock/purchase-requests/{id}/export` | — |
| GET | `stock/cost-norms` | — |
| PUT | `stock/cost-norms/{testCode}` | StockManage |
| GET | `stock/cost-report` | — |

#### 3.4 Звіти й документи

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `report-designer/datasets` | ReportsRead |
| GET | `report-designer/reports` | ReportsRead |
| GET | `report-designer/reports/{id}` | ReportsRead |
| POST | `report-designer/reports` | ReportDesigner |
| PUT | `report-designer/reports/{id}` | ReportDesigner |
| DELETE | `report-designer/reports/{id}` | ReportDesigner |
| GET | `report-designer/reports/{id}/run` | ReportsRead |
| POST | `report-designer/reports/{id}/run` | ReportsRead |
| GET | `label-templates/fields` | — |
| GET | `label-templates` | — |
| GET | `label-templates/{id}` | — |
| POST | `label-templates` | LabelTemplates |
| PUT | `label-templates/{id}` | LabelTemplates |
| DELETE | `label-templates/{id}` | LabelTemplates |
| GET | `label-templates/{id}/preview.pdf` | LabelTemplates |
| POST | `label-templates/preview.pdf` | LabelTemplates |
| POST | `label-templates/preview.code` | LabelTemplates |
| GET | `report-batch/candidates` | ReportBatchIssue |
| POST | `report-batch/print` | ReportBatchIssue |
| GET | `report-deliveries` | ReportBatchIssue |
| GET | `report-delivery-settings` | ReportDeliverySettings |
| POST | `report-delivery-settings` | ReportDeliverySettings |
| PUT | `report-delivery-settings/{id}` | ReportDeliverySettings |
| DELETE | `report-delivery-settings/{id}` | ReportDeliverySettings |
| POST | `report-deliveries/run` | ReportDeliverySettings |
| POST | `report-handover-acts` | ReportBatchIssue |
| GET | `report-handover-acts` | ReportBatchIssue |
| GET | `report-handover-acts/{id}/pdf` | ReportBatchIssue |
| GET | `orders/{id}/print-log` | — |
| GET | `report-schedules` | ReportSchedules |
| POST | `report-schedules` | ReportSchedules |
| PUT | `report-schedules/{id}` | ReportSchedules |
| DELETE | `report-schedules/{id}` | ReportSchedules |
| POST | `report-schedules/{id}/run` | ReportSchedules |
| GET | `report-schedules/{id}/preview` | ReportSchedules |
| GET | `documents` | ReportTemplatesRead |
| POST | `documents` | DocumentsEdit |
| GET | `documents/{id}/editor` | ReportTemplatesRead |
| PUT | `documents/{id}` | DocumentsEdit |
| GET | `documents/{id}/versions` | ReportTemplatesRead |
| POST | `documents/{id}/versions/{version:int}/restore` | DocumentsEdit |
| GET | `documents/{id}/file` | ReportTemplatesRead |
| DELETE | `documents/{id}` | DocumentsEdit |
| GET | `patients/{id}/export` | PatientDataExport |
| GET | `report-templates` | ReportTemplatesRead |
| GET | `report-templates/{id}` | ReportTemplatesRead |
| GET | `report-templates/{id}/history` | ReportTemplatesRead |
| POST | `report-templates` | ReportTemplateCreate |
| PUT | `report-templates/{id}` | ReportTemplateUpdate |
| POST | `report-templates/{id}/activate` | ReportTemplateActivate |
| DELETE | `report-templates/{id}` | ReportTemplateDelete |

#### 3.5 Преаналітика-хвиля

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `collection-points` | PreanalyticsRead, OrderCreate |
| GET | `collection-points/{id}` | PreanalyticsRead, OrderCreate |
| PUT | `collection-points/{id}` | CollectionPointEdit |
| POST | `collection-points` | CollectionPointEdit |
| PUT | `collection-points/{id}/active` | CollectionPointEdit |
| GET | `courier/my-routes` | CourierSync, PreanalyticsRead |
| GET | `logistics/routes/{id}/geo` | PreanalyticsRead |
| GET | `work-racks/{id}/worklist` | PreanalyticsRead, WorkRackManage |
| POST | `biobank/cells/place-batch` | BiobankPlace |
| PUT | `biobank/disposal-acts/{id}/commission` | SampleDisposalAct |
| POST | `biobank/disposal-acts/{id}/sign` | SampleDisposalAct |
| POST | `courier/scans` | CourierSync |
| GET | `courier/scans` | PreanalyticsRead, CourierSync |
| GET | `downtime` | PreanalyticsRead, DowntimeBackdatedEntry, DowntimeReconcile |
| GET | `downtime/forms/{kind}` | PreanalyticsRead, DowntimeBackdatedEntry, DowntimeReconcile |
| GET | `downtime/reserve-ranges` | PreanalyticsRead, ReserveBarcodeIssue, DowntimeBackdatedEntry |
| POST | `downtime/reserve-ranges` | ReserveBarcodeIssue |
| POST | `downtime/reserve-ranges/{id}/close` | ReserveBarcodeIssue |
| GET | `downtime/reserve-ranges/{id}/labels` | ReserveBarcodeIssue, PreanalyticsRead |
| GET | `downtime/incidents` | DowntimeReconcile, PreanalyticsRead |
| POST | `downtime/incidents` | DowntimeReconcile |
| PUT | `downtime/incidents/{id}` | DowntimeReconcile |
| GET | `downtime/incidents/{id}/reconciliation` | DowntimeReconcile, PreanalyticsRead |
| POST | `downtime/incidents/{id}/reconcile` | DowntimeReconcile |
| GET | `work-racks` | PreanalyticsRead, WorkRackManage |
| GET | `work-racks/lookup` | PreanalyticsRead, WorkRackManage |
| GET | `work-racks/{id}` | PreanalyticsRead, WorkRackManage |
| GET | `work-racks/{id}/map` | PreanalyticsRead, WorkRackManage |
| POST | `work-racks` | WorkRackManage |
| PUT | `work-racks/{id}` | WorkRackManage |
| POST | `work-racks/{id}/place` | WorkRackManage |
| POST | `work-racks/{id}/release` | WorkRackManage |
| POST | `downtime/offline-sync` | OfflineSyncManage |
| GET | `downtime/offline-sync` | OfflineSyncManage, DowntimeReconcile |
| GET | `downtime/offline-sync/summary` | OfflineSyncManage, DowntimeReconcile |
| GET | `downtime/offline-sync/{id}` | OfflineSyncManage, DowntimeReconcile |
| POST | `downtime/offline-sync/{id}/resolve` | OfflineSyncManage |
| GET | `biobank/retention-policies` | RetentionPolicyManage, SampleDisposalAct, BiobankDisposalActRead |
| POST | `biobank/retention-policies` | RetentionPolicyManage |
| PUT | `biobank/retention-policies/{id}` | RetentionPolicyManage |
| DELETE | `biobank/retention-policies/{id}` | RetentionPolicyManage |
| GET | `biobank/disposal-due` | SampleDisposalAct, BiobankDisposalActRead |
| POST | `biobank/disposal-acts` | SampleDisposalAct |
| GET | `biobank/disposal-acts` | SampleDisposalAct, BiobankDisposalActRead |
| GET | `biobank/disposal-acts/{id}` | SampleDisposalAct, BiobankDisposalActRead |
| GET | `biobank/disposal-acts/{id}/html` | SampleDisposalAct, BiobankDisposalActRead |

#### 3.6 МІС-розширення

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `mail/cards` | MailCardsRead |
| GET | `mail/cards/{id}` | MailCardsRead |
| PUT | `mail/cards/{id}` | MailCardsProcess |
| GET | `mail/cards/{id}/attachments/{attachmentId}` | MailCardsRead |
| POST | `mail/poll` | MailCardsProcess |
| POST | `mail/cards/{id}/create-order` | MailCardsProcess |
| POST | `mail/cards/{id}/reply` | MailCardsReply |
| GET | `ehealth/party-map` | ReferralsRead |
| GET | `ehealth/party-map/resolve` | ReferralsRead |
| PUT | `ehealth/party-map` | EhealthPartyMapManage |
| DELETE | `ehealth/party-map/{id}` | EhealthPartyMapManage |
| POST | `ehealth/persons/ensure` | EhealthPartyMapManage |

#### 3.7 Фінанси-хвиля

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `discounts` | — |
| POST | `discounts` | DiscountManage |
| PUT | `discounts/{id}` | DiscountManage |
| DELETE | `discounts/{id}` | DiscountManage |
| POST | `orders/{id}/discount` | OrderDiscountApply |
| DELETE | `orders/{id}/discount` | OrderDiscountApply |
| GET | `payers/{id}/credit` | FinanceReportsRead |
| GET | `performer-acts/{id}` | PerformerSettlementsRead |
| GET | `performer-acts/{id}/html` | PerformerSettlementsRead |
| GET | `partner-settlements` | PerformerSettlementsRead |

#### 3.8 Маршрути й ресурси

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `service-resources` | — |
| GET | `service-resources/rates` | — |
| PUT | `service-resources/rates` | ServiceResourceManage |
| DELETE | `service-resources/rates/{id}` | ServiceResourceManage |
| GET | `service-resources/{testCode}` | — |
| PUT | `service-resources/{testCode}` | ServiceResourceManage |
| GET | `service-resources/{testCode}/competency-check` | — |
| GET | `route-maps` | — |
| GET | `route-maps/options` | — |
| GET | `route-maps/{id}` | — |
| POST | `route-maps` | RouteManage |
| PUT | `route-maps/{id}` | RouteManage |
| DELETE | `route-maps/{id}` | RouteManage |
| GET | `route-exec/samples/{barcode}` | — |
| POST | `route-exec/samples/{barcode}/reactions` | RouteControl |
| GET | `route-control/monitor` | — |
| POST | `route-control/run` | RouteControl |
| GET | `route-deviations` | — |
| PUT | `route-deviations/{id}/reason` | RouteControl |
| POST | `route-deviations/{id}/resolve` | RouteControl |
| POST | `route-deviations/{id}/escalate` | RouteControl |
| GET | `route-analytics/bottlenecks` | — |
| GET | `route-analytics/compare` | — |
| GET | `route-analytics/what-if` | — |
| GET | `route-analytics/events.csv` | RouteAnalyticsExport |
| GET | `utilization/equipment` | UtilizationRead |
| GET | `utilization/staff` | UtilizationRead |
| GET | `utilization/collection-points` | UtilizationRead |
| GET | `utilization/forecast/reagents` | UtilizationRead |
| GET | `utilization/recommendations` | UtilizationRead |
| GET | `utilization/heatmap` | UtilizationRead |

#### 3.9 Довідники-службові

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `admin/recycle-bin/kinds` | RecycleBinManage |
| GET | `admin/recycle-bin` | RecycleBinManage |
| POST | `admin/recycle-bin/{entity}/{id}/restore` | RecycleBinManage |
| DELETE | `admin/recycle-bin/{entity}/{id}` | RecycleBinPurge |
| POST | `export/table` | — |
| GET | `settings/numerators/overview` | — |
| GET | `settings/numerators/preview` | — |
| GET | `settings/status-colors` | — |
| PUT | `settings/status-colors` | LabSettingsUpdate |
| GET | `setup/first-run` | FirstRunSetup |
| POST | `setup/first-run/dictionaries` | FirstRunSetup |

#### 3.10 Платформа

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `monitoring/status` | MonitoringRead |
| GET | `monitoring/alerts` | MonitoringRead |
| POST | `monitoring/alerts/{id}/ack` | MonitoringManage |
| POST | `monitoring/check` | MonitoringManage |
| GET | `system/db/overview` | DbMaintenanceManage |
| GET | `system/db/backups` | DbMaintenanceManage |
| POST | `system/db/backups` | DbMaintenanceManage |
| GET | `system/db/backups/{id}/download` | DbMaintenanceManage |
| POST | `system/db/backups/{id}/verify` | DbMaintenanceManage |
| DELETE | `system/db/backups/{id}` | DbMaintenanceManage |
| POST | `system/db/integrity` | DbMaintenanceManage |
| GET | `system/db/table-sizes` | DbMaintenanceManage |
| POST | `system/db/vacuum` | DbMaintenanceManage |
| POST | `system/db/archive` | DbMaintenanceManage |
| GET | `system/version` | — |
| POST | `system/updates/check` | SystemUpdateManage |
| POST | `system/updates/install` | SystemUpdateManage |
| POST | `system/updates/cancel` | SystemUpdateManage |
| GET | `system/updates` | SystemUpdateManage |
| GET | `system/licensing` | SystemUpdateManage |
| GET | `support/info` | — |
| GET | `support/requests` | — |
| GET | `support/requests/{id}` | — |
| POST | `support/requests` | — |
| PUT | `support/requests/{id}/status` | SupportManage |
| GET | `migration/terralab/catalog` | LegacyMigrationManage |
| GET | `migration/terralab/reports` | LegacyMigrationManage |
| GET | `migration/terralab/reports/{id}` | LegacyMigrationManage |
| POST | `migration/terralab/runs` | LegacyMigrationManage |
| GET | `fleet/template` | FleetCheckRun |
| GET | `fleet/profiles` | FleetCheckRun |
| GET | `fleet/checks` | FleetCheckRun |
| GET | `fleet/checks/{id}` | FleetCheckRun |
| GET | `fleet/checks/{id}/report.csv` | FleetCheckRun |
| POST | `fleet/checks` | FleetCheckRun |
| GET | `fleet/passport` | FleetCheckRun |
| GET | `support/bots` | SupportManage |
| POST | `support/bots/{channel}/webhook` | SupportManage |
| GET | `support/requests/{id}/messages` | SupportManage |
| POST | `support/requests/{id}/reply` | SupportManage |
| POST | `(без /lab) api/support-bots/{channel}/{tenantId}` | — |

#### Етап 4: міст MedLink

| Метод | Шлях (відносно `/api/v1/lab`) | Право (`[OperationRight]`; порожньо — лише вхід і профіль) |
|---|---|---|
| GET | `medlink/status` | — |
| GET | `medlink/patients` | OrdersRead |
| POST | `medlink/patients/{cardId}/import` | PatientCreate |
| GET | `medlink/departments` | OrdersRead |


### 17.3. Ендпоїнти контракту (розд. 0–16), яких немає в `fb-integration`

Порівняння наборів маршрутів: `fb-integration` — 1073, `claude/rb-wave-merge` — 1119, `artem/feedback` — 624. У `rb-wave-merge` є 90 маршрутів, яких немає в `fb-integration` (параметри маршруту зведено до `{}`):

- **Користувацькі довідники й поля, майстер імпорту, експорт замовлень, `settings/form-defaults` (FR-TND-010, 016, 013)** (21): `DELETE api/v1/lab/custom-dictionaries/{}`; `DELETE api/v1/lab/custom-dictionaries/{}/items/{}`; `DELETE api/v1/lab/custom-fields/{}`; `GET api/v1/lab/custom-dictionaries`; `GET api/v1/lab/custom-dictionaries/{}`; `GET api/v1/lab/custom-dictionaries/{}/items`; `GET api/v1/lab/custom-fields`; `GET api/v1/lab/custom-fields/{}/search`; `GET api/v1/lab/custom-fields/{}/summary`; `GET api/v1/lab/custom-fields/{}/{}/values`; `GET api/v1/lab/orders/export`; `GET api/v1/lab/settings/form-defaults`; `POST api/v1/lab/custom-dictionaries`; `POST api/v1/lab/custom-dictionaries/{}/items`; `POST api/v1/lab/custom-fields`; `POST api/v1/lab/import/preview`; `POST api/v1/lab/import/run`; `PUT api/v1/lab/custom-dictionaries/{}`; `PUT api/v1/lab/custom-dictionaries/{}/items/{}`; `PUT api/v1/lab/custom-fields/{}`; `PUT api/v1/lab/custom-fields/{}/{}/values`
- **Ручні вкладення PDF/JPG до результату (FR-TL-015, 016)** (7): `DELETE api/v1/lab/result-attachments/{}`; `GET api/v1/lab/orders/{}/result-attachments`; `GET api/v1/lab/result-attachments/{}/content`; `GET api/v1/lab/result-attachments/{}/versions`; `POST api/v1/lab/orders/{}/result-attachments`; `POST api/v1/lab/result-attachments/{}/replace`; `PUT api/v1/lab/result-attachments/{}`
- **Локальні користувачі (FR-TND-039)** (5): `GET api/v1/lab/local-users`; `POST api/v1/lab/local-users`; `POST api/v1/lab/local-users/{}/reset-password`; `POST api/v1/lab/local-users/{}/revoke-sessions`; `PUT api/v1/lab/local-users/{}`
- **Паспорт комірки біобанку (FR-BIO-005)** (1): `GET api/v1/lab/biobank/cells/{}/passport`
- **Фіскальна черга й журнал (FR-GAP-060)** (2): `GET api/v1/lab/cash/fiscal-journal`; `POST api/v1/lab/cash/fiscal-receipts/process-queue`
- **Окрема цитологія 22-Ц (у fb-integration цитологія — справа ПГД, група `cyto`)** (21): `GET api/v1/lab/cytology/archive`; `GET api/v1/lab/cytology/cases`; `GET api/v1/lab/cytology/cases/{}`; `GET api/v1/lab/cytology/cases/{}/report.pdf`; `GET api/v1/lab/cytology/dictionaries`; `GET api/v1/lab/cytology/incoming`; `GET api/v1/lab/cytology/metrics`; `GET api/v1/lab/cytology/summary`; `POST api/v1/lab/cytology/cases/{}/archive`; `POST api/v1/lab/cytology/cases/{}/prepare`; `POST api/v1/lab/cytology/cases/{}/report/addendum`; `POST api/v1/lab/cytology/cases/{}/report/sign`; `POST api/v1/lab/cytology/cases/{}/screening`; `POST api/v1/lab/cytology/cases/{}/stain`; `POST api/v1/lab/cytology/incoming/{}/accept`; `POST api/v1/lab/cytology/incoming/{}/reject`; `POST api/v1/lab/cytology/referrals`; `POST api/v1/lab/cytology/slides/{}/issue`; `POST api/v1/lab/cytology/slides/{}/return`; `PUT api/v1/lab/cytology/cases/{}/report`; `PUT api/v1/lab/cytology/dictionaries/categories/{}`
- **Десктоп-клієнт (FR-TND-002)** (2): `GET api/v1/lab/desktop-client/download/{}`; `GET api/v1/lab/desktop-client/manifest`
- **Стан функцій, що чекають рішення** (1): `GET api/v1/lab/features/pending-decisions`
- **Перевірки співставлення, масове ввімкнення послуг приладу (FR-MIS-015, FR-EQP-005)** (2): `GET api/v1/lab/intervention-map/{}/checks`; `POST api/v1/lab/analyzer-services/bulk`
- **Маніпуляції (FR-TND-023)** (3): `GET api/v1/lab/manipulations`; `POST api/v1/lab/manipulations`; `PUT api/v1/lab/manipulations/{}`
- **Групове е-направлення (FR-REF-003)** (1): `GET api/v1/lab/orders/{}/referral-group`
- **Статистика контрагента (FR-TND-017)** (1): `GET api/v1/lab/payers/{}/statistics`
- **Вкладення в кабінеті пацієнта** (2): `GET api/v1/lab/portal/{}/orders/{}/attachments`; `GET api/v1/lab/portal/{}/orders/{}/attachments/{}`
- **Видача ПГД через портал (FR-PAT-048)** (2): `GET api/v1/lab/portal/{}/pathology`; `GET api/v1/lab/portal/{}/pathology/{}/form014.pdf`
- **Публічна черга без `tenantId` (у Артема — `queue/public/{tenantId}/*`)** (5): `GET api/v1/lab/queue/public/board`; `GET api/v1/lab/queue/public/rooms/{}`; `GET api/v1/lab/queue/public/services`; `POST api/v1/lab/queue/public/check-in`; `POST api/v1/lab/queue/public/tickets`
- **Підпис КЕП документів ЛІС (FR-SGN-005, 025) — у Артема підпис ЄСОЗ у браузері через `digital-signature`** (7): `GET api/v1/lab/signatures`; `GET api/v1/lab/signatures/settings`; `GET api/v1/lab/signatures/{}`; `POST api/v1/lab/signatures`; `POST api/v1/lab/signatures/prepare`; `POST api/v1/lab/signatures/{}/revoke`; `POST api/v1/lab/signatures/{}/verify`
- **Список користувачів MedLink для входу стенда** (1): `GET api/stand/medlink-users`
- **Режим `Auth:Mode=Local` (FR-TND-039)** (4): `GET api/auth/local/policy`; `POST api/auth/local/bootstrap`; `POST api/auth/local/change-password`; `POST api/auth/local/logout`
- **Серверна черга підпису й mock-login ЄСОЗ (замінено підписом у браузері)** (2): `POST api/v1/lab/ehealth/session/mock-login`; `POST api/v1/lab/ehealth/sign-queue/sign`

### 17.4. Маршрути Артема, яких немає в розд. 0–16

Є в `fb-integration` (код Артема) і відсутні в розд. 0–16: `GET|POST digital-signature` (підпис КЕП у браузері), `GET logistics/couriers`, `GET cito/sla` (наш пакет 3.1), публічна черга з `tenantId` (`queue/public/{tenantId}/services|tickets|check-in|board|rooms/{id}`) та API інструкцій Guide (`apps/*`, `scenarios/*`, `sets/*`, `folders/*`, `media`, `progress`, `anchors`, `anchor-reports`, `presentations`) у складі API ЛІС (35 маршрутів `GuideController`).

### 17.5. Доменні таблиці міграції `0040_waves_integration` (31 таблиця)

Усі таблиці мають `id` (рядок до 64 символів), `tenant_id` (uuid, RLS), аудит-колонки `created_on/by`, `modified_on/by`, `record_state` (крім `lab_audit_log_archive`, яка містить власні поля архіву). Додаткові колонки в наявних таблицях: `lab_payer` (`annual_limit_amount`, `credit_limit_amount`, `credit_limit_mode`, `visit_limit_amount`), `lab_order` (`backdated_reason`, `discount_amount`, `is_backdated`, `limit_excess_amount`), `lab_order_sample` (`collection_point_id`, `is_reserve_barcode`), `lab_patient_notification.recipient_payer_id`, `lab_courier_checkpoint` (`latitude`, `longitude`).

| Таблиця | Пакет | Змістовні колонки (без `id`, `tenant_id`, аудит-колонок) |
|---|---|---|
| `lab_audit_log_archive` | 3.10 | user_id, user_name, action, entity, entity_id, before_json, after_json, at, ip, comment, archived_at |
| `lab_collection_point_profile` | 3.5 | division_id, address, work_schedule, responsible_nurse_id, courier_route_id, default_tube_set_json, notes |
| `lab_courier_scan` | 3.5 | client_event_id, code, action, department_id, manifest_id, checkpoint_id, latitude, longitude, accuracy_m, temperature, scanned_at, synced_at, courier_id, device_id, result, message |
| `lab_db_backup` | 3.10 | kind, file_name, size_bytes, table_count, row_count, sha256, app_version, status, error, note, verified_at, verify_status, verify_tables, verify_rows, verify_message |
| `lab_discount` | 3.7 | code, name, kind, percent, promo_code, valid_from, valid_to, max_uses, used_count, requires_document, is_active, note |
| `lab_downtime_incident` | 3.5 | started_at, ended_at, reason, status, reconciled_at, reconciled_by_id, reconcile_note, summary_json, nonconformity_id |
| `lab_ehealth_party_map` | 3.6 | kind, ehealth_id, local_id, display_name, matched_by |
| `lab_fleet_check` | 3.10 | name, file_name, devices_count, profile_found_count, no_profile_count, needs_usb_count, result_json |
| `lab_mail_attachment` | 3.6 | card_id, file_name, content_type, size_bytes, sha256, content |
| `lab_mail_card` | 3.6 | number, message_id, from_address, from_name, subject, received_at, body_text, status, assignee_id, order_id, payer_id, note |
| `lab_mail_reply` | 3.6 | card_id, to_address, subject, body, sent_at, sent_by_id, status, error |
| `lab_migration_map` | 3.10 | source_system, entity_type, source_key, target_id, run_id |
| `lab_migration_run` | 3.10 | source_system, file_name, source_sha256, mode, status, totals_json, report_json, started_at, finished_at, initiated_by |
| `lab_monitoring_alert` | 3.10 | kind, severity, object_id, object_name, message, value, raised_at, last_seen_at, resolved_at, acknowledged_at, acknowledged_by_id, notify_status, notified_at, notify_error |
| `lab_offline_sync` | 3.5 | client_id, device_id, status, order_id, order_number, message, conflict_code, payload_json, client_time, received_at, resolved_at, resolved_by_id, resolution_note |
| `lab_order_discount` | 3.7 | order_id, discount_id, kind, code, name, percent, fixed_amount, amount, reason, document_number, granted_by_id, granted_at, is_active |
| `lab_reserve_barcode_range` | 3.5 | division_id, prefix, range_from, range_to, digits, issued_at, issued_by_id, issued_to, status, note |
| `lab_resource_rate` | 3.8 | kind, code, name, hourly_rate, is_active, note |
| `lab_route_deviation` | 3.8 | sample_id, barcode, order_id, route_id, stage_code, kind, detected_at, minutes_over, reason, executor_id, analyzer_id, escalation_level, escalated_at, escalated_to_role, resolved_at, resolved_by_id, resolution_note |
| `lab_route_map` | 3.8 | code, name, section_code, test_code, is_default, is_active, escalation_minutes, note |
| `lab_route_step` | 3.8 | route_id, seq, stage_code, name, is_required, division_id, role_code, competency_kind, competency_code, analyzer_id, alt_analyzer_ids, norm_minutes, norm_wait_minutes, tolerance_minutes, checklist_json, reactions_json |
| `lab_sample_disposal_act` | 3.5 | number, act_date, composed_by_id, items_count, method, note, items_json |
| `lab_sample_retention_policy` | 3.5 | section_id, biomaterial_type_id, retention_days, storage_temperature, note, is_active |
| `lab_service_resource` | 3.8 | test_code, kind, stage, resource_code, analyzer_id, competency_kind, competency_code, minutes, positions_per_series, conditions, note |
| `lab_support_bot_chat` | 3.10 | channel, external_chat_id, display_name, request_id, last_message_at |
| `lab_support_bot_message` | 3.10 | chat_id, channel, request_id, direction, text, external_message_id, delivery_status, error |
| `lab_support_request` | 3.10 | number, subject, description, severity, status, app_version, browser, recent_errors, phone, contact_email, author_id, author_name, response_due_at, delivery_status, delivery_error, support_note, responded_at, closed_at |
| `lab_system_update` | 3.10 | kind, from_version, to_version, source, package_name, package_sha256, backup_id, changes_text, migrations_text, snapshot_before_json, snapshot_after_json, data_preserved, message, started_at, finished_at |
| `lab_usage_daily` | 3.10 | day, peak_concurrent, distinct_users, requests |
| `lab_work_rack` | 3.5 | code, name, kind, department_id, analyzer_id, positions_count, status, is_active |
| `lab_work_rack_position` | 3.5 | rack_id, position, sample_id, barcode, placed_at, placed_by_id, released_at |

### 17.6. Таблиці пакета 3.4 (міграція `0039` видалена; відсутні в `0040`)

Описано за видаленою міграцією `0039_reports_documents` (коміт `178741e`), снепшотом моделі й DDL `db/postgres/medlink_lis_schema.sql`. **Дефект:** жодна міграція у `src/MedLink.LIS.Api/Migrations` не створює ці таблиці й колонки `lab_report_archive.template_id`, `template_version`; потрібна міграція `0041` (див. ТЗ, п. 42.9, P0).

| Таблиця | Пакет | Змістовні колонки (без `id`, `tenant_id`, аудит-колонок) |
|---|---|---|
| `lab_document` | 3.4 | name, kind, category, current_version, roles, description, owner_id |
| `lab_document_version` | 3.4 | document_id, version_no, content, sha256, size_bytes, saved_by_id, comment |
| `lab_label_template` | 3.4 | name, width_mm, height_mm, dpi, fields_json, printer_language, division_id, printer_name, is_default, is_active |
| `lab_report_definition` | 3.4 | name, dataset, definition_json, roles, owner_id, description |
| `lab_report_delivery` | 3.4 | order_id, target_type, target_id, channel, status, batch_id, setting_id, attempts, next_attempt_at, sent_at, last_error, recipient_masked, by_employee_id |
| `lab_report_delivery_setting` | 3.4 | target_type, target_id, channel, mode, every_hours, at_time, format, email, webhook_url, is_active, last_run_at |
| `lab_report_handover_act` | 3.4 | number, act_date, payer_id, recipient_name, handed_by_id, order_ids_json, orders_count, sheets, sha256, pdf |
| `lab_report_schedule` | 3.4 | name, report_type, params_json, frequency, at_time, day_of_week, day_of_month, emails, format, next_run_at, last_run_at, last_status, last_error, owner_id |

### 17.7. Конфігурація пакетів

Ключі, типові значення й що вмикає кожен — `ТЗ_ЛІС_MedLink_v4.md`, п. 42.6. Міст MedLink (`Lab:MedLink:Enabled`) типово вимкнено; `Monitoring:MetricsToken` порожній — `GET /metrics` повертає 404.

### 17.8. Застосунок пацієнта (PIS), етап B: ключ інтеграції, прив'язка профілів, посилання на PDF, RESULT_CORRECTED (міграція `0041_patient_app`)

Узгоджено з PIS (MedOne): PIS опитує `GET /portal/{patientId}/orders` (`updatedSince`, `envelope=1`), критичність — лише `hasCritical`; повернення замовлення в роботу (`/orders/{id}/reopen`) **відкликає** результати від пацієнта (рішення власника: `ReleasedAt` тестів скидається, повторна видача відкриває їх знову). Усе нижче — лише додавання; наявні клієнти й формати не змінюються. OpenAPI-фрагмент: `docs/openapi/portal-patient.yaml`.

**Ключ інтеграції `PATIENT_APP`** — рядок `lab_partner_access` з `kind=PATIENT_APP` (формат `mla_…`, 256 біт). У БД лише SHA-256 і останні 4 символи; ключ показується один раз у відповіді на створення. `subject_id` ключа — ідентифікатор інтеграції, спільний для всіх ключів після ротації (до нього прив'язані профілі). Ключ не відкриває `/partner/*` (403 `PARTNER_KEY_INVALID`) і не потрапляє в `GET /partner-keys`. Заголовок — `X-MedLink-Patient-App-Key`. Без ключа — 401 `PATIENT_APP_KEY_REQUIRED`; невідомий, відкликаний або прострочений — 403 `PATIENT_APP_KEY_INVALID`.

| Метод і шлях | Призначення | Право (`ApplicationOperations`) |
|---|---|---|
| `GET /patient-app-keys` | Ключі `{id, integrationId, name, keyHint, createdOn, expiresAt, revokedAt, lastUsedAt, state, linkedProfiles}` без самого ключа | `PatientAppKeysRead` (LAB_ADMIN) |
| `POST /patient-app-keys` `{name, days?}` | Видати ключ (1–730 діб, типово 365) → 201 `{id, integrationId, name, expiresAt, keyHint, key}` | `PatientAppKeyIssue` (LAB_ADMIN) |
| `POST /patient-app-keys/{id}/rotate` `{graceHours?, days?}` | Ротація: новий ключ тієї ж інтеграції (прив'язки зберігаються); старий діє ще `graceHours` (0–168, типово 24; `0` — відкликається одразу); відкликаний/прострочений → 409 `KEY_NOT_ACTIVE` | `PatientAppKeyIssue` |
| `POST /patient-app-keys/{id}/revoke` | Відкликати ключ | `PatientAppKeyRevoke` (LAB_ADMIN) |
| `GET /patient-app-links?includeRevoked` | Прив'язки `{id, integrationId, externalProfileId, patientId, matchedBy, consentConfirmed, consentAt, linkedAt, revokedAt}` (без ПІБ) | `PatientAppLinkManage` (LAB_ADMIN, REGISTRAR) |
| `GET /patient-app-links/requests?status` | Черга ручного підтвердження `{id, integrationId, externalProfileId, reason: AMBIGUOUS або EXPLICIT_PATIENT, innMasked, birthDate, candidatePatientIds[], requestedPatientId, status: PENDING, APPROVED або REJECTED, …}`; ІПН лише маскований | `PatientAppLinkManage` |
| `POST /patient-app-links/requests/{id}/resolve` `{patientId, note?}` | Реєстратор підтверджує картку (`matchedBy=REGISTRAR`): прив'язка створюється одразу; закритий запит → 409 `REQUEST_CLOSED`; профіль уже прив'язаний до іншого → 409 `PATIENT_LINK_EXISTS` | `PatientAppLinkManage` |
| `POST /patient-app-links/requests/{id}/reject` `{note?}` | Відхилити запит | `PatientAppLinkManage` |
| `POST /patient-app-links/{id}/revoke` | Відкликати прив'язку (співробітник) | `PatientAppLinkManage` |

**Служба шлюзу `/integration/patient-app/*`** (анонімні маршрути зі списку `PublicAccess`, автентифікація ключем; усі виклики — в `lab_audit_log` з `user_id = patient-app:{id ключа}`, дія `PATIENT_APP_CALL` або `PATIENT_APP_DENIED`, шлях без query, без ПІБ і значень):

| Метод і шлях | Призначення |
|---|---|
| `POST /integration/patient-app/link` `{externalProfileId, inn + birthDate або patientId, consentConfirmed: true}` | Прив'язка профілю застосунку до пацієнта. Збіг — **лише** за парою ІПН + дата народження: однозначний → 201 `{linkId, externalProfileId, patientId, matchedBy:"INN_BIRTHDATE", linkedAt, consentConfirmed}` (повтор — 200); немає збігу → 404 `PATIENT_NOT_FOUND`; кілька карток → 409 `PATIENT_LINK_AMBIGUOUS` + `requestId`, запит іде в чергу реєстратора. За ПІБ збігу немає взагалі. Явний `patientId` без ІПН+дати → 409 `PATIENT_LINK_CONFIRMATION_REQUIRED` + запит у чергу (прив'язку створює лише реєстратор через `…/resolve`). Якщо передано і пару, і `patientId` — діє пара. Без `consentConfirmed=true` → 400. Профіль уже прив'язано до іншого пацієнта → 409 `PATIENT_LINK_EXISTS`. Ліміт спроб — `Lab:PatientApp:LinkAttemptsPerHour` (60) на ключ, далі 429 `PATIENT_APP_LINK_THROTTLED` |
| `GET /integration/patient-app/resolve?externalProfileId=` | `{linkId, externalProfileId, patientId, matchedBy, linkedAt, consentConfirmed}` або 404 `PATIENT_LINK_NOT_FOUND`. Для злитих дублікатів повертається основна картка (при злитті прив'язки переносяться на основну картку) |
| `DELETE /integration/patient-app/link?externalProfileId=` | Відкликання прив'язки застосунком (`revokedAt`); повторна прив'язка (з новою згодою) відновлює її |
| `GET /integration/patient-app/orders/{id}/report-link?version=N` | `{url, expiresAt, version}`: підписане посилання на PDF (TTL `Lab:PatientApp:ReportLinkTtlSeconds`, типово 300 с, межі 30–3600; абсолютна адреса — з `Lab:PatientApp:PublicApiBaseUrl` або з запиту). Замовлення — лише прив'язаного пацієнта (чужого — 403 `PATIENT_APP_NOT_LINKED`, відсутнього — 404); `version` — збережена версія архіву (немає — 404), без неї — поточний бланк (немає відкритих показників — 409) |
| `GET /integration/patient-app/orders/{id}/report.pdf?p&k&v&exp&sig` | Без заголовка ключа: HMAC-SHA256 над `інтеграція, ключ, пацієнт, замовлення, версія, exp` із секретом `Lab:VerifySecret` + хеш ключа. Недійсний або прострочений підпис, відкликаний чи замінений ключ, відкликана прив'язка → 403 `PATIENT_APP_LINK_INVALID`. Віддає той самий бланк і заголовки (`X-Report-Version`, `X-MedLink-Content-Hash`), що й `/portal/{pid}/orders/{id}/report.pdf`; `Cache-Control: private, no-store` |

**Читання кабінету ключем:** `GET /portal/{patientId}/…` із `X-MedLink-Patient-App-Key` (замість коду доступу) дозволено лише для пацієнтів з активною прив'язкою цього ключа (з урахуванням злиття карток); інакше 403 `PATIENT_APP_NOT_LINKED` (так само для неіснуючого пацієнта — без підказки про існування). Замовлення чужого пацієнта під прив'язаним id — 404.

**Уточнення для PIS (28.11.2026).** (1) `READY` без `reportUrl` — рідкісний випадок (немає жодного не відхиленого тесту з `ReleasedAt`), тож `reportUrl` не є маркером `READY`: орієнтуватися на `stage`. (2) Дефолтний список `/portal/{pid}/orders` приховує лише `CANCELLED`; `REJECTED` у ньому є. (3) `403 PATIENT_APP_NOT_LINKED` не розрізняє «профіль не привʼязаний» і «привʼязку відкликано» (і неіснуючого пацієнта). (4) Заголовок `X-MedLink-Timestamp` вебхука (Unix-секунди UTC) міняється при кожному повторі доставки, `Idempotency-Key` (= `id` події) — ні; дедуплікувати слід за `Idempotency-Key`.

**Сповіщення й події про виправлення.** При випуску нової версії бланка (`AMENDED`, версія 2 і далі: анулювання, зміна прапорця, інтерпретація, ручна архівація) один раз на факт створюється:
- сповіщення пацієнту: шаблон `RESULT_CORRECTED` («Результати оновлено», посилання на `/portal/{pid}/orders/{id}`, **без значень**), ключ ідемпотентності `result-corrected:{orderId}:{version}`, debounce 10 хв на замовлення, канал і умови згоди як у `RESULT_READY` (згода картки пацієнта `RESULTS_EMAIL`/`RESULTS_SMS`/`RESULTS_VIBER` у `lab_patient_consent`; якщо запису згоди для каналу немає — `SubscribedToNotifications`; без згоди — `SKIPPED/NO_CONSENT`); не створюється для анонімних замовлень і замовлень із конфіденційними показниками; запис — у `lab_patient_notification`;
- подія вебхука МІС `RESULT_CORRECTED` (`{orderNumber, reportVersion, correctedAt, reason}`, без значень) — лише за `Lab:MedLink:Enabled=true` і для замовлень з `mis_referral_id`; доставка за наявним механізмом `MisDelivery` (HMAC).

**Таблиці (міграція `0041_patient_app`, адитивна, RLS за `tenant_id`):** `lab_patient_app_link` (integration_id, external_profile, patient_id, matched_by, consent_confirmed, consent_at, revoked_at, revoked_by_id; унікальність `tenant_id + integration_id + external_profile`) і `lab_patient_app_link_request` (integration_id, external_profile, reason, inn_masked, birth_date, candidate_patient_ids, requested_patient_id, consent_confirmed, status, resolved_patient_id, resolved_by_id, resolved_at, resolution_note). Нових колонок у наявних таблицях немає. Права: `PatientAppKeysRead`, `PatientAppKeyIssue`, `PatientAppKeyRevoke`, `PatientAppLinkManage` (коди `patient_app.keys_read`, `patient_app.key_issue`, `patient_app.key_revoke`, `patient_app.link_manage`).

**Безпека:** ключ — секрет (лише хеш у БД, показується один раз); прив'язка вимагає згоди й збігу за ІПН+датою або підтвердження реєстратора; ІПН у черзі лише маскований; посилання на PDF короткоживуче, підписане, прив'язане до ключа, пацієнта, замовлення й версії та втрачає чинність при відкликанні прив'язки чи ключа; кожен виклик ключа й кожна відмова — в аудиті; ліміт спроб прив'язки на ключ.
**Межі норми й критичні межі (28.11.2026; запит MedOne/PIS; адитивно, `v1` не змінюється).** Рішення власника продукту: передавати і показувати норми та критичні значення. У кожен показник `tests[]` відповіді `GET /portal/{patientId}/orders/{id}` і в кожну точку `GET /portal/{patientId}/trend/{testCode}` та `/view` додано nullable-поля `refLow`, `refHigh` (decimal?; межі норми), `criticalLow`, `criticalHigh` (decimal?; **межі паніки, а не значення результату**); `unit` у цих об'єктах вже був. Існуючі поля (`normLow`/`normHigh` у тренді, `referenceDisplay`, `flag`) не змінені: `refLow`/`refHigh` дорівнюють `normLow`/`normHigh` точки.
- Джерело: `normLow/normHigh/critLow/critHigh` результату (`LabTestResult`), обчислені під час введення результату для конкретного пацієнта каскадом норм (стать, вік, вагітність, діагноз); у тренді межі кожної точки свої (коридор змінюється в часі).
- Якісний/текстовий результат (немає `numericValue`): `refLow/refHigh/criticalLow/criticalHigh = null`, клієнт показує лише `referenceDisplay` як є.
- Конфіденційний тест (`ConfidentialPolicy`, заглушка «Отримайте особисто») — усі чотири межі `null`; у тренді й `/history` конфіденційні тести, як і раніше, відсутні.
- Критичний результат до дзвінка з read-back: значення, `flag` і сам показник у `tests[]` не відкриваються (поведінка не змінена), але межі, `unit` показника віддаються у `pendingTests[]` (поля `unit`, `refLow`, `refHigh`, `criticalLow`, `criticalHigh`, якщо результат уже введено і він числовий): самі межі значення не розкривають. Після read-back показник з'являється в `tests[]` разом із межами.
- Опис схем: `docs/openapi/portal-patient.yaml` (`PortalTest`, `PendingTest`, `TrendPoint`).

## 18. Імпорт лабораторних довідників Онкоцентру (`lik_kha_oco`; 28.11.2026; без міграцій)

Докладна інструкція, відповідність полів і перелік втрат — `docs/ONCO_IMPORT.md`.

`POST /api/v1/lab/dictionaries/import/onco?dryRun=true&observationTests=true` — `multipart/form-data`, файли `local` (`1_local_analyzer_services.json`) і/або `ehealth` (`2_ehealth_lab_services.json`), до 40 МБ. Права: `DictionaryImport` («Імпорт довідника») + `SharedDictionaryEntryCreate` + `NormsEdit`; інакше 403. `dryRun=true` (типово) виконує повний прогін у вкладеній транзакції й відкочує її. Некоректний/порожній файл — 400 (`ValidationException`).

Відповідь `OncoImportReport`: `{dryRun, status: DONE|FAILED, at, files:{local,ehealth}(SHA-256), sourceRows:{<пакет>.<розділ>:n}, totals:{<сутність>:{total, created, updated, unchanged, foreign, rejected, errors}}, details:{<лічильник>:n}, rejectReasons:{"<сутність>: <причина> [SKIP|ERROR]":n}, rows:[{entity,key,action: ERROR|SKIP|FOREIGN|NOTE,reason}], rowsTruncated, warnings[]}`. Сутності `totals`: `methods`, `biomaterials`, `tubes`, `analyzer_types`, `analyzers`, `tests` (`lab_test_definition`), `profiles` (`lab_test_profile`), `profile_items`, `reference_layers` (`lab_reference_layer`), `analyzer_parameters` (`lab_analyzer_parameter_map`). Аудит: `ONCO_IMPORT_DRY_RUN` / `ONCO_IMPORT_APPLY` (`lab_audit_log`).

Ідемпотентність: записи імпорту мають детерміновані GUID `md5("medlink-lis:<tenant>:onco:<сутність>:<природний ключ>")`; ключі — код показника/послуги, код аналізатора, ключ норми (показник, методика, профіль, межі, текст, код приладу), пара (аналізатор, код параметра). Записи з тим самим кодом, створені не імпортом, не змінюються (`foreign`).

Консольний режим API (без запуску сервера): `dotnet run --project src/MedLink.LIS.Api -- --onco-import --local <файл> --ehealth <файл> [--tenant <GUID>] [--apply] [--analyze-only] [--no-observation-tests] [--report <файл>]`; без `--apply` — dry-run, `--analyze-only` не звертається до БД.

### Диспетчерський пост: SignalR (потік FX-ref)

Вузол `/api/v1/lab/hubs/dispatch` (шлях під `/api`, щоб працювало визначення організації; WebSocket, SSE, long polling; токен — заголовок `Authorization` або параметр `access_token`). Вхід лише для автентифікованого користувача з визначеною організацією; група — організація. Сервер надсилає подію `boardChanged` без даних (не частіше ніж раз на 1,5 с) після змін направлень, проб, результатів, критичних значень, приладів, талонів і логістики; клієнт повторно запитує `GET dispatch/board` (права зберігаються). Якщо з'єднання немає, сторінка повертається до опитування за інтервалом налаштувань. Строк виконання в панелі «Прострочені» — `PlannedReadyAt` тестів направлення (планувальник дат готовності), інакше дата направлення + строк профілю/дослідження/типовий; типові пороги «Прострочених» — 15 і 120 хв. Поділ проби (`POST samples/{barcode}/split`) повертає `tubePlan` — перерахований план пробірок (`tubes`, `testsWithoutTube`, `emptyTubes`), підтвердження направлення з МІС перебалансовує пробірки.

### Стандартні довідники (потік FX-ref)

Для кожної організації засіваються: політики зберігання біоматеріалів (23 коди, строки й температури), локуси інфекції, профілі приладів мікробіології (VITEK 2, PHOENIX, MALDI-TOF, BACT/ALERT) з картами колонок, мапи WHONET (організми, антибіотики, матеріали), експертні правила EUCAST (стартовий набір і внутрішня резистентність) та брейкпоінти, допустимі помилки (TEa) CLIA 2024. Значення RiliBÄK не засіваються, поки їх не звірено з офіційним переліком. Демо-організація додатково отримує склад (номенклатура, залишки, рухи, інвентаризація, заявка на закупівлю), прилади й партії реагентів ІГХ патоморфології, маршрут кур'єра з геомітками, робочі штативи (маркер `demo.reference`).

## 19. Передача пакетів ЄСОЗ у MedLink через чергу обміну `ehe_outbox` (режим `Ehealth:Mode=MedLinkQueue`; 01.12.2026)

ЛІС сама не викликає ЄСОЗ. Підписаний пакет кладеться в таблицю обміну `ehe_outbox` (схема `public`, та сама база). Шлюз MedLink→ЄСОЗ читає чергу, надсилає пакет в ЄСОЗ і пише результат у той самий рядок. Фоновий воркер ЛІС у цьому режимі рядки не обробляє: він лише переносить результат шлюзу в стан замовлення. Режим `Mock` лишається тільки в автотестах.

### 19.1. Таблиця `ehe_outbox`

| Колонка | Тип | Хто пише | Зміст |
|---|---|---|---|
| `id` | varchar(64), GUID | ЛІС | Ключ задачі |
| `tenant_id` | uuid | ЛІС | Організація (RLS `tenant_isolation`; шлюз працює роллю з BYPASSRLS або встановлює `app.tenant_id` для кожної організації) |
| `kind` | varchar(16) | ЛІС | `SUBMIT_DR` — реєстрація DiagnosticReport; `CANCEL_DR` — скасування (entered_in_error); `COMPLETE_SR` — погашення е-направлення; `CREATE_SPEC` — реєстрація зразка (Specimen) |
| `entity_id` | varchar(64) | ЛІС | `lab_ehealth_submission.id` (SUBMIT_DR, CANCEL_DR, COMPLETE_SR) або `lab_ehealth_specimen.id` (CREATE_SPEC) |
| `order_id` | varchar(64) | ЛІС | Замовлення ЛІС |
| `idempotency_key` | varchar(200), унікальний у межах організації | ЛІС | Повтор тієї самої дії не створює нового рядка |
| `payload` | text (JSON) | ЛІС | Див. 19.2 |
| `status` | varchar(16) | обидва | Див. 19.3 |
| `attempts`, `poll_attempts` | int | шлюз | Лічильники спроб відправки й опитування job |
| `next_attempt_at` | timestamp | обидва | Коли рядок можна брати знову (NULL — одразу) |
| `locked_by`, `locked_until` | varchar(64), timestamp | шлюз | Захоплення рядка; прострочене захоплення шлюз знімає сам |
| `job_id` | varchar(128) | шлюз | Ідентифікатор асинхронного job ЄСОЗ (необов'язково) |
| `error_code` | varchar(32) | шлюз | Код помилки: `VALIDATION`, `CONFLICT`, `AUTH`, `JOB_FAILED`, `JOB_TIMEOUT`, `TRANSIENT`, `CONFIG` |
| `last_error` | varchar(1024) | шлюз | Текст помилки українською, його бачить користувач |
| `done_at` | timestamp | шлюз | Час успішного завершення |
| `updated_at` | timestamp | обидва | Час останньої зміни |
| `created_on`, `created_by`, `modified_on`, `modified_by`, `record_state` | аудит evomis | ЛІС | Службові колонки |

### 19.2. `payload` (JSON, camelCase)

| Поле | SUBMIT_DR | CANCEL_DR | COMPLETE_SR | CREATE_SPEC | Зміст |
|---|---|---|---|---|---|
| `patientId` | так | так | так | так | Ідентифікатор персони в ЄСОЗ |
| `reportId` | так | так | так | — | `diagnostic_report.id` у ЄСОЗ (UUID v1, задає ЛІС) |
| `specimenId` | — | — | — | так | `specimen.id` у ЄСОЗ (задає ЛІС) |
| `sampleId` | — | — | — | так | Зразок ЛІС |
| `serviceRequestId` | якщо є | — | так | — | Е-направлення ЄСОЗ, яке погашається |
| `referralId` | якщо є | — | якщо є | — | Направлення ЛІС (`ehe_incoming_medical_referral.id`) |
| `submissionId` | — | так (вихідний звіт) | так | — | Запис `lab_ehealth_submission` |
| `reason` | — | так | — | — | Причина скасування |
| `userId` | так | так | так | так | Співробітник ЛІС (`org_employee.id`), що підписав; шлюз відправляє від його імені (ЄСОЗ id — у `ehe_employee_party_map`, розд. 19.5) |
| `signedData` | так | так | — | так | Підписаний КЕП пакет (CAdES, base64) у форматі `signed_data` ЄСОЗ |
| `legalEntityId` | так | так | так | так | Юрособа в ЄСОЗ (`ehd_organization.ehealth_id`) |

Тіло пакета до підпису (для SUBMIT_DR/CANCEL_DR) — розд. 2.11, `EhealthPackageContract`: `{diagnostic_report, observations[]}`.

### 19.3. Статуси й переходи

| Статус | Хто ставить | Зміст |
|---|---|---|
| `NEW` | ЛІС (нова задача або «Повторити») | Готово до відправки |
| `SENDING` | шлюз | Захоплено: `locked_by`, `locked_until` |
| `WAITING_JOB` | шлюз | Пакет прийнято ЄСОЗ, очікується job (`job_id`) |
| `DONE` | шлюз | ЄСОЗ підтвердила; `done_at` заповнено |
| `FAILED` | шлюз або ЛІС («Скасувати») | Потрібна дія користувача: `error_code`, `last_error` |
| `DEAD` | шлюз | Спроби вичерпано |

Захоплення шлюзом: `UPDATE ehe_outbox SET status='SENDING', locked_by=:worker, locked_until=:until, updated_at=now() WHERE id=:id AND status IN ('NEW','WAITING_JOB') AND (next_attempt_at IS NULL OR next_attempt_at <= now())` — рядок узято, якщо змінено 1 рядок. ЛІС рядків у статусі `SENDING`/`WAITING_JOB` не змінює.

### 19.4. Що робить ЛІС із результатом

Воркер ЛІС (кожні `Ehealth:Outbox:PollIntervalSeconds`) переносить кінцеві статуси в замовлення:

| Задача | `DONE` | `FAILED` / `DEAD` |
|---|---|---|
| SUBMIT_DR | `lab_ehealth_submission.status=REGISTERED`, `ehealth_report_id=reportId`, `mis_diagnostic_report.ehealth_id=reportId`; якщо є `serviceRequestId` — ЛІС ставить нову задачу `COMPLETE_SR` | `REJECTED` (`VALIDATION`, `CONFLICT`, `JOB_FAILED`), `AUTH_REQUIRED` (`AUTH`), інакше `ERROR`; `last_error` копіюється |
| COMPLETE_SR | `COMPLETED`; направлення `completed` | `last_error` у записі, статус звіту лишається `REGISTERED` |
| CANCEL_DR | скасування `ANNULLED`, вихідний звіт `ANNULLED`, новий чернетковий `mis_diagnostic_report` | `REJECTED` / `ERROR` |
| CREATE_SPEC | зразок `REGISTERED` | `REJECTED` (`VALIDATION`, `CONFLICT`, `JOB_FAILED`) або `ERROR` |

### 19.5. Мапінг співробітників і юрособи

- `GET /api/v1/lab/ehealth/party-map` повертає ЄСОЗ id співробітників. У режимі `MedLinkQueue` і з увімкненим мостом MedLink ЛІС наповнює мапінг з `org_employee`/`ehe_employee` (колонка `ehealth_id`) при вході працівника; вручну заданий запис не перезаписується.
- `legalEntityId` у пакеті й `managing_organization` береться з `ehd_organization.ehealth_id` організації (заповнюється імпортом організації з MedLink), а якщо його немає — з налаштувань організації ЛІС.

### 19.6. Конфігурація

`Ehealth__Mode=MedLinkQueue`. Решта параметрів ЄСОЗ (`Proxy:*`, токени) у цьому режимі не потрібні. `GET /ehealth/session` у цьому режимі повертає `mode: "MEDLINK_QUEUE"`, `simulated: false`, `hasAccessToken: true` (вхід в ЄСОЗ веде MedLink). Синхронні виклики ЄСОЗ (пошук е-направлення, створення персони) в цьому режимі недоступні: відповідь 409 з кодом `EHEALTH_VIA_MEDLINK`.

### 19.7. ЛІС як модуль MedLink: спільна база (`Lab:MedLink:Enabled=true`, 01.12.2026)

- **Спільна база.** `Lab__MedLink__Enabled=true` без `Lab__MedLink__ConnectionString`: таблиці MedLink (`cmn_person`, `org_employee`, `org_organization`, `org_department`, `sys_profile`, `sys_user_profile`, `ehd_organization`, `ehd_employee`, `ehe_service_catalog_service`, `org_organization_service`) читаються з тієї ж бази ЛІС, схема `public`. Окрема база МІС лишається як варіант: тоді рядок підключення (роль лише з `SELECT`), а запис пацієнтів і співробітників у ЛІС блокується (409 `MIS_OWNED`).
- **Пацієнт.** У спільній базі картка пацієнта MedLink — `ord_patient` (дзеркало `mis_patient_card` з тим самим `id`, на неї посилаються направлення й висновки). Реєстрація пацієнта в ЛІС дозволена. `GET medlink/patients?q=` шукає в `ord_patient` організації, `POST medlink/patients/{cardId}/import` повертає наявну картку без копіювання.
- **Вхід і ролі.** Ланцюжок: `sub` identity → `cmn_person.user_id` → `org_employee` (організації, підключені до ЛІС) → `sys_user_profile` → `sys_profile.caption`. Роль ЛІС: профіль лабораторії (назва однієї з 16 ролей) — своя роль; профіль MedLink — за `Lab:MedLink:ProfileRoles` (типова таблиця в `appsettings.json`: адміністратори → `LAB_ADMIN`, головний лікар → `LAB_HEAD`, медичний координатор → `QUALITY_MANAGER`, спеціаліст/сімейний лікар → `LAB_DOCTOR`, мед адмін → `SENIOR_NURSE`, асистент → `PHLEBOTOMIST`, реєстратура → `REGISTRAR`); жодного збігу — `Lab:MedLink:DefaultLabRole`. Профілі, додані в MedLink, доповнюють ролі наявного співробітника при наступному вході; ручні ролі ЛІС не знімаються.
- **Статус.** `GET medlink/status` → `{enabled, shared, organizationId}`.
- **Стенд.** `tools/deploy/lab-v2-medlink-shared.sh` (SQL `lab-v2-medlink-shared.sql`, ідемпотентно): профілі MedLink у `sys_profile`, призначення їх працівникам лабораторії за роллю, `ehd_organization` з юрособою з налаштувань організації, архів подій МІС «снято: демо-очистка» (`record_state=4`).

### 19.8. Каталог послуг: коди національного каталогу eHealth

Інтервенції ЛІС мають коди послуг національного каталогу eHealth (`A34011` клінічний аналіз крові, `A34012` біохімія, `B34029` коагулограма, `A35002` загальний аналіз сечі, `LAB400` гістопатологія тощо; повний перелік — `db/seed/mis_catalog.json`, поле `ehealthId` — ідентифікатор послуги в ЄСОЗ). Ті самі послуги засіваються в `ehe_service_catalog_service` (`code`, `ehealth_id`, категорія `laboratory_procedure`), звідки словник інтервенцій синхронізується як із каталогу MedLink. Версія джерела — `ehealth-2026.10`. Коди `DEMO-LAB-*`/`DEMO-PATH-*` більше не використовуються: у направленнях МІС (`items[].interventionCode`) передається код eHealth.

### 19.9. Підпис КЕП у браузері

`POST orders/{id}/ehealth/mock-sign` існує лише в режимах імітації (`Mock`, `Replay`); в інших режимах — 404. Панель «ЄСОЗ: діагностичний звіт» підписує пакет ключем користувача в браузері так само, як пакетний підпис: вибір ключа (файл, токен, віджет) → `signBatchData` над байтами `submission.package` з відповіді `prepare`/`annul/prepare` → `submit`/`annul` з `signedData` і `signer {drfo, name, certSerial}` із сертифіката. Способи «Хмарний КЕП» і «Дія.Підпис» не підключено: поза імітацією їх немає в переліку способів підпису.

### 19.10. Події ЛІС→МІС і направлення з МІС

- **Адреса приймача** `MisDelivery:Url` перевіряється перед кожною відправкою, як вебхуки звітів: лише `https` (`MisDelivery:AllowHttp=true` дозволяє `http`), без логіна й пароля в адресі, без адрес loopback, приватних і службових мереж після DNS-резолву. Порушення — подія в `FAILED` з поясненням, запит не надсилається. Приймач у внутрішній мережі (МІС у тій самій docker-мережі) — `MisDelivery:AllowInternal=true`.
- **Секрет перевірки бланків** `Lab:VerifySecret` обов'язковий: запасного значення немає, без секрету підпис посилань не формується.
- **Архів.** Події з `record_state≠2` у журналі `GET mis-events` і лічильниках `mis-events/status` не показуються.
- **Направлення з МІС** — `POST /mis/referrals` (розд. 9). MedLink викликає його від імені технічного користувача: окремий користувач identity, прив'язаний (`cmn_person.user_id`) до співробітника організації з профілем «Працівник реєстратури (eHealth вторинки)» або роллю `REGISTRAR`. Токен — звичайний токен identity цього користувача; профіль обирається один раз `POST /api/account/authenticate/`. Права перевіряються так само, як для людини (операція реєстрації направлень МІС), дії записуються в журнал аудиту від цього співробітника. Окремої схеми `client_credentials` без користувача ЛІС не приймає.

## 20. Зовнішні сервіси та їх емулятор (потік FX-ext; 01.12.2026; міграція `0044_ext_integration_exchange`)

ЛІС працює із зовнішніми сервісами справжніми HTTP-клієнтами за адресами й ключами з конфігурації. Гілок «мок/демо» в коді ЛІС немає: на стенді адреси вказують на емулятор `tools/MedLink.ExternalSandbox` (окремий процес, `127.0.0.1:5195`), для реального провайдера змінюється лише конфігурація. Коли сервіс не налаштовано, дія відповідає `409 INTEGRATION_NOT_CONFIGURED` («… не налаштовано. Зверніться до адміністратора.»), а екран кнопку не показує.

### 20.1. Конфігурація ЛІС (секрети — лише змінними середовища)

| Ключ | Призначення |
|---|---|
| `Lab:Cash:Pos:Provider=ACQUIRING`, `BaseUrl`, `ApiKey`, `CallbackSecret`, `CallbackBaseUrl`, `Registers:{код каси}` або `TerminalId`, `StatusPollSeconds`, `MaxWaitSeconds` | Еквайр і POS-термінали кас |
| `Lab:Cash:Fiscal:BaseUrl`, `LicenseKey` або `Registers:{код каси}`, `CashierPinCode` (або `CashierLogin`/`CashierPassword`), `PollAttempts`, `PollDelayMs` | ПРРО за протоколом Checkbox (реєстратор `CHECKBOX` у картці каси) |
| `Lab:Integrations:Insurance:Insurers:{код платника}:BaseUrl`, `ClientToken`; `Default` | Страхові (API `/v1`) |
| `Lab:Integrations:Accounting:BaseUrl`, `ApiKey`, `Format` (`XML`/`CSV`), `OrganizationEdrpou` | Бухгалтерія (BAS/1С) |
| `Lab:Integrations:PollIntervalSeconds`, `TimeoutSeconds`, `WorkerEnabled` | Фоновий обробник рішень страхової, актів і проведень |
| `Ehealth:Mode=MedLinkProxy`, `Ehealth:Proxy:BaseUrl` | ЄСОЗ через проксі MedLink (емулятор: `…/ehealth/`); режим `MedLinkQueue` — шлюз емулятора читає `ehe_outbox` (розд. 19) |
| `MisDelivery:Mode=Webhook`, `Url`, `Secret` | Події ЛІС → МІС (емулятор: `/mis/events`) |

Перелік змінних для стенду без значень — `tools/deploy/external-sandbox/lis-integrations.env.example`.

### 20.2. Ендпоїнти ЛІС

| Метод і шлях | Право | Опис |
|---|---|---|
| `GET integrations/status` | — | `{payment:{configured, terminalRegisters[]}, prro:{configured}, insurance:{configured, payers[]}, accounting:{configured, format}}` — без адрес і ключів |
| `GET integrations/exchange?system=&entityType=&entityId=&take=` | `CashRead` | Журнал обміну `lab_integration_exchange` |
| `POST orders/{id}/payments` `{registerId, amount, method: CARD}` | `PaymentAdd` | Оплата карткою на терміналі каси (без `terminalAuthCode`, якщо підключено термінал): провайдер підтверджує списання, після чого оплата `CARD` реєструється у відкритій зміні з кодом авторизації, RRN і маскою картки. Відмова — `409 TERMINAL_DECLINED`, тайм-аут — `409 TERMINAL_TIMEOUT`, без зміни — `409 NO_OPEN_SHIFT` |
| `POST patients/{patientId}/insurances/{insuranceId}/check` | `PatientInsurancesEdit` | Перевірка поліса у страховій: `{status: VALID|EXPIRED|BLOCKED|NOT_FOUND, statusLabel, programName, validFrom, validTo, franchiseAmount, checkedAt, error}` |
| `GET patients/{patientId}/insurances/checks` | — | Останні перевірки полісів пацієнта |
| `POST preauths/{id}/send-to-insurer` | `PreauthCreate` | Гарантійний запит у страхову (поліс — з запиту або чинний поліс пацієнта цієї програми). `{preauth, exchange}` |
| `POST preauths/{id}/sync-insurer` | `PreauthRead` | Дочитати рішення: `APPROVED` → погодження (номер листа, строк, погоджені послуги, франшиза в примітці), `REJECTED` → відмова з причиною |
| `POST invoices/{id}/registry`, `POST invoices/{id}/registry/sync` | `InvoiceIssue` | Реєстр наданих послуг за рахунком і акт страхової (номер акта, прийнята сума, спірні рядки) |
| `GET finance/exports/{id}/file?format=XML|CSV` | `CashRead` | Пакет для бухгалтерії (XML `urn:medlink:lis:accounting-exchange:1.0` або CSV `doc_type;number;date;amount;counterparty;method`) |
| `POST finance/exports/{id}/send` | `FinanceExportMarkSent` | Надіслати пакет: `READY → SENT`, `externalRef` = ідентифікатор пакета бухгалтерії |
| `POST finance/exports/{id}/sync` | `FinanceExportConfirm` | Проведено в бухгалтерії → `CONFIRMED` (номер журналу операцій у журналі обміну) |
| `POST integrations/callbacks/payments/{tenantId}` | анонімно, підпис | Callback еквайра: `X-Timestamp`, `X-Signature: sha256=<hex HMAC-SHA256(secret, "{timestamp}.{body}")>`, вікно ±300 с; інакше 401 |

Фонові переходи (рішення страхової, акти, проведення) виконує `ExternalExchangeWorker` кожні `Lab:Integrations:PollIntervalSeconds` с.

### 20.3. Таблиця `lab_integration_exchange` (RLS `tenant_isolation`)

`id`, `tenant_id`, `system` (`PAYMENT|PRRO|INSURANCE|ACCOUNTING`), `operation` (`POS_PURCHASE|POS_REFUND|PAYMENT_CALLBACK|FISCAL_SALE|FISCAL_RETURN|Z_REPORT|POLICY_CHECK|GUARANTEE|REGISTRY|ACCOUNTING_PACKAGE`), `entity_type`, `entity_id`, `external_id`, `external_ref`, `status` (`PENDING|DONE|FAILED`), `result_code`, `result_text`, `amount`, `request_json`, `response_json`, `attempts`, `next_check_at`, `completed_at` + аудит-колонки evomis. Секрети й `signed_data` у журнал не пишуться.

### 20.4. Емулятор `tools/MedLink.ExternalSandbox`

| Префікс | Протокол |
|---|---|
| `/pay/api/v1` | Еквайр: `POST payments` (`amount` у копійках, `terminalId`, `webHookUrl`; `X-Token`), `GET payments/{id}`, `POST payments/{id}/cancel` (скасування або повернення), `GET terminals`; callback із підписом. Сума з копійками `.13` — відмова банку (код 59) |
| `/prro/api/v1` | Checkbox: `cashier/signinPinCode`, `cashier/shift`, `shifts`, `shifts/{id}`, `shifts/close` (Z-звіт), `receipts/sell` (ідемпотентно за `id`), `receipts/{id}`, `reports` |
| `/ehealth` | Проксі MedLink до ЄСОЗ preprod: заголовки `ClientId`/`UserId`, конверт `{data, meta}`, помилки `HasException/EhealthResponse`, job `/Jobs/{id}`; е-направлення, пакет DiagnosticReport (CAdES), зразки, персони |
| `/mis` | МІС лікарні — розд. 20.6 |
| `/insurance/v1` | `policies/check`, `guarantees` (+`/{id}/decision` `{decision: APPROVED|PARTIAL|REJECTED}` для оператора), `registries`, `registries/{id}/act`; заголовок `Client-Token` |
| `/accounting/api/v1` | `POST packages` (XML/CSV, `X-Api-Key`), `GET packages/{id}` (`RECEIVED → POSTED`, проведення 361/703, 301/333/311–361) |
| `/pbx/api/v1` | АТС: `POST calls` `{from, to, reference}`, `GET calls/{id}` (`ringing → answered|busy|no_answer|failed`); `X-Api-Key` |
| `/sandbox` | Пульт оператора — розд. 20.5 |

Шлюз черги ЄСОЗ (`Sandbox:Gateway:ConnectionString`) обробляє `ehe_outbox` за розд. 19: захоплення, `WAITING_JOB` з `job_id`, `DONE`/`FAILED` (`VALIDATION`, `CONFLICT`, `AUTH`, `CONFIG`, `JOB_FAILED`) і `DEAD` після вичерпання спроб. Розгортання: `tools/deploy/external-sandbox/` (systemd-одиниця, `install-external-sandbox.sh`, приклади env, `external-sandbox.nginx.conf`).

### 20.5. Платформа стендів: сценарії, журнал, пульт (WP-3, 05.12.2026)

Кожна система — модуль (`ISandboxModule`: код = перший сегмент шляху, операції, магічні значення, маршрути API, дії оператора, фоновий прохід). Модулі: `pay`, `prro`, `ehealth`, `mis`, `insurance`, `accounting`, `pbx`.

**Сценарії відповіді.** Для кожного вхідного запиту до API модуля визначаються модуль і операція (напр. `pay/payments.create`, `ehealth/jobs.poll`, `mis/events`), потім рішення: заголовок запиту `X-Sandbox-Scenario` → разові правила → режим модуля.

| Результат | Поведінка |
|---|---|
| `ok` | Щасливий шлях |
| `slow` | Відповідь із затримкою `delayMs` (не більше `Sandbox:MaxDelaySeconds`) |
| `reject` | Бізнес-відмова: у форматі протоколу системи (банк — `payment_rejected`, МІС — 422 без підтвердження) або загальна 422 |
| `partial` | Часткова відповідь (страхова — погоджено частину послуг; callback банку — дублікат; МІС — 202 без номера підтвердження) |
| `error` | Помилка сервісу (`http`, типово 500) у форматі протоколу системи |
| `down` | 503 «сервіс недоступний» |
| `timeout` | Запит утримується `Sandbox:TimeoutHoldSeconds` (типово 120 с), потім 504 — клієнт ЛІС відпадає за власним тайм-аутом |

Режими модуля: `auto` (щасливий шлях), `manual` (асинхронні рішення чекають на оператора), `down`, `slow` (`delayMs`), `timeout`, `flaky` (`flakyPercent` відповідей — 503). Разове правило `{op ("*" — будь-яка), outcome, count (0 або порожньо — постійне), delayMs, http, message}` застосовується до наступних `count` запитів операції. Асинхронні операції (термінал і callback банку, job ЄСОЗ, рішення страхової, обробка реєстру, проведення в бухгалтерії, дзвінок АТС) отримують сценарій під час створення об'єкта: `reject` → відмова (банк — код 59, ЄСОЗ — job `failed` 422 зі скасуванням побічних ефектів, страхова — `REJECTED`/`EXPERT_REJECTED`, бухгалтерія — `REJECTED` з причиною), `error` → збій обробки, `manual`/`timeout` → об'єкт чекає дії оператора в пульті. Стан сценаріїв зберігається разом зі станом стендів.

**Журнал обміну.** Кожен вхідний (IN) і вихідний (OUT — callback, події, направлення, вхід сервісного акаунта) обмін: час, напрям, модуль, операція, метод, шлях, організація (`X-MedLink-Tenant-Id`), кореляція (`X-MedLink-Exchange-Id` → `X-Request-Id` → `X-Correlation-Id` → `X-MedLink-Event-Id` → `Idempotency-Key`; вихідним запитам пісочниця додає `X-Request-Id`), код, тривалість, тіла (секрети, `signed_data`, паролі й токени маскуються; тіло до `Sandbox:JournalBodyLimit` символів), сценарій, джерело. Зберігається в окремій базі PostgreSQL `Sandbox:Database:ConnectionString` (типово `medlink_sandbox`; база й таблиці `sbx_exchange`, `sbx_state` створюються під час запуску; термін — `RetentionDays`, типово 30 діб). Без бази — кільцевий буфер у пам'яті (`JournalSize`) і стан у файлі `StateFile`; недоступна база не зупиняє стенди (`/health`: `databaseError`).

**Пульт** `/sandbox/` (за nginx — `/lab-v2/sandbox/`, `Sandbox:PathBase=/lab-v2`; усі посилання будуються від префікса, API модулів лишаються доступними і без префікса). Вхід — ключ `Sandbox:OperatorKey` (сторінка входу → cookie `sbx_operator`; для автоматики — заголовок `X-Sandbox-Operator-Key`); без ключа пульт відкритий. Сторінки: огляд систем зі станом режимів, сторінка системи (стан, дії «зовнішньої сторони», режим, разові правила, підказки асинхронних операцій і магічних значень, журнал системи), журнал обміну з фільтрами (система, напрям, текст, кореляція, лише помилки) і перегляд обміну з тілами.

| Метод і шлях (від `/sandbox`) | Опис |
|---|---|
| `GET api/journal?module=&direction=&q=&corr=&errors=&take=&before=` | Журнал (новіші першими) |
| `GET api/journal/{id}` | Один обмін з тілами |
| `GET api/scenarios` | Режими, правила й операції всіх модулів |
| `POST api/{module}/mode` `{mode, delayMs, flakyPercent}` | Режим модуля |
| `POST api/{module}/next` `{op, outcome, count, delayMs, http, message}` | Разове/постійне правило |
| `POST api/{module}/reset`, `DELETE api/rules/{id}` | Скидання сценаріїв модуля, видалення правила |
| `POST actions/reset`, `POST actions/journal-clear` | Скидання стану стендів, очищення журналу |

### 20.6. МІС лікарні (`/mis`, WP-4, 05.12.2026)

МІС працює з ЛІС як окрема система через вхідний API ЛІС (розд. 21) — без токена користувача.

**Доступ до ЛІС** (`Sandbox:Mis:LisAuth`, для кількох організацій — `Sandbox:Mis:Organizations[{Code, Name, TenantId, LisBaseUrl, PatientId, LisAuth}]`): `Mode=StandLogin` — службовий співробітник `EmployeeId` входить через `POST api/stand/login` (ЛІС: `Stand:LoginEnabled=true`) і відкриває сесію `POST api/account/try-authenticate/`; токен (12 год) оновлюється за `RefreshBeforeMinutes` до закінчення і повторно після 401 від ЛІС. `Mode=ClientCredentials` — `TokenUrl`, `ClientId`, `ClientSecret`, `Scope` сервера ідентифікації. `Mode=Token` (`Token` або застарілий `LisAccessToken`) — статичний токен. Роль службового співробітника — `LAB_DOCTOR` (права `MisReferralCreate`, `MisReferralCancel`, `MisServiceCatalogRead`). Заголовок `Authorization` запиту від пульту показу ЛІС має перевагу (і нікуди не записується).

| Метод і шлях | Опис |
|---|---|
| `POST /mis/events` | Приймач подій ЛІС (MisDelivery): перевірка `X-MedLink-Signature = sha256=HMAC(secret, "{X-MedLink-Timestamp}.{body}")`, вікно `TimestampToleranceSeconds`. 200 `{received, duplicate, ackId}` (повтор того самого `X-MedLink-Event-Id` — той самий `ackId`); 401 — підпис. Подія зв'язується з направленням МІС (`misReferralId`, `orderId`, виконання розкладу): остання подія, час результатів. Збої приймача — сценарії операції `events` (503/500 → ЛІС повторює з паузою; 422 → доставка `FAILED`; 202 без підтвердження; 504 після утримання) |
| `GET /mis/events?take=` | Отримані події з тілами |
| `POST /mis/referrals/send?template=N` | Направлення в ЛІС `POST api/v1/lab/mis/referrals`. Тіло (необов'язкове): `{org, patientId, referralNumber, context, source, department, ward, bed, doctorName, priority, clinicalNotes, items[{interventionCode, indicators[]}], serviceCodes[], serviceCount, schedule{firstAt, intervalHours, count}}`. `items` або `template` — як задано; `serviceCodes` — послуги каталогу організації з типовими показниками (FIXED — усі; інакше обов'язкові й типові, не менше `minSelected`, разом зі складовими `dependsOn`); без послуг — випадкові послуги каталогу (`ServicesPerReferral`), контур стаціонар/поліклініка (`InpatientPercent`), відділення й лікар з переліків, CITO (`CitoPercent`). Відповідь — запис відправки `{misReferralId, number, kind, org, status (код ЛІС), orderId, orderNumber, scheduleId, patientId, services[], error, failure}`: 200 — прийнято; 409 — не прийнято (`CONFIG`, `LIS_REJECTED` — причина в `error`); 502 — ЛІС не відповідає (`LIS_UNAVAILABLE`) |
| `POST /mis/referrals/{misReferralId}/cancel` `{reason}` | Лікар скасував: направлення — `POST api/v1/lab/mis/referrals/{id}/cancel`, рядок листа призначень — `POST api/v1/lab/mis/schedules/{id}/cancel {reason, cancelOrders: true}`. 200 — скасовано; 409 — ЛІС відмовила (дослідження в роботі, `cancelError`); 502 — ЛІС недоступна |
| `POST /mis/prescriptions/send` `{org, department, date, hour, days, patients, patientIds[], serviceCodes[]}` | Лист призначень стаціонару: для кожного пацієнта — призначення з розкладом (`context=INPATIENT`, перше виконання `date` о `hour` за Києвом, кожні 24 год, `days` разів; типово завтра, `Prescriptions:Hour=6`, `Days=3`, `Patients=3`). Відповідь `{id, number, department, firstAt, days, misReferralIds[], accepted, failed}` |
| `POST /mis/referrals/produce?count=&org=` | Потік випадкових направлень з каталогу (для «денного режисера»); `AutoSendMinutes` — те саме у фоні, у години `AutoSendHours` (`07-19`), організації по черзі |
| `GET /mis/sent`, `GET /mis/sheets`, `GET /mis/catalog?org=&refresh=` | Надіслані направлення, листи призначень, каталог організації (кешується `CatalogCacheMinutes`, перевіряється `If-None-Match`) |

Пульт `/sandbox/mis`: доступ до ЛІС за організаціями («Перевірити доступ» — вхід і завантаження каталогу), форма «Лікар призначив» (організація, контур, відділення, лікар, пацієнт, CITO, послуги каталогу) — «Надіслати направлення» і «Випадкові направлення», форма «Лист призначень», таблиця надісланих з відповіддю й подіями ЛІС і кнопкою «Скасувати», листи призначень, отримані події з тілом і відповіддю МІС.

### 20.7. Сценарії відмов фінансових модулів і АТС (WP-6, 05.12.2026)

| Система | Що відтворюється | Як |
|---|---|---|
| Банк і POS (`/pay`) | Термінал «зайнятий» (409 `terminal_busy`) або «немає зв'язку» (503 `terminal_offline`) | Перемикач стану термінала в пульті (`GET /pay/api/v1/terminals` повертає `status`); копійки `.99` — 409 |
| | Картку не прикладають | Сценарій `terminal` «без відповіді» / «рішення оператора»; через `Pay:TerminalTimeoutSeconds` (180) — `failure`, `errCode=TO`. ЛІС сама скасовує платіж після `Lab:Cash:Pos:MaxWaitSeconds` |
| | Відмова повернення | Сценарій `payments.cancel` «відмова» або сума з копійками `.77` — 422 `refund_rejected` (код 57) |
| | Повтор і дублікат callback, недоставлений callback | Кнопки «Повторити callback» / «Дублікат callback» біля платежу; сценарій `callback` (відмова/помилка — не доставляється, частково — дублікат). ЛІС журналює кожен callback (`PAYMENT_CALLBACK`), стан оплати не змінюється |
| ПРРО (`/prro`) | ДПС недоступна | Перемикач «ДПС недоступна»: чек приймається зі `status=CREATED`, `is_offline=true` (у ЛІС — `PENDING`), Z-звіт — 503; «Відновити зв'язок» фіскалізує офлайн-чеки (той самий `id`, повторний `receipts/sell` повертає `DONE`). Сценарій `receipts.sell` «частково» — один офлайн-чек, фіскалізується через `Prro:OfflineDelaySeconds` |
| | Зміна понад 24 год | `Prro:MaxShiftHours` (24): чек у такій зміні — 400 «Зміна №N триває понад 24 год — закрийте її (Z-звіт)». Кнопки «Закрити примусово» (Z-звіт) і «Зсунути на добу» (для перевірки) |
| Страхова (`/insurance`) | Погодження частини послуг | Форма біля гарантійного листа: позначені послуги `approved=true`, решта `false`, `reasonCode=PARTIALLY_APPROVED`, причина; `approvedAmount` — сума погоджених. Нічого не позначено — `REJECTED SERVICE_NOT_COVERED` |
| | Спір по рядку реєстру | Кнопка «Оскаржити» біля рядка реєстру `RECEIVED` (повторно — «Зняти спір»): рядок не входить в акт, реєстр `PARTIALLY_ACCEPTED`, `disputedLines[{lineId, reasonCode=SERVICE_DISPUTED, reasonText}]` |
| Бухгалтерія (`/accounting`) | Контрагента не знайдено | Код контрагента з префіксом `UNKNOWN` або з `Accounting:UnknownCounterparties`, сценарій `post` «відмова», кнопка «Контрагента не знайдено» — `REJECTED`, `errors[]` з кодом контрагента |
| | Повернуто після проведення | Кнопка «Повернути після проведення» біля `POSTED`: `status=REJECTED`, `journalNumber=null`, `errors[]` «Повернуто на доопрацювання після проведення (ЖО-… сторновано): причина». ЛІС опитує пакет лише до першого кінцевого стану — повернення після `POSTED` ЛІС не бачить (див. відкриті питання) |
| АТС (`/pbx`) | Зайнято, не відповідає, збій лінії | Сценарій `call` (відмова — `busy`, без відповіді — `no_answer`, помилка — `failed`); у режимі «рішення оператора» дзвінок `ringing`, доки оператор не натисне «Відповісти» / «Зайнято» / «Не бере слухавку» / «Збій лінії» (не довше `RingSeconds × 10`, далі `no_answer`) |

**ЛІС: стан дзвінка АТС.** `GET api/v1/lab/calls/{id}/status` (право `PanicCallCreate`) — для дзвінка `PBX` з `pbxCallId`, поки стан не кінцевий, ЛІС читає `GET {Lab:Integrations:Pbx:BaseUrl}/calls/{pbxCallId}` (`X-Api-Key`) і зберігає `pbxStatus`. Відповідь `{call, final, pbxError}`: `final=true` для `answered | busy | no_answer | failed | completed` і для дзвінків `TEL`; збій АТС не змінює запис — лише `pbxError`.

### 20.8. Повідомлення пацієнтам і пошта (`/notify`, WP-7, 05.12.2026)

API сумісні з клієнтами ЛІС (`TurboSmsProvider`, `ViberBotProvider`, `TelegramBotProvider`, `ImapMailInbox`); у ЛІС змінюються лише адреси й ключі.

| Метод і шлях | Опис |
|---|---|
| `POST /notify/turbosms/message/send.json` | TurboSMS v2, `Authorization: Bearer {Notify:TurboSmsToken}`. Тіло `{recipients[], sms|viber{sender, text}}`. Відповідь `{response_code: 800, response_status, response_result[{phone, response_code: 0, message_id, response_status}]}`. Номер не `380XXXXXXXXX` або на `1111` (стоп-лист) — `406`; номер на `0000` — прийнято, потім `UNDELIVERED`. Без токена — HTTP 401, `response_code=103` |
| `POST /notify/turbosms/message/status.json` `{messages[]}` | Статус: `Sent`, `Delivered`, `Undelivered` |
| `GET|POST /notify/turbosms/user/balance.json` | Баланс |
| `POST /notify/viber/pa/send_message` | Viber REST Bot, `X-Viber-Auth-Token`. `{status: 0, message_token}`; невідомий одержувач — `status=5 receiverNotRegistered`; відписався — `6 receiverNotSubscribed`; невірний токен — `2` |
| `POST /notify/viber/pa/set_webhook`, `get_account_info` | Адреса вебхука ЛІС (інакше `{LisBaseUrl}/api/v1/lab/notify/viber/webhook`), кількість підписників |
| `POST /notify/telegram/bot{token}/sendMessage` | Telegram Bot API (JSON, форма або query). `{ok: true, result{message_id, chat, from, date, text}}`; невідомий чат — 400 «Bad Request: chat not found»; бота заблоковано (/stop) — 403 «Forbidden: bot was blocked by the user»; невірний токен — 401. Також `getMe`, `setWebhook{url, secret_token}`, `deleteWebhook`, `getWebhookInfo`. Токен у шляху в журнал не пишеться (`/bot***/`) |

Доставка: вихідне повідомлення `ACCEPTED` → `DELIVERED` / `UNDELIVERED` через `Notify:DeliverySeconds`; сценарій `delivery` (відмова/помилка — `UNDELIVERED`; рішення оператора — кнопки «Доставлено» / «Не доставлено»). Сценарії `turbosms.send`, `viber.send`, `telegram.send` — відмова у форматі провайдера, недоступність — 503 (ЛІС класифікує як тимчасову помилку).

Дії пацієнта (пульт `/sandbox/notify`): «Підключити бота» (посилання з кабінету `t.me/…?start=КОД`, `viber://pa?…&context=КОД` або код) → Telegram-оновлення `/start КОД` з `X-Telegram-Bot-Api-Secret-Token` (`Notify:TelegramWebhookSecret` або `secret_token` з `setWebhook`) у `POST api/v1/lab/notify/telegram/webhook`; Viber `conversation_started` з `context` і підписом `X-Viber-Content-Signature = hex(HMAC-SHA256(body, ViberToken))` у `POST api/v1/lab/notify/viber/webhook` (привітання з відповіді ЛІС потрапляє в стрічку). «Надіслати боту» — `message`; «/stop» / «Відписатися» — `/stop` / `unsubscribed`. Стрічка «Телефон пацієнта» — усі вихідні й вхідні повідомлення зі статусами.

**IMAP** (`Notify:Imap`, `Enabled`, `Host=127.0.0.1`, `Port=1143`, `User`, `Password`, без TLS): мінімальний IMAP4rev1 — `CAPABILITY`, `LOGIN`, `LIST`, `SELECT/EXAMINE`, `STATUS`, `[UID] SEARCH (ALL|UNSEEN|SEEN)`, `[UID] FETCH (UID FLAGS RFC822.SIZE INTERNALDATE BODY[] BODY.PEEK[])`, `[UID] STORE ±FLAGS[.SILENT]`, `NOOP`, `CLOSE`, `LOGOUT`. Лист кладеться формою «Надіслати лист у скриньку» (відправник, тема, текст, вкладення до 5 МБ; MIME UTF-8, ім'я файлу за RFC 2231). У ЛІС: `Lab__Mail__Imap__Host/Port/User/Password`, `Lab__Mail__Imap__UseSsl=false`. Альтернатива — контейнер GreenMail (IMAP 3143) з тими самими змінними ЛІС.

## 21. HL7 FHIR R4 і екран «Інтеграції» (потік FX-fhir, 01.12.2026; міграція `0045_fhir_integrations`)

ЛІС — самостійна система, що інтегрується з будь-якою МІС через REST та/або HL7 FHIR R4. Бібліотека — Firely SDK `Hl7.Fhir.R4` 6.8.0 (BSD-3, .NET 8). Код — `Controllers/Fhir`, `Services/Fhir`.

**Адреса:** `{Lab:PublicBaseUrl}/fhir/r4` (або `Lab:Fhir:PublicBaseUrl`). Формат — `application/fhir+json`; помилки — `OperationOutcome` з кодом HTTP (400 структура/валідація SDK, 401 ключ, 404, 409, 422 бізнес-правило).

**Доступ:** ключ клієнта інтеграції (`mlf_…`, у БД лише SHA-256 у `lab_partner_access`, kind `FHIR`) у заголовку `Authorization: Bearer <ключ>` або `X-MedLink-Fhir-Key`. Ключ FHIR не відкриває портали партнерів, і навпаки. Область даних клієнта: `OWN` — лише замовлення, створені його ServiceRequest; `ALL` — усі замовлення лабораторії. Анонімні замовлення й конфіденційні показники (без дозволу передачі) не видаються. Кожне звернення — у журнал аудиту (`FHIR_CALL` / `FHIR_DENIED`: клієнт, метод, шлях, код; без ПІБ).

| Ресурс | Операції | Пошук |
|---|---|---|
| `metadata` | CapabilityStatement (без ключа) | — |
| `Patient` | read, search | `_id`, `identifier` (РНОКПП `http://e-health.gov.ua/fhir/sid/rnokpp`, ідентифікатор ЛІС, ідентифікатори МІС), `family`, `birthdate` |
| `Practitioner`, `Organization` | read | — |
| `ServiceRequest` | read, search, create, update (лише `status=revoked`) | `identifier`, `subject`, `status`, `_lastUpdated` |
| `[base]` POST | transaction Bundle (Patient + ServiceRequest[] + Practitioner) | — |
| `Specimen` | search (штрихкод — `identifier` `…/sid/barcode`) | `subject`, `identifier`, `based-on` |
| `Observation` | read, search (UCUM, референтні інтервали, інтерпретація H/L/HH/LL) | `subject`, `based-on`, `code`, `category`, `_lastUpdated` |
| `DiagnosticReport` | read, search (PDF — `presentedForm.url` → `Binary/{id}`) | `_id`, `subject`, `based-on`, `status`, `_lastUpdated`, `_include=DiagnosticReport:result` |
| `Binary/{id}` | PDF бланка; з `Accept: application/fhir+json` — ресурс Binary | — |
| `ObservationDefinition`, `ActivityDefinition` | каталог показників і профілів | `code`, `name` |
| `Subscription` | create, read, search, delete (вимкнення) | `status` |

Пагінація: `_count` (типово 20, максимум 100), `_page`; Bundle `searchset` з `total` і посиланнями `self/first/previous/next/last`.

**Прийом замовлення.** `ServiceRequest.identifier` обов'язковий — ключ ідемпотентності в межах клієнта: повторна передача повертає `200` з тим самим ресурсом без нового замовлення. Код дослідження — `https://medlink.ua/fhir/lis/CodeSystem/lab-test` / `lab-profile`, LOINC або код послуги ЄСОЗ (`http://e-health.gov.ua/fhir/CodeSystem/services`). Пацієнт зіставляється: ідентифікатор ЛІС → РНОКПП → інші ідентифікатори → ПІБ + дата народження; інакше створюється. Одне замовлення ЛІС на пацієнта й `requisition`. `status=revoked` (у Bundle або `PUT ServiceRequest/{id}`) скасовує ще не розпочаті дослідження (розпочаті — 409). Замовлення створюються через ту саму реєстрацію (`OrderService`), платник — з налаштувань клієнта.

```json
{ "resourceType": "Bundle", "type": "transaction", "entry": [
  { "fullUrl": "urn:uuid:7d1c…", "request": { "method": "POST", "url": "Patient" },
    "resource": { "resourceType": "Patient", "identifier": [{ "system": "http://e-health.gov.ua/fhir/sid/rnokpp", "value": "3012345678" }],
      "name": [{ "family": "Петренко", "given": ["Олена"] }], "gender": "female", "birthDate": "1980-03-04" } },
  { "fullUrl": "urn:uuid:a51e…", "request": { "method": "POST", "url": "ServiceRequest" },
    "resource": { "resourceType": "ServiceRequest", "status": "active", "intent": "order",
      "identifier": [{ "system": "http://mis.example/sid/sr", "value": "SR-2026-0001" }],
      "requisition": { "system": "http://mis.example/sid/referral", "value": "E-0001" },
      "code": { "coding": [{ "system": "https://medlink.ua/fhir/lis/CodeSystem/lab-test", "code": "GLU" }] },
      "subject": { "reference": "urn:uuid:7d1c…" } } } ] }
```

Відповідь — Bundle `transaction-response`: для кожного ServiceRequest `201 Created` (або `200 OK` при повторі) і `location` `ServiceRequest/{id}/_history/1`; ServiceRequest містить номер замовлення ЛІС (`…/sid/order-number`).

**Замовлення, створені в ЛІС** (реєстратура, МІС через REST — без FHIR ServiceRequest), клієнт з областю `ALL` бачить як один ServiceRequest на замовлення: `id` = id замовлення, `identifier` = `…/sid/order-number|{номер}`, `code` — коди профілів і досліджень поза профілями, `priority=urgent` для CITO. Такий запит знаходиться пошуком (`identifier`, `subject`, `status`), читається `GET ServiceRequest/{id}` і працює як `based-on` для `DiagnosticReport` і `Observation` (а також у `_include=DiagnosticReport:based-on`). Клієнту `OWN` такі замовлення не видаються.

**Результати.** `DiagnosticReport` = замовлення (id = id замовлення), статус `registered` → `partial` → `final` → `corrected`; `Observation` = видане дослідження (id = id дослідження замовлення). Приклад: `GET /fhir/r4/DiagnosticReport?subject=Patient/{id}&_lastUpdated=ge2026-12-01&_include=DiagnosticReport:result`.

**Підписки FHIR (R4 rest-hook).** `POST Subscription` з `criteria` `DiagnosticReport?status=final|partial|corrected&subject=…&based-on=…`, `channel.type=rest-hook`, `channel.endpoint`, `channel.payload` (`application/fhir+json` → `PUT {endpoint}/DiagnosticReport/{id}` з ресурсом; порожньо → `POST {endpoint}` без тіла), `channel.header` (до 10, значення назовні не повертаються). Адреса перевіряється `ReportWebhookGuard` (https, без приватних і службових адрес, з'єднання на перевірену IP, без редиректів); хости МІС у локальній мережі закладу дозволяються явно `Lab:Fhir:TrustedHosts`. Доставка — черга `lab_fhir_notification` з повторами (`MaxAttempts` 8, пауза 30 с × 2ⁿ до 1 год); після вичерпання — статус підписки `error`.

```json
{ "resourceType": "Subscription", "status": "requested", "reason": "Результати в МІС", "criteria": "DiagnosticReport?status=final",
  "channel": { "type": "rest-hook", "endpoint": "https://mis.example/fhir", "payload": "application/fhir+json", "header": ["Authorization: Bearer …"] } }
```

**Вебхуки подій ЛІС** (екран «Інтеграції»). Підписка: назва, адреса (перевірка `ReportWebhookGuard`), перелік подій із 12: `RECEIVED, COLLECTED, IN_PROGRESS, RESULT_READY, RESULT_PRELIMINARY, RESULT_FINAL, RESULT_CORRECTED, RESULT_ANNULLED, CRITICAL_RESULT, SAMPLE_REJECTED, CANCELLED, COMPLETED`. Джерело — журнал подій МІС `lab_mis_event_log` (події формуються для замовлень з направлення МІС). Тіло й заголовки — як у основного вебхука МІС: `{ id, event, orderId, misReferralId, occurredAt, payload }`, `X-MedLink-Event-Id` = `Idempotency-Key`, `X-MedLink-Event`, `X-MedLink-Timestamp`, `X-MedLink-Signature: sha256=HMAC_SHA256(secret, "{timestamp}.{body}")`. Секрет (`whs_…`) показується один раз. Подія `TEST` — кнопка «Надіслати тестову подію».

**Адміністрування** (`/api/v1/lab`, права `IntegrationsRead` / `IntegrationsManage`):

| Метод | Шлях | Призначення |
|---|---|---|
| GET | `/integrations` | адреса FHIR, клієнти й ключі (лише підказка `…abcd`), підписки FHIR, вебхуки, типи подій |
| POST | `/integrations/clients` | `{ name, scope: OWN\|ALL, payerId?, days? }` → ключ (один раз) |
| PUT | `/integrations/clients/{id}` | назва, область, платник |
| POST | `/integrations/clients/{id}/rotate` | новий ключ; попередній діє ще `graceHours` (типово 24) |
| POST | `/integrations/clients/{id}/disable` | відкликати ключі, вимкнути підписки |
| POST | `/integrations/fhir-subscriptions/{id}/on\|off\|test` | керування підпискою FHIR; test — POST без тіла на адресу |
| POST/PUT/DELETE | `/integrations/webhooks[/{id}]` | `{ name, url, events[], isActive }`; створення повертає `secret` один раз |
| POST | `/integrations/webhooks/{id}/rotate-secret` | новий секрет підпису |
| POST | `/integrations/webhooks/{id}/test` | тестова подія, результат одразу |
| GET | `/integrations/deliveries?status=QUEUED\|FAILED\|DELIVERED` | журнал доставки (вебхуки й FHIR) |
| POST | `/integrations/deliveries/{WEBHOOK\|FHIR}/{id}/retry` | повтор доставки |
| GET | `/integrations/calls` | останні звернення до FHIR |

**Таблиці** (міграція `0045_fhir_integrations`, RLS за організацією): `lab_fhir_client`, `lab_fhir_service_request`, `lab_fhir_subscription`, `lab_fhir_notification`, `lab_webhook_subscription`, `lab_webhook_delivery`. **Параметри** `Lab:Fhir`: `PublicBaseUrl`, `DefaultPageSize`, `MaxPageSize`, `TrustedHosts`, `AllowHttp`, `MaxAttempts`, `BackoffBaseSeconds`, `BackoffMaxSeconds`, `PollIntervalSeconds`, `WorkerEnabled`. Приклади запитів — `docs/fhir/fhir-r4.http`.

## 22. Демо-організація ХОКЛ, масове надходження, районні лікарні, пульт показу (потік FX-hokl, 02.12.2026; без міграцій)

**Демо-організація ХОКЛ.** Окремий сідер `HoklDemoSeeder`, вмикається `Lab:Hokl:Enabled=true` (параметри: `Lab:Hokl:TenantId` — типово `0c0f1a00-0000-4000-8000-0000000000c1`, `Lab:Hokl:Days` — 90, `Lab:Hokl:OrdersPerDay` — 450, `Lab:Hokl:Seed`). Створює тенант (`tn_tenant`, `org_organization`, `org_department`/`tn_division`), 24 відділення + підрозділи лабораторії, 18 вигаданих співробітників (зокрема патологоанатомічне відділення: реєстратор PATHOLOGY_REGISTRAR, два PATHOLOGIST, HISTOTECHNICIAN; економіст — FINANCIER, епідеміолог — QUALITY_MANAGER) (`cmn_person`, `org_employee`, `id_membership`, профілі прав), 11 аналізаторів, коннектор ургентної лабораторії з картою каналів ABL800, 7 районних лікарень як платників-клінік з прайсом `OKL-DISTRICT`, склад і партії реагентів з тендерними сумами, посів `CULTURE_AST`, панель «Травма», критичні значення; далі історію за N діб (вигадані пацієнти `ord_patient`, замовлення, проби з браком і порушенням температури, результати, автоверифікація, повідомлення про критичні, нарахування районам, посіви з ізолятами й антибіотикограмою). Патоморфологія (`HoklPathologySeeder`, маркер `hokl.pathology`): 5 справ на пацієнтах історії, проведених через `PathologyService` (від нового направлення до підписаного висновку); скельця операційної справи й біопсії мають знімки з `DemoAssets/wsi` і анотації патологоанатома. Персонал, доданий після першого засівання, дозасівається. Ідемпотентний: маркери `hokl.org`, `hokl.history`, `hokl.pathology` у `lab_seed_marker`.

**Масове надходження** (права: `MassCasualtyRegister` — адміністратор, реєстратор, лаборант, лікар-лаборант, завідувач; `MassCasualtyPanelEdit` — адміністратор, завідувач):

| Метод | Шлях | Опис |
|---|---|---|
| POST | `/mass-casualty/register` | `{count?, gender?, approxAge?, victims?:[{gender:M\|F\|U, approxAge}], departmentId?, panelCode?}` → 201 `{count, items:[{patientId, temporaryNumber, caption, orderId, orderNumber, barcodes}], labelsUrl}`. До 50 тимчасових карток «Невідомий/Невідома ddMM-NN» (ідентифікатор `ord_patient_identifier.system = urn:medlink:lab:temporary-patient`), на кожну — CITO-замовлення з панеллю `PROF_TRAUMA` у відділення `EMD` |
| GET | `/mass-casualty/queue?includeClosed=` | черга тимчасових карток: етап `WAITING\|COLLECTED\|RECEIVED\|RESULTS\|DONE`, `elapsedMinutes`, лічильники показників і критичних |
| GET | `/mass-casualty/labels.pdf?orderIds=a,b&size=` | етикетки всіх проб пачкою |
| POST | `/mass-casualty/patients/{id}/identify` | `{targetPatientId}` або `{newPatient}` — злиття через `PatientMergeService`; 409 `NOT_TEMPORARY`, `TARGET_TEMPORARY` |
| GET/PUT | `/mass-casualty/panel` | склад панелі «Травма» (`{testCodes:[...]}`) |

Тимчасова картка недоступна в застосунку пацієнта (`PatientAppService.LinkedPatientAsync` повертає «не прив'язано»).

**Клініки-замовники** (раніше «Районні лікарні»; право `FinanceReportsRead`): `GET /analytics/districts?from&to` — по кожному платнику-клініці (`lab_payer.kind = CLINIC`): `clinicType` (`DISTRICT_HOSPITAL` — районна лікарня, `COMMERCIAL` — комерційна клініка, `OTHER` — інший заклад) і `clinicTypeName`, `sharePct` (частка замовлень у всіх замовленнях періоду), далі: замовлення, CITO, дослідження, завершені, проби, брак (кількість, %, основна причина), порушення температури, медіана доставки (забір→прийом), медіана від забору до результату, сума нарахувань, виставлено актів; `GET /analytics/districts/{payerId}/act?from&to&format=json|pdf|xlsx` — акт виконаних робіт (`ReportTable`: послуга, кількість, ціна, сума, разом). У відповіді також `totals.allOrders`, `totals.sharePct` і `byType[]` — `{type, name, clients, orders, amount, sharePct}` по типах клінік. Тип клініки зберігається в `lab_payer.clinic_type` (`POST/PUT /billing/payers` приймають `clinicType`; для `kind = CLINIC` без значення — `OTHER`).

**Пульт показу** (право `StandConsoleManage` — лише адміністратор; вмикається `Lab:StandConsole:Enabled=true`, інакше `GET status` → `{enabled:false}`, решта — 404): `GET /stand-console/status`, `POST /stand-console/reset` (лише для тенанта ХОКЛ: видаляє замовлення, пацієнтів і всі залежні записи тенанта за зовнішніми ключами PostgreSQL і будує історію заново), `POST /stand-console/events/mis-referral` (`{template?}`; якщо задано `Lab:StandConsole:SandboxUrl` — виклик пісочниці `POST {url}/mis/referrals/send?template=N` з тілом направлення (пацієнт тенанта, номер `НП-…`, а якщо є інтервенція `DEMO-LAB-ABG` — CITO-направлення ЕМД: гази крові, електроліти, ЗАК) і заголовком `Authorization` поточного запиту: пісочниця надсилає направлення у `POST mis/referrals` від імені адміністратора пульта, власний токен їй не потрібен; відповідь `{source:"sandbox", referralNumber, orderId, orderNumber, misReferralId, patient}`; відмова пісочниці чи ЛІС → 409 `stand-mis-referral-rejected` з причиною («МІС не передала направлення: ЛІС не прийняла доступ…», «…ЛІС відхилила «прийом направлення» (422): …»), пісочниця недоступна → 503 `stand-mis-sandbox-unavailable`; без пісочниці — `MisReferralService`), `POST /stand-console/events/analyzer-result`, `POST /stand-console/events/critical` (CITO-замовлення, забір і прийом, пакет результатів через `ConnectorService.AcceptResultsAsync` від коннектора ургентної лабораторії), `POST /stand-console/events/mass-casualty` (`{count}`).

**Підготовка стенду до запису** (`POST /stand-console/prepare`, право `StandConsoleManage`; лише ХОКЛ; повторювана, історію не скидає): видаляє тимчасові картки масового надходження й усе, що на них посилається (рекурсивно за зовнішніми ключами PostgreSQL), закриває незавершені замовлення старші за 12 год (CITO — після строку 45 хв), створює 6–9 свіжих відкритих CITO й поточні замовлення, наповнює електронну чергу й журнал відділення за сьогодні. Відповідь: `{massCardsRemoved, ordersRemoved, closed, generatedOrders, openCito, openOrders, queueTicketsToday}`.

## 23. Аналітика лабораторії: показники, антибіотикограма, епідмоніторинг, економіка тесту

| Метод | Шлях | Право | Призначення |
|---|---|---|---|
| GET | `analytics/kpi?from&to&department&customer&citoOnly` | `AnalyticsKpiView` | Дашборд «Показники лабораторії»: плитки з порівнянням із попереднім періодом (`tiles.*`, `tiles.*Prev`); `tat` — етапи (медіана/P90/норма), за відділеннями, тренд CITO у нормі 45 хв; `load` — теплова карта день тижня × година, тестів на добу за аналізаторами; `rejections` — брак проб за відділеннями й причинами, повтори за показниками; `autoVerification` — частка, тренд, причини ручної верифікації; `critical` — час від виявлення до підтвердження повідомлення (медіана, P90, ≤30 хв, гістограма); `orders` — за відділеннями, замовниками, джерелами; `qc` — відбраковки й блокування за тижнями та аналізаторами; `filters` — доступні відділення й замовники. Замовник: `ReferrerOrganizationName` → платник типу CLINIC → «Власні відділення» (`customer=own`). |
| GET | `analytics/kpi/trends?from&to&mode` | `AnalyticsKpiView` | Динаміка показників із добових агрегатів `lab_kpi_daily` (розширення `lab_stat_daily`, T-461). `mode`: `prev` (з попереднім рівним періодом), `year` (з минулим роком), `years3` (минулий і позаминулий рік). Відповідь: `current`, `baselines[]` (періоди порівняння), `coverage` (межі агрегатів), `tiles[]` (поточний період і кожен період порівняння: `orders`, `tests`, `citoOrders`, `citoInNormPct`, `avgTatMin`, `citoAvgTatMin`, `rejectedPct`, `rerunPct`), `monthly[]` (ряди «Цей рік / Минулий рік / Позаминулий рік» — 12 місяців: `testsPerDay`, `citoInNormPct`, `avgTatMin`, `days`), `weekly[]` (`tests`, `orders`, `movingAvg` за 4 тижні), `tatHistogram` (кошики по 15 хв `buckets[]{fromMin,toMin,cito,routine}`, `p50*`, `p90Cito`, `p90Routine`, `citoNormMin`), `pareto.rejects[]` і `pareto.reruns[]` (`label`, `count`, `pct`, `cumPct`), `funnel[]` (`step`: ORDERED/COLLECTED/RECEIVED/RESULTED/RELEASED, `count`, `pctOfOrders`, `avgMinFromPrevious`), `antibiogram` (`years[]`, `rows[]{organism,antibiotic,byYear[]{n,sPct}}` — ключові збудники за 12-місячними вікнами), `economics` (`windows[]`, `rows[]{group,byWindow[]{tests,revenue,avgPrice},revenueDeltaPct}`). Усі значення — суми по добових рядках у SQL. Запит лише читає агрегати й не чекає їх перебудови. Агрегати оновлює фоновий процес (FR-PERF-028): при старті й кожні 15 хв — попередня й поточна доба кожної організації; порожню таблицю він заповнює за 90 діб. Доки перший прохід не завершився, відповідь містить те, що вже є. |
| POST | `analytics/kpi/daily/rebuild?from&to` | `StatDailyRebuild` | Ідемпотентна перебудова добових агрегатів показників за період (локальні доби лабораторії) з оперативних даних; доби без замовлень не змінюються. Структура `lab_kpi_daily`: `day`, `metric` (ORD, TAT, TATN, HIST, STAGE, FUNNEL, SAMPLES, REJECT, RESULTS, RERUN, AST, ECON), `dim`, `dim2`, `cnt`, `sum_value`. |
| GET | `stock/consumption-variance?from&to` | `AnalyticsEconomicsView` | Факт проти норми за позиціями складу: `rows[]` (normativeQty, actualQty, deltaValue, deltaPct), `normativeValue`, `actualValue`, `unaccountedLoss` (невраховані втрати, грн), `lossPct`. |
| GET | `stock/cost-report` | (без змін) | Додано `controlPerRun`, `calibratorPerRun`, `normativeValue`, `actualValue`, `varianceValue`, `variancePct` у рядках і `normativeValue`, `actualValue`, `unaccountedLoss` у підсумку. Норма з позицією категорії CONTROL — на постановку ВКЯ, CALIBRATOR — на калібрування. Собівартість = (реагенти + ресурси) × (1 + частка повторів) + (ВКЯ × (реагенти + контроль) + калібрування × (реагенти + калібратор)) / пацієнтські тести. |
| GET | `microbiology/antibiogram?from&to&ward&specimen&firstIsolate=true&minN=30` | `MicrobiologyAntibiogramView` | Кумулятивна антибіотикограма: перший ізолят виду від пацієнта за період (CLSI M39), клінічно значущі ізоляти, категорії S/I/R; `cells[]` (organismCode, antibioticCode, n, s, i, r, sPct, iPct, rPct, lowN), `organisms`, `antibiotics`, `phenotypes`, `filters.wards/specimens`. Період за замовчуванням — останній рік. |
| GET | `microbiology/antibiogram/isolates?…&organismCode&antibioticCode` | `MicrobiologyAntibiogramView` | Ізоляти клітинки. |
| GET | `microbiology/antibiogram/report?…&format=pdf\|xlsx\|json` | `MicrobiologyAntibiogramView` | Річний звіт «Антибіотикограма закладу». |
| GET | `microbiology/epi-signals?status&from&to` | `EpiSignalsView` | Сигнали (`items`, `counts` за статусами, `timeline` — резистентні ізоляти за відділеннями й тижнями). |
| GET | `microbiology/epi-signals/{id}/isolates` | `EpiSignalsView` | Ізоляти сигналу. |
| POST | `microbiology/epi-signals/{id}/status` `{status, note}` | `EpiSignalsManage` | NEW → REVIEWED → CLOSED; закриття потребує висновку (400), закритий сигнал не відкривається (409 `EPI_SIGNAL_CLOSED`). |
| POST | `microbiology/epi-signals/scan` | `EpiSignalsManage` | Повторна перевірка за 90 днів → `{created, updated, notifications}`. |
| GET/PUT | `microbiology/epi-rules` | `EpiSignalsView` / `EpiSignalsManage` | Правила за фенотипами MRSA, ESBL, CRE, VRE, CR_NF: `minIsolates` (2–50, типово 3), `windowDays` (1–90, типово 14), `isActive`. |

**Правило сигналу.** Не менше N пацієнтів з ізолятом одного виду й фенотипу в одному відділенні за K днів (від пацієнта — перший ізолят; вікна не перекриваються). Перевірка запускається після кожного внесення чутливості, що дає фенотип резистентності. Кластер, усі ізоляти якого вже є в сигналі того ж ключа, не створює дубль; перетин із відкритим сигналом доповнює його. Новий сигнал — сповіщення (`EPI_SIGNAL`) співробітникам з ролями EPIDEMIOLOGIST, BACTERIOLOGIST, QUALITY_MANAGER, а за їх відсутності — керівникам лабораторії; запис аудиту `EPI_SIGNAL`.

**Таблиці (міграція `0049_fx_bi_epi_signals`):** `lab_epi_signal_rule` (phenotype unique у межах організації, min_isolates, window_days, is_active), `lab_epi_signal` (phenotype, organism_code, organism_name, ward, window_start, window_end, isolate_count, min_isolates, window_days, isolate_ids, status, detected_at, reviewed_at/by_id, closed_at/by_id, note, notified_count); RLS за `tenant_id`.

**Демо-історія** (`Lab:DemoExtended=true`, маркер `demo.analytics`): 90 діб замовлень відділень і районних лікарень, ВКЯ й калібрування, ~600 ізолятів з антибіотикограмами (кластери CRE у ВАІТ і MRSA у хірургії), норми витрат на 30 показників і списання з перевитратою 3–8 %.

## 24. Чергування, дзвінок черговому лікарю, сповіщення в системі, пагінація списку кабінету (потік R3, 02.12.2026)

Модель «співробітник — відділення — чергування»: співробітник (`org_employee`) має відділення (`department_id`), телефон (`cmn_person.phone`) і ознаку лікаря (`lab_employee_settings.is_doctor`, ознака `isDoctor` у `/dictionaries/employees` та `/context/me`); чергування — таблиця `lab_duty_shift`. Поточний черговий відділення — зміна, що містить момент «зараз».

| Метод | Шлях | Право | Призначення |
|---|---|---|---|
| GET | `/duty/current?departmentId\|orderId\|resultId` | `PanicCallCreate` | `{orderId, departmentId, departmentName, onDuty: {employeeId, fullName, phone, position, departmentId, shift, startsAt, endsAt, scheduled}\|null, doctors[]}`. `scheduled=true` — зміна з графіка; `false` — графіка немає, повернуто лікаря відділення (перший за ПІБ). Для `orderId`/`resultId` відділення береться із замовлення. |
| GET | `/duty/shifts?departmentId&from&to` | `PanicCallCreate` | Графік за період (типово 7 діб від сьогодні): `items[] {id, departmentId, departmentName, employeeId, employeeName, phone, shift, startsAt, endsAt, note}` |
| POST | `/duty/shifts` `{departmentId, employeeId, startsAt, endsAt, shift?, note?}` | `LabSettingsUpdate` | `shift` = `DAY` (типово) \| `NIGHT` \| `FULL`; `endsAt` після `startsAt`, інакше 400; аудит `CREATE lab_duty_shift` |
| DELETE | `/duty/shifts/{id}` | `LabSettingsUpdate` | М'яке видалення зміни (204) |
| POST | `/calls/dial` `{resultId?, orderId?, employeeId?, name?, phone, method?}` | `PanicCallCreate` | Початок дзвінка черговому. `method` = `TEL` (типово; набір з пристрою за посиланням `tel:`) або `PBX` (набір через АТС). Відповідь 201: `{id, resultId, orderId, calleeEmployeeId, calleeName, phone, method, startedAt, pbxCallId, pbxStatus, error, telUri}`. Час початку записується в `lab_call_attempt` і в аудит (`CALL_START`). Якщо АТС не налаштована, `method` повертається `TEL`, а `error` = «АТС не налаштовано — набір з пристрою»; збій АТС не блокує дзвінок (`pbxStatus=failed`, текст у `error`). Некоректний телефон — 400. |
| GET | `/calls/attempts?orderId&resultId&from&to` | `PanicCallCreate` | Журнал початку дзвінків `{items[]}` (до 500, нові першими) |

`POST /panic-calls` (реєстрація розмови з read-back) без змін у запиті; відповідь і `GET /panic-calls` додатково мають `callStartedAt` і `callMethod` (`TEL` \| `PBX` \| `null`), якщо до реєстрації з ЛІС набирали той самий результат протягом 6 год.

**АТС (click-to-call).** Конфігурація `Lab:Integrations:Pbx` (`BaseUrl` до `/pbx/api/v1`, `ApiKey` — заголовок `X-Api-Key`, `Extension` — внутрішній номер). Протокол АТС: `POST {BaseUrl}/calls {from, to, reference}` → 201 `{id, status: ringing, ...}`; `GET {BaseUrl}/calls/{id}` → `ringing` → `answered`. Емулятор — модуль `/pbx` у `tools/MedLink.ExternalSandbox` (`Sandbox:Pbx:ApiKey`, `RingSeconds`); перехід на реальну АТС — лише зміна адреси й ключа.

**Сповіщення в системі про критичне значення й ескалацію.** Хаб `/hubs/dispatch` (той самий SignalR-хаб табло) надсилає групі організації подію `criticalAlert` з об'єктом `{kind, alertId, orderId, orderNumber, resultId, testCode, text, recipients[]}`: `kind` = `CRITICAL` (виявлено критичне значення; `recipients` — лікар-направник і черговий лікар відділення замовлення) або `ESCALATION` (ланка ескалації; `recipients` — співробітники ланки). Порожній `recipients` — для всіх підключених співробітників. Екран показує спливаюче вікно зі звуком і кнопкою переходу до замовлення (`lab-order-card`); системне сповіщення браузера — через Notification API та service worker (`pwa-sw.js`, обробник `notificationclick`). Повідомлення не містить даних пацієнта. Подія додається до листа/SMS (черга `lab_patient_notification`), а не замінює їх. Канал `PUSH` (`NotifyChannels.Push`) — лише заділ: надсилання на мобільний застосунок підключається разом із ним і зараз не реалізовано.

**Кабінет пацієнта: список.** `GET /portal/{patientId}/orders?envelope=1&limit=N` без фільтрів `status`/`updatedSince` обмежує вибірку в БД (`limit`+1 запис), а не після завантаження всієї історії; формат відповіді не змінено. Кабінет запитує першу сторінку з 20 замовлень і дочитує за `cursor`.

**GET-запити клієнта:** при мережевій помилці, тайм-ауті або 502/503/504 повторюються до двох разів (паузи 0,7 і 1,8 с); тайм-аут показується як «Сервер відповідає повільно…», а не як недоступність API.

**Таблиці (міграція `0050_r3_duty_calls`):** `lab_duty_shift` (department_id, employee_id, starts_at, ends_at, shift, note), `lab_call_attempt` (result_id, order_id, callee_employee_id, callee_name, phone, method, started_at, started_by_id, pbx_call_id, pbx_status, error); колонки `lab_employee_settings.is_doctor`, `lab_panic_call.call_started_at`, `lab_panic_call.call_method`. Обидві нові таблиці — з RLS за `tenant_id`.
## 25. Наповнення демо-організації ХОКЛ для роликів: контроль якості, клініки-замовники, документи, чергування (потік R1, 02.12.2026; міграція `0050_r1_clinic_type_duty`)

Сідери ідемпотентні, виконуються під час старту тенанта ХОКЛ (`Lab:Hokl:Enabled=true`) і дозаповнюють наявну базу стенду без видалення історії; маркери `hokl.clients`, `hokl.quality`, `hokl.documents`; чергування дозаповнюються при кожному старті (вікно: 7 діб назад, 14 вперед).

- **Клініки-замовники.** `lab_payer.clinic_type` (`DISTRICT_HOSPITAL | COMMERCIAL | OTHER`). Комерційні клініки (коди `CK-*`: «Клініка 1», «Клініка 2», приватний медичний центр, стороння поліклініка) мають прайс `OKL-COMMERCIAL` (договірний прайс × 1,6, округлення до 5 грн). На базі з наявною історією частину амбулаторних направлень консультативної поліклініки переносить на ці клініки (направлення стає зовнішнім, з нарахуваннями за комерційним прайсом).
- **Контроль якості.** Для приладів ОКЛ — два матеріали ВКЯ (рівні `LEVEL_1_LOW`, `LEVEL_2_NORMAL`), 6–8 показників на прилад, 60 точок за 30 діб на показник і рівень, довідник TEa (`lab_qc_tea`) по парі «прилад + показник», закладені порушення Вестгарда: `1_3s` (ALT, cobas c 303), `2_2s` (WBC, XN), `R_4s` (K, ABL800 ургентна), `4_1s` (TSH, cobas e 402), `10_x` (АЧТЧ, коагулометр), активне блокування `1_3s` (FT3, IMMULITE). Кожне блокування має запис невідповідності; розблоковані — причину, коригувальну дію, виконавця й протокол. Журнал калібрувань (`lab_calibration`: прийняті, відхилені, термін спливає, термін минув), події на картах (`lab_qc_event`), 3 програми ЗОЯ, 11 раундів (відкритий, подано, оцінений, закритий) із z-score, SDI і порівнянням з групою (`peerMean`, `peerSd`, `participants`) та CAPA на незадовільний результат.
- **Реквізити й документи.** `tn_requisites`: вигадані ЄДРПОУ, ліцензія, адреса, телефон, нейтральний логотип (SVG у `logo_url` як data-URI; бланк PDF малює його в шапці). 8 шаблонів висновку, висновки за шаблонами на готових направленнях, акти передачі бланків клінікам-замовникам (`lab_report_handover_act`).
- **Лікарі й чергування.** `lab_employee_settings.is_doctor` (також у `EmployeeView.isDoctor` і тілі збереження співробітника) і відділення співробітника (`departmentId`, телефон — `phone` картки особи). Графік — `lab_duty_shift` `{departmentId, employeeId, startsAt, endsAt (UTC), shift (DAY|NIGHT|FULL), note}`; API `GET /duty/current`, `GET /duty/shifts`, `POST /duty/shifts`, `DELETE /duty/shifts/{id}` реалізує потік R3 (моделі збігаються дослівно). Сідер створює 22 лікарі клінічних відділень (по два на 11 відділень), позначає лабораторних лікарів і будує денні (08:00–20:00) та нічні (20:00–08:00) зміни за часовою зоною лабораторії.
## 26. Реєстраційні журнали лабораторії (потік R4, 02.12.2026; міграція `0060_r4_registration_journals`)

Журнал — сутність `lab_reg_journal` (RLS `tenant_isolation`): `code` (унікальний у межах організації), `name`, `kind` (`REFERRALS` — реєстрація направлень і проб; `SECTION_RESULTS` — журнал підрозділу з результатами; `QC` — журнал контролю якості), `labSectionId` (порожньо — усі підрозділи), `numberMask` (`{yyyy} {yy} {MM} {dd} {seq} {seqN}`; має містити `{seq…}`), `resetPeriod` (`YEAR` — щороку з 1, `NEVER` — наскрізна), `formBasis`, `isActive`. Окрема послідовність у `tn_sequence` (ключ `reg_journal:{id}`, ключ періоду `yyyy` або `ALL`): атомарний `INSERT … ON CONFLICT DO UPDATE … RETURNING`, номер видається в тій самій транзакції, що й збереження джерела (замовлення, верифікації, результату ВКЯ), тому без дублів при паралельній роботі й без пропусків при відкаті.

Записи — `lab_reg_entry`: `sequenceValue`, `periodKey`, `regNumber`, `registeredAt`, `sourceKind` (`ORDER | RESULT | QC | CORRECTION`), `sourceRef` (захист від повторної реєстрації), `orderId`, `orderNumber`, `patientName` (анонімне замовлення — код), `origin`, `barcodes`, `testsText`, `resultsText` (конфіденційні — «конфіденційно»), `executorName`, `note`, `correctsEntryId`, `correctionReason`. Записи не видаляються і не змінюються; виправлення — новий запис із власним номером, посиланням на виправлений і причиною.

Автоматична реєстрація: створення замовлення (усі шляхи `BuildOrderAsync`) → журнали `REFERRALS` (для журналу підрозділу — лише якщо є тести цього підрозділу); верифікація/автоверифікація результату → `SECTION_RESULTS` підрозділу тесту; результат ВКЯ → `QC`.

| Метод | Шлях | Права | Тіло / відповідь |
|---|---|---|---|
| GET | `/registration-journals?kind&sectionId&isActive` | — | журнали з `entriesCount`, `sampleNumber` |
| POST / PUT | `/registration-journals`, `/registration-journals/{id}` | `SectionUpdate` | `{code, name, kind, labSectionId?, numberMask, resetPeriod, formBasis?, isActive}`; 409 — дубль коду; вид журналу із записами змінити не можна |
| GET | `/registration-journal-entries?journalId&kind&sectionId&from&to&search&page&pageSize` | — | `PagedResult` записів з `isCorrected`, `correctsNumber` |
| POST | `/registration-journal-entries/{id}/corrections` | `JournalEntryStatusChange` | `{reason (обов'язково), patientName?, testsText?, resultsText?, note?}` → 201, новий запис; аудит `JOURNAL_CORRECT` |
| GET | `/registration-journals/{id}/print?from&to` | — | PDF A4 альбомна: шапка (назва, підрозділ, форма, період), графи з нумерацією, виправлення в примітці, місця підписів, «Сторінка X з Y»; аудит `JOURNAL_PRINT` |
| GET | `/registration-journals/{id}/print?date&shiftFromHour&shiftToHour` | — | аркуш за день або зміну для вклеювання (зміна через північ: `shiftFromHour=20&shiftToHour=8`) |
| GET | `/orders/{id}/registrations` | — | `[{id, journalId, journalName, regNumber, registeredAt}]` — реєстраційні номери замовлення |


## 27. Продуктивність на обсязі ХОКЛ (потік F1, 03.12.2026; міграція `0052_f1_perf_indexes`)

- `GET /analytics/tat`: поле `slaViolationOrders` містить не більше 200 замовлень із найбільшим перевищенням SLA (за спаданням `overMin`); `slaViolations` — повна кількість порушень; `orders` — кількість замовлень періоду (екран показує саме її).
- `GET /analytics/volume`: для `groupBy=day|profile|analyzer|test|department` групування виконується в SQL; рядки `day` повертаються за календарем (за зростанням `key`), інші групи — за спаданням `tests`; кількість тестів групи — поле `tests`.
- Політики RLS `tenant_isolation` викликають `lis_tenant_guard()` і `lis_current_tenant()` як `(SELECT …)` — один виклик на запит; нових таблиць і змін відповідей немає. Додано індекс `ix_lab_order_tenant_id_patient_id_order_datetime` (`lab_order`: `tenant_id, patient_id, order_datetime`).
- `GET /orders/{id}`, `/orders/{id}/transitions`, `/portal/{patientId}/orders`, `/portal/{patientId}/orders/{id}`: формат відповіді без змін; граф замовлення читається окремими простими запитами за списком замовлень (шапка, нарахування, позиції, пробірки, тести з довідниками й результатами), `transitions` — лише статуси пробірок і тестів.


**G1 (03.12.2026).** `GET /analytics/kpi` кешується на `Lab:Kpi:CacheSeconds` (типово 60 с, 0 — без кешу) за організацією, періодом і фільтрами. SPA-маршрут `/laboratory/security` перенаправляє на `/laboratory/result-access`.


## 28. Доведення стенду до запису відео (потік G1, 03.12.2026; міграцій немає)

- `GET /analytics/kpi` кешується на `Lab:Kpi:CacheSeconds` (типово 60 с, 0 — без кешу) за організацією, періодом і фільтрами; формат відповіді не змінено.
- `GET /ehealth/session` додатково повертає `demoStand` (`Lab:Hokl:Enabled` або `Lab:StandConsole:Enabled`); у шапці чип входу в ЄСОЗ показується лише коли `simulated = false` і `demoStand = false`.
- `GET /gateway/status`: прилад онлайн, лише якщо він активний, не ручний і має призначений коннектор з актуальним heartbeat (розд. 2.9).
- SPA-маршрут `/laboratory/security` перенаправляє на `/laboratory/result-access`.
- Автоматично змінюються лише демо-дані ХОКЛ (маркер `hokl.g1.tat`, масштабування часу виконання виданих замовлень); добові агрегати `lab_kpi_daily` сирого вікна перебудовуються (розд. 23).


## 29. Назви замість кодів і картка посіву (потік U1, 03.12.2026; міграцій немає)

- `GET /microbiology/cultures?status=&search=` — `search` фільтрує на сервері (без урахування регістру, зокрема кирилиці) за номером замовлення, ПІБ пацієнта, штрихкодом проби, локусом, кодом, латинською або українською назвою мікроорганізму ізоляту; `status` — без урахування регістру.
- Посів (`GET /microbiology/cultures`, `/{id}`) додатково повертає `barcode` (штрихкод проби тесту-посіву), `testName`, `growthIntensityLabel` (`HEAVY_3+` → «Рясний ріст (3+)»). Антибіотикограма ізоляту — масив `isolates[].susceptibilities` (`antibioticName`, `group`, `method`, `zoneDiameterMm`, `micValueMgL`, `interpretationLabel`, `ruleComment`, `inferred`). Заголовок картки — номер замовлення або штрихкод, службовий `id` на екрані не показується. Зміна статусу — лише `POST /microbiology/cultures/{id}/transition {status: PRELIMINARY|ISOLATE|COMPLETE}` за `allowedActions`.
- `WorklistRowDto` (`/worklist`, `/results/{orderTestId}`, `/panic/pending`, стіл) додатково містить `methodName` (назва методики з довідника `method-types`, шарів норм або каталогу; `null`, якщо назви немає — службовий код на екран не виводиться) і `groupName` (назва групового показника).
- `GET /dictionaries/order-matrix`: профілі мають `memberTestNames` (той самий порядок, що `memberTestCodes`).
- Реєстраційні журнали: `testsText` нових записів — назви показників (без коду), прапорець результату — словами («критично високо»). Старі записи «КОД Назва» SPA показує назвою.
- Акт районної лікарні (`GET /analytics/districts/{payerId}/act`, PDF/XLSX) — без колонки коду послуги.
- Потік U2 (залишки сухого прогону): `GET /mis/catalog/packages` — кожна позиція `items[]` додатково має `serviceName` (назва інтервенції) і `indicatorNames` (назви показників у порядку `indicators`); `message` у `POST /orders/duplicate-check` і `duplicateWarnings` замовлення, а також тексти помилок видалення/перенесення тесту й видачі називають тест назвою без коду («Лімфоцити, % уже призначено…»); `POST /sections` без `code` — сервер генерує незмінний службовий код `SEC-XXXXXXXX` (ключ лічильника журналу), у SPA код підрозділу не показується й не вводиться.
## 30. Повільні екрани звітів (потік K2, 03.12.2026; міграцій немає)

Маршрути й формат відповідей не змінилися; змінено лише спосіб побудови запитів (дефект П8 сухого прогону роликів ХОКЛ).
- `GET /reports/critical`, `/reports/workload`, `/reports/cito`: умовні лічильники (`abnormal`, `critical`, `results`, `verified`, `cito`, `citoTests`) рахуються одним проходом по плоскій проєкції показників. Раніше кожен лічильник давав корельований підзапит на групу. Підсумки `critical` (`totalRow.results`, `totalRow.abnormal`) беруться з тих самих рядків, окремих запитів `COUNT` більше немає. Значення рядків і підсумків ті самі.
- `GET /reports/{load|sources|indicators|tat|distribution|unperformed|packages}` і `/work/*` більше не читають повний граф показника через Include. Показники й результати читаються вузькою проєкцією (лише поля, які використовують звіти). Замовлення, пацієнти, відділення, позиції й проби читаються окремими запитами за тією самою вибіркою, і кожна сутність матеріалізується один раз. Прилади, профілі й показники підставляються з довідників. Склад і значення рядків не змінилися.
- Уточнення (K2b, 03.12): плоска проєкція з навігаціями (`t.Result.Flag`, `t.Order.IsUrgentCito`, `t.Profile`) не прибирала корельовані підзапити — EF Core 8 не піднімає умовний агрегат у GROUP BY, якщо умова звертається до колонки з навігаційного з'єднання. Тепер `critical`, `workload` і `cito` будуються з явних `join` (результат, замовлення, профіль): `count(*) FILTER (WHERE …)` одного проходу. На стенді (роль `lab_app`, RLS) за 30 днів: `critical` 12,4 → 0,34 с, `workload` 4,8 → 0,48 с, лічильник `cito` 1,4 → 0,14 с.
- Перевірка всіх екранів (K3, 03.12): `GET /reports/departments` рахував показники трьома корельованими підзапитами на кожне замовлення періоду. Тепер показники рахуються одним GROUP BY за відділенням, значення ті самі (на стенді за 30 днів збігаються всі 32 рядки). Запит показників на стенді (`lab_app`, RLS) — 1,43 → 0,40 с. Решта екранів аналітики, KPI, TAT, обсягу, утилізації, дашборда й каталогу звітів (47 запитів) корельованих агрегатних підзапитів не надсилає. Виняток — сторінковий список `GET /orders`: там підрахунки для кожного з 8–50 рядків сторінки, на стенді 0,03 с.
- `GET /analytics/kpi` (K4, 03.12). Формат відповіді не змінився. Показники замовлень рахуються агрегатами в SQL: клітинки «замовлення × прилад × година введення» (≈36 тис. рядків за місяць замість ≈112 тис. показників) і окремо «показник × причина ручної верифікації». Попередній період і лічильники за показником рахуються паралельно, у власних з'єднаннях. Ключ 60-секундного кешу KPI тепер містить підрозділи доступу співробітника. На стенді значення збігаються з попереднім обчисленням (12 319 замовлень, 5 142 клітинки «прилад × година», 89 «показник × причина»). SQL за 30 днів: ≈1,23 с послідовно → ≈0,77 с на критичному шляху.
- `GET /utilization/recommendations` (K4, 03.12). Формат не змінився. Чотири звіти-джерела (обладнання, персонал, пункти забору, реагенти) рахуються паралельно, кожен у власній області DI. Короткий кеш `Lab:Utilization:CacheSeconds` (типово 30 с; 0 — вимкнено) ключується за організацією, підрозділами доступу, параметрами й видом звіту. Завдяки йому паралельні запити сторінки «Зайнятість ресурсів» ділять одне, можливо ще незавершене, обчислення. На стенді: послідовно 1,15–1,95 с → паралельно ≈0,74–0,89 с.
- `GET /analytics/kpi/trends` (K5, 04.12). Формат не змінився. Запит більше не перебудовує `lab_kpi_daily`: раніше перший виклик на організацію щогодини перераховував дві доби прямо в GET (на стенді 1,27 с проти 0,10–0,29 с «теплого» запиту). Тепер це робить фоновий `KpiDailyRefreshWorker`: при старті (через `Lab:KpiDaily:StartupDelaySeconds`, типово 20 с) і далі кожні `Lab:KpiDaily:IntervalMinutes` (типово 15 хв) — для кожної організації у власній транзакції з її контекстом (RLS), кожна доба окремо. Порожню таблицю він заповнює за 90 діб, якщо за них є замовлення. `Lab:KpiDaily:WorkerEnabled` (типово увімкнено поза середовищем Testing). Перебудова (і фонова, і `POST analytics/kpi/daily/rebuild`) завжди рахує всю організацію, навіть якщо її запустив співробітник з обмеженням за підрозділами. Перебудови тієї самої доби організації виконуються по черзі: у транзакції доби береться `pg_advisory_xact_lock(hashtextextended('lab_kpi_daily|<організація>|<доба>', 0))`, і вже під ним рахуються, видаляються й записуються рядки доби (на SQLite — черга в межах процесу). Одночасні фоновий прохід, підготовка стенду й ручна перебудова не подвоюють агрегатів. Фоновий процес стартує лише після стартового засіву ХОКЛ: засів виконується до запуску фонових служб.
## 31. Сухий прогін 03.12: направлення, сповіщення про критичні значення, інтеграції (потік N1, 03.12.2026; міграцій немає)

- `GET /context/referral-defaults` (будь-який співробітник) → `{departmentId, departmentName, doctorId, doctorName, doctorOnDuty, source}`; `source`: `SELF` (лікар — він сам і його відділення), `EMPLOYEE_DEPARTMENT` (клінічне відділення або пункт забору співробітника), `LAST_ORDER` (працівник лабораторії — відділення його останнього направлення за 30 діб), `NONE`. Лікар — черговий відділення за графіком (`doctorOnDuty = true`), інакше єдиний лікар відділення, інакше `null`. Лабораторія не підставляється як відділення-направник. Форма «Нове направлення» заповнює лише порожні поля.
- Критичне значення (розд. 24): без лікаря-направника SMS/e-mail отримує черговий лікар відділення замовлення (`lab_duty_shift`, інакше лікар відділення); `doctorEmployeeId` алерту — цей лікар, аудит «Сповіщення черговому лікарю відділення …». Сповіщення в системі (`staff-alert`, `kind = CRITICAL`) — лікарю-направнику, черговому відділення і черговому лабораторного підрозділу, де виконано дослідження (підрозділ приладу, інакше секції проби); без чергового лабораторії — завідувачу (`criticalEscalationEmployeeId` або LAB_HEAD). Дія сповіщення в SPA має `data-testid="staffAlertOpen"`.
- `POST/PUT /dictionaries/employees` і `/settings/users`: явно передані `positionTypeIds` зберігаються і при створенні (раніше — лише за ролями); новий співробітник із типом посади «Лікарі» (код 0002) без поля `isDoctor` отримує `isDoctor = true`.
- Пульт показу (`Lab:StandConsole:Enabled`): адреси `{Lab:StandConsole:SandboxUrl}/mis/hooks/…` (та сама схема, хост і порт, без облікових даних у URL) дозволені для вебхуків і підписок FHIR попри заборону приватних адрес; інші адреси localhost лишаються забороненими. Емулятор: `POST /mis/hooks/{name}` → 200 `{received, hook, event, bytes}`, запис у журнал модуля МІС. Режим `prepare` демо-організації ХОКЛ переводить вебхуки й підписки демо-даних (`*.example.ua`) на цей приймач (стан увімкнено/вимкнено не змінюється) і доповнює лікарів клінічних відділень (ознака лікаря за посадою, службова адреса `x.прізвище@example.ua`, графік чергувань).
- Екран «Інтеграції»: адреса FHIR R4 показується над вкладками (видно і на вкладці FHIR).


## 32. Продуктивність і пам'ять на повному обсязі ХОКЛ (потік K1, 03.12.2026; міграція `0053_k1_result_verified_at_index`)

- Формати відповідей `GET /analytics/kpi`, `/analytics/tat`, `/analytics/volume`, `/worklist/summary` без змін; змінено лише спосіб обчислення (ті самі рядки БД, менше проходів):
  - `/analytics/kpi`: поля `tiles.*Prev` (попередній рівний період) рахуються одним проходом тест↔результат і одним проходом пробірок, згрупованими за приладом і CITO-замовленням; значення збігаються з прямим розрахунком того самого періоду (тест `Kpi_previous_period_tiles_equal_a_direct_calculation_of_that_period`).
  - `/analytics/volume`: `totalOrders` і `orders` для `groupBy=day|department` — за таблицею замовлень (замовлення періоду, що мають тести), без повторного з'єднання тест↔результат.
  - `/analytics/tat`: `tiles.samples` і `tiles.rejectedSamples` — одним агрегатом.
  - `/worklist/summary`: `pending`, `resulted`, `needsReview`, `noEquipment` — одним групуванням активних тестів; `verifiedToday` і `autoVerifiedToday` — одним запитом за новим індексом `ix_lab_test_result_tenant_id_verified_at` (`lab_test_result`: `tenant_id, verified_at`).
- Міграція `0053_k1_result_verified_at_index`: індекс `ix_lab_test_result_tenant_id_verified_at` і атрибут `PARALLEL SAFE` функцій політик RLS `lis_tenant_guard()`, `lis_current_tenant()` (лише читають параметри сеансу) — запити під роллю застосунку отримують паралельні плани; відповіді API без змін.
- Засівання демо-організації ХОКЛ (`Lab:Hokl:Enabled`) під час старту фіксує кожен етап окремою транзакцією; кроки наповнення мають точку збереження (помилка кроку не відкочує організацію). Скидання з пульта показу — без змін.

## 33. Дані стенду ХОКЛ для роликів (потік S1, 03.12.2026; міграцій немає)

- `POST /stand-console/prepare` (лише демо-організація ХОКЛ) додатково повертає `stand`: `interventionsReactivated`, `reportSchedules`, `confidentialOrder` (номер відкритого CITO-направлення з конфіденційним показником), `portalFamilyCards`, `sendOutTests`, `guideSetsRenamed`, `failures` (блоки, які не вдалося виконати, з причиною; порожньо — усе виконано). Підготовка ідемпотентна й не скидає дані:
  - критичні значення без дзвінка лікарю за вікно лічильника (72 год) обмежуються п'ятьма найсвіжішими по всій організації (раніше — лише в межах щойно закритих замовлень); за рештою записується дзвінок (`lab_panic_call`), відкриті й ескальовані сповіщення з дзвінком підтверджуються (`ACKNOWLEDGED`, `ackSource = CALL`);
  - послуги демо-словника МІС (`source_version` сідера або порожня), вимкнені синхронізацією, вмикаються знову, готовність співставлень перераховується — `GET /mis/catalog` не порожній;
  - розсилка звітів за розкладом (маркер `hokl.f3.schedules`): щомісячне «Зведення для керівництва», щотижневі «Критичні значення», щоденне «Навантаження секцій» — власник завідувач КДЛ, останній запуск «надіслано»;
  - показник `HIV_AGAB` (конфіденційний, `TEXT`) і відкрите CITO-направлення з ним (проба прийнята) — найновіше серед відкритих CITO; повторна підготовка його не дублює;
  - для e-mail входу в кабінет пацієнта (`Lab:Hokl:PortalContact`, `a.bondarenko@example.ua`, `pacient.okl@lab-demo.test`) — друга картка з тим самим e-mail (донька, детермінований ідентифікатор); після коду кабінет показує вибір картки, першою — основна;
  - звіт маржі поточного місяця: до 8 виконаних показників платних замовлень (з прайсу референс-лабораторії) оформлюються як виконані зовні (виконавець, завершений реєстр відправки, результати від виконавця);
  - набір інструкцій Гіда організації з назвою «… (ХОЦО)» перейменовується на «… (ХОКЛ)».
  - засівання під час старту виконує лише блоки, що не змінюють замовлень, пацієнтів і дзвінків (каталог МІС, розсилка звітів, Гід); обмеження критичних без дзвінка, конфіденційне направлення, друга картка кабінету й зовнішні дослідження маржі — лише в підготовці, тож повторне засівання не змінює лічильників організації.
- `POST /interventions/sync`: порожня відповідь каталогу (немає послуг категорій організації) більше не вимикає словник; у відповіді, журналі обміну й аудиті — `emptySource`.
- `GET /gateway/status`: активний прилад шлюзу має, крім призначеного коннектора, параметри з'єднання свого режиму (TCP — порт і адреса або режим сервера, COM — порт, FILE — тека, інші — конфігурація драйвера). `GET /analyzers` повертає `connectionConfigured`; блок коннекторів дашборду показує лише такі прилади.
- `GET /analytics/tat`: дата без часу в `to` — кінець цього дня включно (як в інших аналітичних звітах); віджет «TAT сьогодні» більше не порожній.
- U3 (04.12.2026): віджет дашборду «TAT за 24 год» — ковзне вікно `GET /analytics/tat?from=<зараз − 24 год>&to=<зараз>` з датою й часом в UTC (`…Z`); така межа точна, навіть рівно північ (дата без часу — як і раніше, кінець дня); без завершених замовлень — порожній стан. Подія пульта `POST /stand-console/events/analyzer-result` ставить замовлення, забір і прийом на кілька хвилин раніше результату (CITO-норма зберігається, `sla_due_at` зсувається разом із часом замовлення; `startedAt` у пакеті результатів), а `POST /stand-console/prepare` (і засівання під час старту) розводить видані за 7 діб замовлення, у яких замовлення, забір, прийом і перший результат стоять у ту саму мить: між незмінними часом замовлення й видачі (загальний TAT, ціль G1 і доба замовлення ті самі) «стиснуті» етапи отримують хвилини, як в історії, верифікація й видача — свою частку; мітки пробірок, результатів, сповіщень про критичні й дзвінків переносяться монотонно, кількість записів не змінюється, повторний прохід нічого не змінює. SPA: на сторінках з офлайн-чергою (маршрути з `meta.offlineQueue`: «Простій ЛІС», «Кур'єр: сканування») без зв'язку загальний банер показує «Офлайн-режим — дії записуються в чергу…» замість «API лабораторії недоступне»; на інших сторінках банер недоступності не змінився.
- Коннектор: Sysmex XN/CA — номер проби з поля специмена `^^стійка^позиція^номер^атрибут` береться з компонента перед атрибутом (для контролю — лот ВКЯ); для контрольного вимірювання попередження «Штрихкод проби відсутній» не формується; після успішної доставки результатів без попереджень остання помилка приладу знімається (heartbeat передає порожню `lastError`).
- Забір і прийом наживо (C1, 04.12.2026; міграцій немає): `SampleDto` (у `GET /samples`, `GET /samples/{barcode}`, `POST /samples/{barcode}/collect|receive`, `samples[]` у `GET /orders/{id}` і `/orders/by-barcode/{barcode}`) має `collectedByName`, `receivedById`, `receivedByName`; `POST /samples/{barcode}/collect` приймає `collectedAt` з поля «Час забору» чек-листа; `GET /samples?receivedFrom=<ISO>` — проби, прийняті від моменту (будь-який подальший статус), найсвіжіші першими. SPA: сторінка «Прийом проб» (`/laboratory/reception`, меню — права `SampleReceive`/`OrderReceive`): скан штрихкоду (`receptionScan`) → пацієнт і замовлення → «Прийняти» з бракеражем (`receptionAccept` → `receiveConfirm`) → прилад (`receptionAnalyzer`, `receptionRoute`, `POST /orders/{id}/reroute` з показниками проби, право `OrderReroute`); кроки проби «Зареєстровано → Забрано → Прийнято → Прилад» з часом і виконавцем (`sampleSteps`, `sampleStep-*`) — і на пункті забору (`sampleStatus`, `collectVolume`, `collectTime`).
- Оформлені листи (e-mail) черги сповіщень і коду входу: лист — `multipart/alternative`, текстова частина без змін (шаблон лабораторії; посилання «…посиланням: https://…» і код знаходяться тими самими виразами), HTML-частина в стилі MedLink (таблична верстка, вбудовані стилі): шапка з логотипом (реквізити) або назвою лабораторії, кнопка й QR-код (PNG, вбудований як `cid:qr@medlink`) з тим самим посиланням, підвал із реквізитами. Пацієнту `RESULT_READY`/`RESULT_PARTIAL`/`RESULT_CORRECTED` — кнопка «Переглянути результати» і запасне посилання; `PORTAL_CODE` — код великими цифрами; `CRITICAL_ESCALATION` — картка: номер замовлення, пацієнт (прізвище й ініціали; анонімне замовлення — код `Анонімно A-…`), показник (назва), значення з одиницями й напрямком і референтний інтервал (конфіденційний показник або анонімне замовлення — «конфіденційно» без інтервалу), час виявлення (часовий пояс організації), ланка ескалації; кнопка «Відкрити замовлення» і QR на `{Lab:PublicBaseUrl}/laboratory/orders/{orderId}`, посилання «Журнал критичних значень». Інші листи співробітникам — текст і кнопка («Підтвердити ознайомлення» для лікаря). Якщо лабораторія змінила текст шаблону, HTML будується з її тексту.

## 34. Дані стенду ХОКЛ, друга черга (потік S2, 03.12.2026; міграцій немає)

- `POST /stand-console/events/mis-referral` (пульт показу): без `template` пульт складає сценарне CITO-направлення (гази крові з лактатом, електроліти, ЗАК) з кодами інтервенцій **каталогу поточної організації** — співставлення з послугами ЛІС `PROF_ABG`, `PROF_ELECTROLYTES`, `PROF_CBC` (у ХОКЛ — коди НК 025 `A34020`, `A34010`, `A34011`); показники — лише ті, що входять до послуги, разом з обов'язковими. У ХОКЛ направлення надходить з «ВАІТ хірургічна» від її лікаря-анестезіолога, в інших організаціях — з приймального відділення. З `template` — шаблон пісочниці МІС як є (як раніше). Раніше пульт брав коди `DEMO-LAB-*`, яких в організації могло не бути, і пісочниця отримувала 422 «інтервенцію ЕСОЗ не співставлено» (на пульті — 409 `stand-mis-referral-rejected`).
- `POST /stand-console/prepare` додатково повертає `stand2`: `backupCheck` (`OK` — є перевірена копія до 7 діб; `STARTED` — запущено у фоні; `RUNNING`; `RECENT` — спроба була до 6 год тому; `OFF` — вимкнено `Lab:Hokl:BackupCheck=false`), `storedCells`, `disposalDue`, `disposalActs` (номери складених цим проходом актів), `duplicatePatient`, `offlineAnalyzer`, `offlineQueue`, `failures`. Блоки (також наприкінці наповнення ХОКЛ, без перевірки копії):
  - архів зразків: кріобокс морозильної камери `МК-01` (−20 °C, аліквоти сироваток, строк 90 діб) і штатив холодильника `ХК-01` (+4 °C, сироватки й плазма за політикою зберігання); перше наповнення — підписаний комісією акт утилізації тижневої давнини, сьогоднішній акт, що чекає підписів, і кілька прострочених пробірок у списку «до утилізації»; далі — доповнення штатива свіжими пробірками й підписаний акт на прострочене понад добу. Акт — як у `POST /biobank/disposal-acts`: номер `АУ-ррмм-#####` за місяцем акта, знімок рядків, комірки й пробірки списані (`DISPOSED`), комісія (голова — завідувач КДЛ);
  - схожа картка пацієнта: повторна реєстрація першої картки прізвища «Сидоренко» (той самий ПІБ і дата народження, інший телефон, детермінований ідентифікатор) — `GET /patients/{id}/duplicates` повертає «збіг ПІБ і дати народження»;
  - газоаналізатор `OKL-ABL800-ICU` (ВАІТ) без зв'язку ~95 хв (`isOnline=false`, `offlineSince`, `lastError`) і з чергою: `GET /work/summary` — `longOffline=true`, `queue>0`; якщо черга порожня, на прилад призначаються відкриті показники газів крові. Прилад без параметрів з'єднання, тож лічильник шлюзу (розд. 33) не змінюється;
  - перевірка відновлення: якщо немає копії зі `verifyStatus=OK` за 7 діб, у фоні (окрема область, від імені адміністратора) `DbMaintenanceService` створює копію організації (`MANUAL`, примітка «Щотижнева перевірка відновлення») і перевіряє її відновленням (`POST /system/db/backups/{id}/verify`); попередні копії цієї перевірки видаляються.


## 35. Черга направлень робочого столу й верифікації (потік N3, 06.12.2026; міграцій немає)

Рішення 4 наради 04.12 (`docs/analysis/MEETING_2026-12-04/DESIGN_DECISIONS.md`, пакет WS1). Ендпоїнти групують рядки робочого листа (`GET /worklist`) за направленням; фільтри, права на підрозділи й маскування конфіденційних значень — ті самі, що в робочому листі. Право — `ResultsRead`.

| Метод | Шлях | Відповідь |
|---|---|---|
| GET | `/worklist/orders?search=&status=&analyzerId=&profileId=&labSectionId=&flag=&cito=&scope=bench\|verify&state=` | `{ items: BenchQueueRow[], total, truncated }` |
| GET | `/worklist/orders/{orderId}` | `{ header: BenchOrderHeader, tests: WorklistRow[] }`; 404 — направлення немає або немає показників, доступних користувачу |
| GET | `/worklist/by-barcode/{barcode}` | `{ orderId, orderNumber, barcode, received }`; 404 — пробірку не знайдено |

- `scope=bench` (типово): `state=todo` (типово) — направлення, де є не закриті показники; `state=all` — усі.
- `scope=verify`: `state=todo` (типово) — є показники з результатом, що чекають лікаря (`RESULTED`, `NEEDS_REVIEW`); `state=critical` — є не верифіковані критичні значення; `state=done` — усі показники закриті.
- Фільтри `status`, `flag`, `analyzerId`, `profileId`, `labSectionId`, `search` вибирають направлення; лічильники рядка рахуються по всіх показниках направлення (до 300 направлень у відповіді; більше — звузьте фільтр).
- Сортування на сервері: є критичні → CITO (за строком CITO) → є відхилення («Увага») → час прийому проби.
- `BenchQueueRow`: `orderId, orderNumber, regNumbers[]` (№ журналу), `patientName, patientAgeGender, department, bed, servicesShort, receivedAt, orderDatetime, isCito, citoDueAt, citoOverdue, total, withResult, attention` (L/H/патологія), `critical` (не верифіковані критичні), `corrected` (виправлені значення приладу), `manual`, `awaitingDoctor, verified, reviewState` — `TODO` (є показники без результату) | `READY` | `AT_DOCTOR` (усі з результатом, є такі, що чекають лікаря) | `VERIFIED`.
- `BenchOrderHeader`: `orderId, orderNumber, regNumbers[], patientId, patientName, patientAgeGender, department, bed, doctorName, clinicalNote, isCito, citoDueAt, receivedAt, tubes[{ barcode, warnings[], coldChainViolated }], total, withResult`.
- `tests` — рядки робочого листа (`WorklistRowDto`) у порядку бланка: послуга → порядок показника. Для виправленого значення `resultSource = "CORRECTED"`, `instrumentValue` — що передав прилад (W0A).
- Ручне введення й виправлення — наявний `PUT /results/{orderTestId}` (виправлення наявного значення — з причиною, 422 `REASON_REQUIRED`); верифікація направлення — `POST /results/verify-batch` з `confirmedAbnormalIds` (переглянуті лікарем відхилення), критичні й виправлені — поштучно `POST /results/{id}/verify`. Окремий `POST /orders/{id}/verify`, `handoff`, `return-to-bench` — у пакетах AV1/WS1-2 (потребують міграції `lab_order.handed_off_*`).
- Особисті налаштування — наявні `GET/PUT /me/preferences/bench.layout` і `/me/preferences/verify.layout`: `{ mode: "md"|"acc"|"tests", splitter: 260..480, columns: ["norm","source","prev","time"], order: "attention"|"form", queueNumber: "journal"|"order", startFilter, enterMoves: "nextEmpty"|"nextRow", sound }`. Налаштування сканера — у `localStorage` робочої станції (`bench.scanner`).
## 35. Політика верифікації і критичні значення (потік N1, нарада з ХОКЛ 04.12.2026, пакети AV1, CV1, AV2, CV2; міграція `0057_n1_verification_critical`)

**Політика верифікації (AV1).** Режим лабораторії `lab_settings.autoverify_mode`: `OFF` — усе верифікує людина, без позначок; `PRECHECK` (типово, ХОКЛ) — система позначає чисті результати, верифікує людина; `FULL` — чисті результати автоверифікуються. Ефективний режим = режим лабораторії, обмежений призупиненням (`autoverify_suspended` → не вище `PRECHECK`).
- Фіксовані правила Ф1–Ф13 (`Core/Clinical/VerificationClassifier.cs`, не налаштовуються) діють в усіх режимах: Ф1 ручне значення, Ф2 виправлене / прив'язане людиною, Ф3 висновок (REPORT), Ф4 критичне, Ф5 прапорці приладу, Ф6 дефект проби, Ф7 ВКЯ / калібрування, Ф8 delta / неправдоподібне / поза лінійністю / розведення, Ф9 розрахунковий з неверифікованими вхідними, Ф10 розбіжні спроби, Ф11 «ручна верифікація» довідника, Ф12 reflex до перегляду основного, Ф13 поза нормою. Будь-яке правило дає `ATTENTION` і забороняє `AUTO_VERIFIED`. Категорії групових дій: `CLEAN`; `CONFIRM` (Ф1 за `verify_manual_in_group`, Ф12, Ф13 за `verify_abnormal_in_group`); `SINGLE` (решта).
- Рядок результату (`GET /worklist`, `GET /results/{id}`, відповіді дій): + `precheckStatus` (`OK` | `ATTENTION` | `null` у `OFF`; причини — у наявному `autoVerifyBlockReason`), `verificationMode` (`SINGLE` | `ORDER` | `ORDER_CLEAN` | `BATCH` | `AUTO_RULES`).
- `AUTO_VERIFIED` виникає лише в ефективному `FULL` (з `verificationMode = AUTO_RULES`). **Назовні** (МІС `RESULT_VALUES`, кабінет пацієнта, далі ЄСОЗ) іде лише людський `VERIFIED` або `AUTO_VERIFIED` з `AUTO_RULES`; наявні з минулого `AUTO_VERIFIED` не випускаються повторно і не відкликаються.
- `GET /settings/verification` → `{autoverifyMode, suspended, suspendReason, suspendedAt, abnormalInGroup (CONFIRM|SINGLE), manualInGroup, cleanOrdersBulk, selfPolicy (ALLOW_MARKED|FORBID), ownCorrection, requireDoctorVerification}`. `PUT /settings/verification` (право `LabSettingsUpdate`) — те саме + `reason`; зміна режиму чи призупинення без `reason` → 400. Аудит: `VERIFICATION_MODE_CHANGED` (було → стало, причина), `AUTOVERIFY_SUSPENDED` / `AUTOVERIFY_RESUMED`, `VERIFICATION_SETTINGS_CHANGED` (знімок до / після).
- `POST /worklist/autoverify` `{orderTestIds[]}` — **обов'язково з вибором** (порожньо → 400 `SELECTION_REQUIRED`); у `PRECHECK` перераховує позначки, у `FULL` автоверифікує дозволене. Відповідь `{evaluated, ok, attention, autoVerified, verified, verifiedIds, blocked[]}`.
- `POST /orders/{orderId}/verify` — «Верифікувати направлення» однією дією: `{items:[{orderTestId, reviewed, comment?}], cleanOnly?, comment?}`. Сервер класифікує показники `RESULTED` / `NEEDS_REVIEW` сам: `CLEAN` — без умов; `CONFIRM` — лише з `reviewed=true`; `SINGLE` — лише з `reviewed=true`, критичне — ще й з коментарем (якщо `critical_require_doctor_comment`). Чого бракує — 409 `REVIEW_REQUIRED` з `errors.orderTestIds`, нічого не змінено. `cleanOnly=true` — лише чисті («Верифікувати чисті»), `verificationMode = ORDER_CLEAN`. Одна транзакція; відповідь `{verified, verifiedIds, skipped[]}`; аудит `VERIFY_ORDER`.
- `POST /results/verify-batch` (W0A) записує `verificationMode = BATCH`. `POST /results/{id}/verify`: `selfPolicy = FORBID` і результат увів той самий працівник → 403 `SELF_VERIFICATION_FORBIDDEN`; `ownCorrection = FORBID` і виправив той самий → 403 `OWN_CORRECTION_FORBIDDEN`.
- Профіль налаштувань `HOKL_TRANSITION` («ХОКЛ — перехідний період», `POST /settings/lab/profiles/HOKL_TRANSITION/apply`): `PRECHECK`, групові дії з підтвердженням, чисті направлення однією дією, самоверифікація з позначкою; критичні — `AFTER_WITHIN_N`, 30 хв, способи телефон / особисто / МІС / у ЛІС, read-back для телефону, телефон необов'язковий, коментар лікаря, автосповіщення лікаря увімкнене; ВКЯ — `WARN` («лише попередження»), `qcRerouteOnFail=false`; прийом одним скануванням `receiveAllowsUncollected=true`.

**Критичні значення (CV1).** Режим `lab_settings.critical_notify_mode`: `AFTER_WITHIN_N` (типово, ХОКЛ) — видати одразу, сповіщення записати протягом N хв (`critical_escalation_minutes`, 5–240), без запису — ескалація завідувачу (наявний `CriticalAlertEngine`); `BEFORE_VERIFY` — верифікація лише після запису сповіщення; `OPTIONAL` — запис необов'язковий.
- `POST /results/{id}/verify` критичного: у `AFTER_WITHIN_N` / `OPTIONAL` — без 409; у `BEFORE_VERIFY` без запису → 409 `CRITICAL_NOTICE_REQUIRED` (раніше `PANIC_CALL_REQUIRED`). Коментар лікаря — якщо `critical_require_doctor_comment`.
- Видача: після верифікації критичне значення одразу йде в МІС (`RESULT_VALUES`); у кабінеті пацієнта (`releasedAt`) — лише після запису сповіщення. Сповіщення записано, якщо є запис телефоном із read-back або будь-яким іншим способом.
- `GET /settings/critical` → `{notifyMode, notifyMinutes, methods[], notifyEnabled, readbackRequired, phoneRequired, requireDoctorComment}`; `PUT /settings/critical` (право `LabSettingsUpdate`) + `reason` (обов'язковий при зміні режиму), аудит `CRITICAL_SETTINGS_CHANGED`.
- `POST /critical-notifications` (право `PanicCallCreate`; старий `POST /panic-calls` працює як раніше) `{resultIds[] | resultId, method (PHONE|IN_PERSON|MIS|LIS|SMS|MESSENGER|OTHER), recipientName, recipientEmployeeId?, recipientRole? (ORDERING_DOCTOR|DUTY_DOCTOR|DEPT_HEAD|NURSE|OTHER), notifiedAt?, readback?, phone?, department?, comment?}` → 201 `{notices[], alerts[]}`. Перевірки: спосіб дозволено налаштуванням (інакше 422 `METHOD_NOT_ALLOWED`); для `PHONE` і `readbackRequired` — `readback=true`; телефон необов'язковий (крім `phoneRequired` для `PHONE`); `notifiedAt` не раніше виявлення і не в майбутньому (400). Запис після строку — `isLate=true`. Сповіщення `lab_critical_alert` → `ACKNOWLEDGED` (+ `notified_late`), ескалація зупиняється; верифіковані критичні відкриваються пацієнту; МІС — подія «лабораторія повідомила». Одним записом закриваються кілька критичних. Аудит `CRITICAL_NOTICE_RECORDED`.
- `GET /critical-notifications/journal?from=&to=&testCode=&late=` (право `ResultsRead`) → `{rows:[{resultId, alertId, resultAt, patientName, department, testName, value, unit, criticalLimit, verifiedBy, recipientName, method, notifiedAt, minutesToNotify, readback, notifiedBy, late, escalated, ackByName}], summary:{total, notified, onTime, onTimePercent, medianMinutes, escalated, late}}`; `&format=xlsx` — вивантаження Excel. Період за замовчуванням — поточний місяць.
- БД: `lab_settings` + `autoverify_mode`, `autoverify_suspended(_at, _by)`, `autoverify_suspend_reason`, `verify_abnormal_in_group`, `verify_manual_in_group`, `verify_clean_orders_bulk`, `verify_self_policy`, `verify_own_correction`, `critical_notify_mode`, `critical_methods`, `critical_readback_required`, `critical_phone_required`, `critical_require_doctor_comment`; `lab_test_result` + `precheck_status`, `precheck_at`, `verification_mode`; `lab_result_attempt` (історія) + `verification_mode`; `lab_panic_call` + `method`, `recipient_employee_id`, `recipient_role`, `recorded_at`, `alert_id`, `is_late`; `lab_critical_alert` + `notified_late`.
- SPA: «Налаштування лабораторії» — картки «Верифікація» (`verificationSettings`) і «Критичні значення» (`criticalSettings`), зміна режиму — з вікном «Причина зміни режиму»; вікно сповіщення про критичне значення (`criticalNoticeDialog`: спосіб, кому, роль, час, телефон необов'язковий, read-back для телефону) замість реєстрації CITO-дзвінка; «Журнал критичних значень» (`/laboratory/critical-journal`, право `ResultsRead`); «Паніка» → «Критичні значення» в меню, дашборді, шапці.
### Щоденна актуалізація даних стенду (WP-1, 05.12.2026; міграція `0054_stand_run`)

Діє лише за `Lab:StandConsole:Enabled=true`. Таблиці: `lab_stand_run` (тенантна, RLS; `run_id`, `kind=ROLL_FORWARD`, `trigger AUTOMATION|CONSOLE`, `status RUNNING|DONE|PARTIAL|FAILED|DRY_RUN`, `profile`, `dry_run`, `business_day`, `started_at`, `finished_at`, `orders_added`, `days_filled`, `repaired`, `red_invariants`, `report_json`, `error`) і `lab_stand_state` (глобальна; `code='stand.freeze'`, `freeze_until`, `reason`, `set_by`).

**Пульт** (право `StandConsoleManage`; поточна організація має бути в переліку стенду, інакше 409 `STAND_TENANT_NOT_CONFIGURED`):
- `GET /stand-console/freshness` → `{freeze:{active, until, reason, setBy}, lastRun, tenant:{tenantId, tenantName, profile, status, red:[code], invariants:[{code, title, ok, actual, expected, repairable, repaired, changes, note, error, ms}]}}`.
- `POST /stand-console/roll-forward?dryRun=false` → `{runId, dryRun, freeze, tenants:[{tenantId, tenantName, profile, runId, status, dryRun, startedAt, finishedAt, ordersAdded, daysFilled, repaired, red, invariants, error}]}`.
- `POST /stand-console/freeze` (`{hours?, until?, reason?}`; за замовчуванням 24 год; довша заморозка обрізається до `Lab:StandConsole:FreezeMaxHours`=72) і `DELETE /stand-console/freeze` → `{active, until, reason, setBy}`.
- `GET /stand-console/status` додатково повертає `standProfile` (`HOKL|COMMERCIAL_LAB|null`), `freeze`, `lastRun`.

**Автоматика** (без входу користувача; заголовок `X-MedLink-Stand-Key` = `Lab:StandConsole:AutomationKey`; ключ не задано → 404, ключ відсутній чи хибний → 401 `STAND_KEY_INVALID`):
- `POST /stand-console/automation/roll-forward?dryRun=false&tenantId=` — усі організації стенду (або одна), кожна у своїй області й транзакціях; відповідь як у пульта.
- `GET /stand-console/automation/freshness`, `GET /stand-console/automation/status` (`{freeze}`), `POST|DELETE /stand-console/automation/freeze`.

**Помилки:** 409 `STAND_FROZEN` (заморожено — запис відео); 409 `STAND_RUN_IN_PROGRESS` (інший прогін — спільне `pg_try_advisory_lock(hashtext('lis-stand-roll-forward'))`; `POST /stand-console/reset` і `/prepare` під час прогону теж повертають цю відмову).

**Інваріанти** (порядок виконання): `DATE-BOMBS`, `ORD-STALE`, `CASH` (лише КДЛ з касою), `ORD-HISTORY`, `ORD-TODAY`, `CITO`, `CRIT` (лише ХОКЛ), `QC-LOTS` (вбудовані лоти емулятора — лише на приладі емулятора без власного чинного лоту; зайві порожні лоти робота деактивуються, ТЗ FR-STAND-030), `QC-MORNING`, `LOT-EXP`, `STOCK-LOW`, `QUEUE`, `JOURNAL`, `COURIER`, `PREAUTH`, `SENDOUT`, `EHE`, `MIS-IN`, `DUTY` (ХОКЛ), `KPI`. Червоний — відновлюваний інваріант, що лишився порушеним після відновлення; статус прогону тоді `PARTIAL`.
- Кожен підрахунок і ремонт — у контексті організації (`RunInTenantAsync`), зокрема й ремонти `ORD-HISTORY`/`ORD-TODAY`, що самі ділять роботу на транзакції по добах.
- Дії прокрутки виконує «Робот стенду» (профіль ролі `LAB_ADMIN`), верифікацію — лікар лабораторії організації: права беруться з профілів цього службового актора (`ICurrentEmployee.SetServiceActor`, лише серверний код прокрутки після перевірки ключа або права пульта), а не з користувача запиту; заголовки чи адреса запиту їх не дають.
- `ORD-STALE` (ХОКЛ) не рахує замовлення тимчасових карток масового надходження, що чекають ідентифікації: ремонт їх навмисно не закриває (прибирає підготовка сцени).

**Налаштування:** `Lab:StandConsole:AutomationKey`, `FreezeDefaultHours` (24), `FreezeMaxHours` (72); `Lab:StandConsole:RollForward:Tenants:{i}:{Id,Profile,OrdersPerDay}`, `LookbackDays` (7), `MaxGapDaysPerRun` (3), `MinDayShare` (0.6), `NightMinHokl` (15), `NightMinCommercial` (5).

Нічна задача (таймер — WP-9): `curl -fsS -X POST -H "X-MedLink-Stand-Key: $LIS_STAND_KEY" https://<стенд>/api/v1/lab/stand-console/automation/roll-forward` о 05:10 і 07:45 за Києвом.
## 35. Реєстраційні номери, зміна приладу, ВКЯ «лише попередження», прийом одним скануванням (потік N2, 06.12.2026; міграція `0064_n2_reg_numbers`)

### 35.1. Рушій номерів (RN1)
- Вид журналу `SECTION` (журнал підрозділу): один номер на направлення в журналі відділення. Журнал підрозділу створюється автоматично при першій реєстрації проби у відділенні (код = код підрозділу, маска й обнулення — з підрозділу, наявні записи журналу відділення переносяться в `lab_reg_entry`); один журнал `SECTION` на підрозділ.
- `lab_reg_journal` додатково: `assign_on` (`ORDER_CREATED | DISTRIBUTED | SAMPLE_RECEIVED | WORK_STARTED`, типово `ORDER_CREATED`; для автоматично створених журналів підрозділу — `SAMPLE_RECEIVED`), `allow_manual` (типово `true`), `manual_pattern`, `backdate_max_hours` (типово 720), `reuse_freed` (`NEVER | MANUAL_CONFIRM`), `print_columns_json`. Обнулення: `YEAR | MONTH | DAY | NEVER`. Маска: `{seq:N}`, `{yyyy}`, `{yy}`, `{MM}`, `{dd}`, `{dayseq}`, `{code}`.
- `lab_reg_entry` додатково: `status` (`ACTIVE | ANNULLED`), `number_source` (`AUTO | MANUAL | AUTO_ON_RESULT`), `active_number` (номер активного запису; унікальний індекс `(tenant_id, journal_id, period_key, active_number)`), `recorded_at` (коли внесено в систему; `registered_at` — фактичний час події), `is_backdated`, `backdate_reason`, `annul_reason`, `annulled_at`, `annulled_by_id`, `number_changed`, `biomaterial`.
- Нова таблиця `lab_reg_number_change` (RLS `tenant_isolation`): `entry_id`, `journal_id`, `old_number`, `new_number`, `old_period_key`, `new_period_key`, `reason_code`, `reason_text`, `changed_by_id`, `changed_by_name`, `changed_at`.
- `lab_section_journal_entry` додатково: `reg_entry_id` (номер у журналі підрозділу), `status_reason`.
- Генератор пропускає номери, зайняті вручну, і звільнені номери (анульовані або змінені); звільнений номер повторно — лише вручну з підтвердженням (`confirmFreed=true`, аудит `REG_NUMBER_FREED_REUSED`). Страхувальна сітка: якщо номер ще не присвоєно, він присвоюється при першому результаті (`number_source=AUTO_ON_RESULT`). Скасування направлення анулює його номери (причина «Направлення скасовано»).

| Метод | Шлях | Права | Тіло / відповідь |
|---|---|---|---|
| POST | `/reg-entries` | `JournalEntryStatusChange` | `{journalId, orderId, number?, registeredAt?, backdateReason?, confirmFreed?}` → 201, запис. Порожній `number` — наступний автоматичний; `registeredAt` раніше ніж за 15 хв — запис після простою (причина обов'язкова). Помилки: 409 `NUMBER_TAKEN`, `NUMBER_FREED`, `ALREADY_NUMBERED`; 422 `NUMBER_FORMAT`, `MANUAL_NOT_ALLOWED`, `REASON_REQUIRED`, `BACKDATE_FUTURE`, `BACKDATE_TOO_OLD` |
| PUT | `/reg-entries/{id}/number` | `JournalEntryStatusChange` | `{newNumber, expectedNumber?, reasonCode, reasonText?, confirmFreed?}`; `reasonCode`: `PAPER_SYNC`, `DUPLICATE`, `TYPO`, `DOWNTIME`, `OTHER` (для `OTHER` — текст обов'язковий); 409 `NUMBER_CONFLICT`, якщо номер уже змінив інший користувач; аудит `REG_NUMBER_CHANGED` |
| GET | `/reg-entries/{id}/number-history` | — | `[{oldNumber, newNumber, reasonCode, reasonName, reasonText, changedByName, changedAt}]` |
| POST | `/reg-entries/{id}/annul` | `JournalEntryStatusChange` | `{reason}`; номер звільняється, рядки журналу відділення скасовуються; аудит `REG_ENTRY_ANNULLED` |
| GET | `/reg-number-reasons` | — | `[{code, name}]` |
| GET | `/registration-journals/{id}/check-number?number&at&entryId` | — | `{state: FREE | TAKEN | FREED | FORMAT, ...}` — перевірка під час набору |
| GET | `/registration-journals/{id}/next-number?at` | — | наступний автоматичний номер (без резервування) |
| POST | `/registration-journals/{id}/start-value` | `SectionUpdate` | `{startValue, periodKey?}` — «почати з номера»; 409 `START_BELOW_USED`; аудит `REG_START_VALUE_SET` |
| GET | `/registration-journals/last-numbers` | — | останній номер кожного активного журналу (звірка з паперовим журналом) |
| GET | `/registration-journals/{id}/freed-numbers?periodKey` | — | звільнені номери періоду |

`POST/PUT /registration-journals` приймають також `assignOn`, `allowManual`, `manualPattern`, `backdateMaxHours`, `reuseFreed`, `printColumns` (масив ключів граф); відповідь містить ці поля й `availableColumns`. `GET /registration-journal-entries` приймає `status`, записи містять `status`, `numberSource`, `recordedAt`, `isBackdated`, `numberChanged`, `annulReason`, `biomaterial`. `GET /orders/{id}/registrations` додатково повертає `journalCode`, `journalKind`, `status`, `source`, `isBackdated`, `numberChanged`, `annulReason`.

Розподіл направлень: `GET /distribution/{orderId}` додатково повертає `regNumbers` (журнали, у яких направленню буде присвоєно номер: наступний номер, чи дозволено ручне введення) і `analyzers` (усі активні прилади); `POST /distribution/{orderId}/confirm` приймає `regNumbers: [{journalId, number?, registeredAt?, backdateReason?, confirmFreed?}]`.

### 35.2. Друк паралельного журналу (RN3)
`GET /registration-journals/{id}/print?from&to|date&shiftFromHour&shiftToHour&format=pdf|xlsx` — графи журналу за налаштуванням `printColumns` (типово всі, крім «Внесено»); у журналах направлень і підрозділу — графа «Біоматеріал». Примітка рядка: анульовано (причина), номер змінено з X (дата, хто, причина), номер внесено вручну, присвоєно при результаті, внесено <дата> (запис після простою). `format=xlsx` — та сама таблиця в Excel. Аудит `REG_JOURNAL_PRINTED`.

### 35.3. Зміна приладу (E1)
- `PUT /order-tests/{id}/analyzer` — `{analyzerId, reason?, allowAny?}`: дозволено й для тесту в роботі без результату (`IN_ANALYSIS` → `PENDING` на новому приладі, причина обов'язкова, аудит `ANALYZER_CHANGED_IN_WORK`); `allowAny=true` — будь-який активний прилад, не лише кандидат маршрутизації (правило журналу маршрутизації `MANUAL_ANY`).
- `POST /analyzers/{id}/move-queue` (`AnalyzerQueueReroute`) — `{targetAnalyzerId?, reason, orderTestIds?, allowAny?}` → `{analyzerId, analyzer, targetAnalyzerId, moved, skipped}`: перенесення черги приладу (усієї або вибраних тестів) на вказаний прилад або, без `targetAnalyzerId`, на кандидатів маршрутизації.
- `GET /order-tests/{id}/analyzer-candidates` додатково: `movable`, `inWork`, `others` (інші активні прилади).
- `PUT /distribution/{orderId}` — кожна зміна приймає `allowAny`.

### 35.4. ВКЯ «лише попередження» (E2)
`lab_settings`: `qc_enforcement_mode` (`WARN | BLOCK`, типово `BLOCK`), `qc_reroute_on_fail` (типово `false`). `lab_analyzer_lockout.mode` (`WARN | BLOCK`). У режимі `WARN` порушення правил ВКЯ створює попередження (аудит `QC_WARNING`), прилад не блокується, верифікація не зупиняється; автоматичне перенесення черги — лише у режимі `BLOCK` і з `qcRerouteOnFail=true`. `GET/PUT /settings/lab` містять `qcEnforcementMode`, `qcRerouteOnFail`.

### 35.5. Прийом одним скануванням (F1)
`lab_settings`: `receive_allows_uncollected` (типово `false`), `skip_reception_sources` (через кому: `INPATIENT, POLYCLINIC, EHEALTH, PARTNER, OTHER`). Якщо увімкнено (або джерело направлення в списку), `POST /samples/{barcode}/receive` приймає пробу зі статусу `PENDING`: забір фіксується тим самим скануванням (аудит `COLLECT_ON_RECEIVE`). `GET/PUT /settings/lab` містять `receiveAllowsUncollected`, `skipReceptionSources`. `SampleDto.biomaterialName` показується в графі «Біоматеріал» журналу прийому.

## 36. Налаштування й дії стенду ХОКЛ (fix/hokl-defaults-ui, 06.12.2026; міграцій немає)

### 36.1. Профіль `HOKL_TRANSITION` на стенді ХОКЛ
- Профіль додатково ставить `qcEnforcementMode=WARN`, `qcRerouteOnFail=false`, `receiveAllowsUncollected=true` (разом із `criticalEscalationMinutes=30` і рештою значень §35 N1).
- Сідер демо-організації ХОКЛ (`HoklDemoSeeder.EnsureTransitionProfileAsync`, виконується під час кожного старту) застосовує профіль **один раз** через `SettingsService.ApplyProfileAsync` (аудит `APPLY_PROFILE`) і ставить маркер `lab_seed_marker.code = hokl.settings.hokl_transition.v1`. Повторний старт, повторне засівання й скидання даних ХОКЛ (`ResetAsync`) маркер не знімають — значення, які адміністратор змінив пізніше, не перезаписуються. Нова версія профілю для стенду — новий суфікс маркера (`.v2`).
- UI: «Налаштування лабораторії» → «Модулі» — кнопка «Застосувати профіль ХОКЛ (перехідний період)» (`data-testid=settingsProfileApplyHokl`, право `ClinicProfileApply`) викликає `POST /settings/lab/profiles/HOKL_TRANSITION/apply` з підтвердженням.

### 36.2. Позначка «критичне без сповіщення» в рядках черги
`WorklistRowDto` (відповіді `GET /worklist`, `GET /worklist/orders/{orderId}` → `tests[]`, `GET /panic/pending`) містить `criticalNoticePending: bool` — `true` для рядка з прапорцем `CRIT_LOW`/`CRIT_HIGH`, наявним результатом, не відхиленого, для якого немає запису `lab_panic_call`. За цією ознакою робочий стіл і екран «Верифікація» показують дію «Сповіщення» (вікно `CriticalNoticeDialog`, `POST /critical-notifications`, право `PanicCallCreate`). Після запису ознака стає `false`.

### 36.3. Зміна приладу показника в роботі з UI
Картка направлення (кнопка `changeAnalyzerTest` у рядку показника `IN_ANALYSIS` без результату), деталі робочого столу (`detailChangeAnalyzer`) і меню рядка таблиці «За направленнями» (`benchAction-changeAnalyzer`) відкривають вікно «Змінити прилад»: `GET /order-tests/{id}/analyzer-candidates` (кандидати маршрутизації + «поза картою маршрутизації» з `others`), причина обов'язкова, `PUT /order-tests/{id}/analyzer` з `allowAny=true` для приладу поза картою (§35.3, право `OrderTestReroute`). Нових методів API немає.

