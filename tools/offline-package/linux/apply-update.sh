#!/usr/bin/env bash
# MedLink LIS — застосування оновлення, підготовленого адміністратором на екрані «Версія й оновлення» (FR-TND-021).
# Екран кладе в каталог пакетів файл pending/apply.json і перед цим робить резервну копію даних (PRE_UPDATE).
# Скрипт: перевіряє контрольну суму пакета, зупиняє службу, робить копію каталогу застосунку, розгортає пакет, запускає службу
# і чекає /health. Міграції БД застосунок виконує сам при запуску. Невдача — автоматичний відкат файлів застосунку.
#   sudo bash /opt/medlink-lis/apply-update.sh
set -euo pipefail
UPDATES=${LIS_UPDATES_DIR:-/var/lib/medlink-lis/updates}
APP=${LIS_APP_DIR:-/opt/medlink-lis/app}
PORT=$(grep -oP 'Url=http://0\.0\.0\.0:\K[0-9]+' /etc/medlink-lis/app.env 2>/dev/null || echo 5055)
PENDING="$UPDATES/pending/apply.json"
[ "$(id -u)" = 0 ] || { echo "Запустіть від root." >&2; exit 1; }
[ -f "$PENDING" ] || { echo "Немає підготовленого оновлення ($PENDING). Підготуйте його на екрані «Версія й оновлення»." >&2; exit 1; }

json() { python3 -c "import json,sys; print(json.load(open('$PENDING'))['$1'])"; }
VERSION=$(json version); PACKAGE=$(json package); SHA=$(json sha256)
ZIP="$UPDATES/$PACKAGE"
[ -f "$ZIP" ] || { echo "Пакет $ZIP відсутній." >&2; exit 1; }
if [ "$SHA" != "None" ] && [ -n "$SHA" ]; then
  ACTUAL=$(sha256sum "$ZIP" | cut -d' ' -f1)
  [ "$ACTUAL" = "$SHA" ] || { echo "Контрольна сума пакета не збігається — оновлення скасовано." >&2; exit 1; }
fi

echo "== Оновлення до $VERSION"
STAMP=$(date +%Y%m%d-%H%M%S); ROLLBACK="/var/lib/medlink-lis/rollback-$STAMP"
systemctl stop medlink-lis
mkdir -p "$ROLLBACK"; cp -a "$APP/." "$ROLLBACK/"
STAGE=$(mktemp -d); unzip -q "$ZIP" -d "$STAGE"
# у пакеті файли застосунку лежать у каталозі app/ (поруч update.json); якщо його немає — весь вміст, крім update.json
SRC="$STAGE"; [ -d "$STAGE/app" ] && SRC="$STAGE/app"
cp -a "$SRC/." "$APP/"; rm -f "$APP/update.json"
chmod +x "$APP/MedLink.LIS.Api"; chown -R medlinklis:medlinklis "$APP"; rm -rf "$STAGE"
systemctl start medlink-lis

for i in $(seq 1 90); do curl -fsS "http://127.0.0.1:$PORT/health" 2>/dev/null | grep -q Healthy && { echo "Оновлено до $VERSION. Копія попередньої версії: $ROLLBACK"; exit 0; }; sleep 2; done
echo "Нова версія не запустилась — відкат файлів застосунку." >&2
systemctl stop medlink-lis || true
find "$APP" -mindepth 1 -delete; cp -a "$ROLLBACK/." "$APP/"; chown -R medlinklis:medlinklis "$APP"
systemctl start medlink-lis
echo "Відкат виконано. Дані відновлюйте з резервної копії PRE_UPDATE (екран «Обслуговування БД») лише за потреби." >&2
exit 1
