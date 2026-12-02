#!/usr/bin/env bash
# Викладає програми для підключення приладів на сервер ЛІС (каталог Lab:InstallerDir).
#   SSH_TARGET=user@host REMOTE_DIR=/var/lib/medlink-lis/installers ./upload-connector-installers.sh [локальний_каталог]
# Секрети не зберігаються: доступ — ключем SSH користувача.
set -euo pipefail
: "${SSH_TARGET:?задайте SSH_TARGET (user@host)}"
: "${REMOTE_DIR:?задайте REMOTE_DIR (значення Lab:InstallerDir на сервері)}"
LOCAL="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)/artifacts/installers}"
[[ -f "$LOCAL/catalog.json" ]] || { echo "Немає $LOCAL/catalog.json — запустіть make-installer-catalog.ps1"; exit 1; }
ssh "$SSH_TARGET" "mkdir -p '$REMOTE_DIR'"
# спершу файли, потім каталог — щоб запис не з'явився до появи файла
scp "$LOCAL"/*.exe "$LOCAL"/*.deb "$LOCAL"/*.tar.gz "$SSH_TARGET:$REMOTE_DIR/" 2>/dev/null || true
scp "$LOCAL/catalog.json" "$SSH_TARGET:$REMOTE_DIR/catalog.json"
echo "Викладено в $SSH_TARGET:$REMOTE_DIR. Переконайтесь, що Lab__InstallerDir=$REMOTE_DIR задано в середовищі служби ЛІС."
