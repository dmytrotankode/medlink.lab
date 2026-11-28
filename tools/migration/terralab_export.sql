-- Вивантаження довідників TerraLab (MySQL) у текстовий формат "id|поле|поле|..." для імпорту в MedLink LIS (FR-TND-040).
-- Запуск: mysql --default-character-set=utf8 -N -B -u <user> -p <база> < terralab_export.sql
-- Результат кожного запиту зберегти в окремий файл (tubes.txt, methods.txt, analyzer_types.txt, biomaterials.txt) і
-- завантажити на екрані «Міграція з TerraLab» із відповідним видом (kind). Роздільник полів "|"; порожнє значення — None.
--
-- УВАГА: таблиці нижче підтверджено схемою legacy/simplex_mysql_dump (лише структура). Структури пацієнтів, контрагентів
-- і результатів у схемі відсутні/неповні — для них потрібен пакет JSON (terralab-export), який готує інженер за БД замовника;
-- рядки з позначкою "УТОЧНИТИ" не виконувати без звірки назв таблиць і колонок.

-- Формати відповідають зразкам у tests/MedLink.LIS.Tests/Fixtures/terralab/. Назви колонок name/short_name/code/config
-- звірити з legacy/simplex_mysql_dump (у схемі можуть відрізнятися).

-- 1. Типи пробірок: id|назва|повна назва|колір (Delphi TColor)|об'єм
SELECT CONCAT_WS('|', id, name, IFNULL(full_name, name), color, IFNULL(volume, 'None')) FROM dct_lab_tube_type ORDER BY id;

-- 2. Методики: id|код|назва (код може бути None)
SELECT CONCAT_WS('|', id, IFNULL(code, 'None'), name) FROM dct_lab_method_type ORDER BY id;

-- 3. Типи аналізаторів: id|код|назва|конфігурація JSON
SELECT CONCAT_WS('|', id, code, name, IFNULL(config, '{}')) FROM ac_analyzer_type ORDER BY id;

-- 4. Типи біоматеріалу: "id: назва"
SELECT CONCAT(id, ': ', name) FROM dct_lab_biomaterial_type ORDER BY id;

-- 5. УТОЧНИТИ за БД замовника: показники (dct_service + dct_service_lab), контрагенти (dct_partner), пацієнти, результати.
--    Ціль — JSON за описом у docs/TERRALAB_MIGRATION.md (ключі services, partners, patients, results).
-- SELECT s.id, s.code, s.name /* , ... */ FROM dct_service s JOIN dct_service_lab l ON l.id = s.id;
