# Викладка на стенд

## Програми для підключення приладів

Екран «Аналізатори → Програми для приладів» віддає файли з каталогу `Lab:InstallerDir` (змінна середовища `Lab__InstallerDir`).
Структура каталогу: `catalog.json` + файли пакетів (`*.exe`, `*.deb`, `*.tar.gz`).

1. Зібрати пакети (Windows-хост, потрібні .NET 8 SDK та Inno Setup 6):
   `installers\labconnector\publish.ps1 -Rid win-x64,linux-x64 -BuildInstaller`
   Інсталятор Windows — `installers\labconnector\Output\MedLink_LabConnector_Setup_v<версія>.exe`;
   Linux — архів `medlink-labconnector_<версія>_linux-x64.tar.gz` (каталог `linux-x64` із `install-linux.sh`, зібраний `tar`).
2. Скласти їх в один каталог (локально `artifacts\installers`, у git не потрапляє).
3. Сформувати каталог: `tools\deploy\make-installer-catalog.ps1 -Dir artifacts\installers -Version 4.0.0`
   (розмір береться з файлів, SHA-256 обчислюється).
4. Викласти: `SSH_TARGET=user@host REMOTE_DIR=/var/lib/medlink-lis/installers tools/deploy/upload-connector-installers.sh`
5. На сервері задати `Lab__InstallerDir=<REMOTE_DIR>` у середовищі служби ЛІС і перезапустити її (якщо змінну ще не задано).
