# Medlink-LAB (MedLink LIS 4.0) — інструкції для Claude Code

Лабораторна інформаційна система MedLink (модуль evomis). Стек: .NET 8 Web API + EF Core PostgreSQL (`src/MedLink.LIS.Api`), спільна бібліотека (`src/MedLink.LIS.Core`), коннектор аналізаторів (`src/MedLink.LabConnector`), фронтенд Quasar v1.15.3 + Vue 2 (`src/MedLink.LIS.Web`). Без автентифікації користувачів (її надає evomis).

## Джерела істини
- `old-docs/LIS_план_старта_для_разработчика_1.docx` (onboarding-лист, технічного змісту не містить) вказує на реальні джерела, які й є єдиним джерелом істини: `old-docs/original-lis-docs-do-not-edit/docs/00-09*.md` (product brief, architecture, domain model, integration API, analyzer gateway, NFR, constraints, security, open questions, roadmap), `old-docs/old-lis-openspeck/` (specs + changes), `old-docs/ТЗ_ЛІС_переосмислене_v2.pdf` (user, 2026-10-27).
- Не читати і не використовувати інші документи (включно з `LIS_пакет_для_разработчика.docx`), якщо користувач явно не попросить інший файл.
- `docs/API_CONTRACT.md`, `docs/ТЗ_ЛІС_MedLink_v4.md`, `docs/РЕЄСТР_ЗАДАЧ.md` — застарілі, не читати і не використовувати (user, 2026-10-27).

## Команди
- Збірка: `dotnet build MedLink.LIS.sln`; тести: `dotnet test MedLink.LIS.sln` (мають проходити всі).
- Фронтенд: `cd src/MedLink.LIS.Web && npm ci && npm run build`; у wwwroot API: `./build.sh` (Windows `.\build.ps1`).
- Запуск: `./run.sh` або `.\run.cmd` → http://localhost:5055 (SPA), `/swagger`, `/health`.
- Коннектор: `dotnet run --project src/MedLink.LabConnector -- list-profiles | test | preview-order | setup`.

## Правила
- Мова коду англійська, UI/коментарі/повідомлення українською.
- Таблиці та колонки snake_case, GUID-рядки, аудит-колонки як в evomis; тільки типи, сумісні з PostgreSQL.
- Кожна нова можливість: тест у `tests/MedLink.LIS.Tests`, оновлення контракту і ТЗ (розділ з вимогами + скріншот у `docs/screenshots`).
- Не комітити `bin/ obj/ node_modules/ dist/ wwwroot/* App_Data/`.
