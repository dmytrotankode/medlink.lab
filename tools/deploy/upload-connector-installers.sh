#!/usr/bin/env bash
# Викладає програми для підключення приладів на сервер ЛІС (каталог Lab:InstallerDir).
#   SSH_TARGET=user@host REMOTE_DIR=/var/lib/medlink-lis/installers ./upload-connector-installers.sh [локальний_каталог]
# Секрети не зберігаються: доступ — ключем SSH користувача.
# Скрипт зупиняється на будь-якій помилці копіювання: пакет, що відсутній локально або не доїхав, не пропускається мовчки.
set -euo pipefail
: "${SSH_TARGET:?задайте SSH_TARGET (user@host)}"
: "${REMOTE_DIR:?задайте REMOTE_DIR (значення Lab:InstallerDir на сервері)}"
LOCAL="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)/artifacts/installers}"
[[ -f "$LOCAL/catalog.json" ]] || { echo "Немає $LOCAL/catalog.json — запустіть make-installer-catalog.ps1"; exit 1; }

# файли пакетів — за каталогом, а не за розширенням: кожен запис catalog.json має мати файл
mapfile -t NAMES < <(grep -oE '"fileName"[[:space:]]*:[[:space:]]*"[^"]+"' "$LOCAL/catalog.json" | sed -E 's/.*:[[:space:]]*"([^"]+)"/\1/')
[[ ${#NAMES[@]} -gt 0 ]] || { echo "У $LOCAL/catalog.json немає жодного запису з fileName"; exit 1; }
FILES=()
for n in "${NAMES[@]}"; do
  [[ "$n" == "$(basename "$n")" ]] || { echo "Ім'я файла має бути без шляху: $n"; exit 1; }
  [[ -f "$LOCAL/$n" ]] || { echo "Немає файла $LOCAL/$n, указаного в catalog.json"; exit 1; }
  FILES+=("$LOCAL/$n")
done

ssh "$SSH_TARGET" "mkdir -p '$REMOTE_DIR'"
# спершу файли, потім каталог — щоб запис не з'явився до появи файла
scp "${FILES[@]}" "$SSH_TARGET:$REMOTE_DIR/"
scp "$LOCAL/catalog.json" "$SSH_TARGET:$REMOTE_DIR/catalog.json"
echo "Викладено ${#FILES[@]} файл(ів) і catalog.json в $SSH_TARGET:$REMOTE_DIR. Переконайтесь, що Lab__InstallerDir=$REMOTE_DIR задано в середовищі служби ЛІС."
