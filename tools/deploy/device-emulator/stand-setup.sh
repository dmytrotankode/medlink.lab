#!/usr/bin/env bash
# Підключення коннектора та емуляторів приладів до стенду ЛІС /lab-v2 (виконується на сервері стенду, root).
# Обмін іде справжнім шляхом: емулятор (TCP) ↔ коннектор ↔ API ЛІС 127.0.0.1:5191/lab-v2. Див. README.md поруч.
#
# Кроки:  publish   — зібрати коннектор (linux-x64) з репозиторію в /srv/medlink-lab-v2/connector (на машині з dotnet SDK)
#         register  — створити інсталяцію коннектора через API і зареєструвати коннектор (ключ API — лише у файлі даних коннектора)
#         analyzers — приєднати прилади до коннектора й вказати TCP-адреси емуляторів (PUT /analyzers/{id})
#         services  — встановити й запустити systemd-служби коннектора та емуляторів
#         status    — стан служб і приладів
# Змінні: LIS_AUTH_HEADER — заголовок авторизації співробітника-адміністратора для API ЛІС (напр. "Authorization: Bearer …"), не друкується;
#         LIS_URL (http://127.0.0.1:5191/lab-v2), REPO (шлях до репозиторію для publish), PROFILES ("sysmex-xn mindray-bs coag-ca600 cobas-e411").
set -euo pipefail

LIS_URL="${LIS_URL:-http://127.0.0.1:5191/lab-v2}"
API="$LIS_URL/api/v1/lab"
APP_ROOT=/srv/medlink-lab-v2
BIN="$APP_ROOT/connector"
DATA="$APP_ROOT/connector-data"
SVC_USER=medlinklab
PROFILES="${PROFILES:-sysmex-xn mindray-bs coag-ca600 cobas-e411}"
HERE="$(cd "$(dirname "$0")" && pwd)"

# профіль → код приладу на стенді, порт емулятора (емулятор слухає, коннектор підключається), режим замовлень
declare -A CODE=([sysmex-xn]=SYSMEX-XN-1 [mindray-bs]=MINDRAY_BS240 [coag-ca600]=ZONCI_XL1000E [cobas-e411]=COBAS_E411)
declare -A PORT=([sysmex-xn]=47101 [mindray-bs]=47102 [coag-ca600]=47103 [cobas-e411]=47104)
declare -A MODE=([sysmex-xn]=query [mindray-bs]=query [coag-ca600]=download [cobas-e411]=download)

say() { printf '==> %s\n' "$*" >&2; }
die() { echo "ПОМИЛКА: $*" >&2; exit 1; }
api() { # api METHOD PATH [JSON]; заголовок авторизації не друкується
  local m="$1" p="$2" body="${3:-}"
  [ -n "${LIS_AUTH_HEADER:-}" ] || die "задайте LIS_AUTH_HEADER (авторизація адміністратора ЛІС)"
  if [ -n "$body" ]; then curl -fsS -X "$m" -H "$LIS_AUTH_HEADER" -H 'Content-Type: application/json' --data-binary "$body" "$API$p"
  else curl -fsS -X "$m" -H "$LIS_AUTH_HEADER" "$API$p"; fi
}

step_publish() {
  [ -n "${REPO:-}" ] || die "задайте REPO=<шлях до репозиторію>"
  dotnet publish "$REPO/src/MedLink.LabConnector" -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false -o "$BIN"
  id "$SVC_USER" >/dev/null 2>&1 || die "немає користувача $SVC_USER"
  install -d -o "$SVC_USER" -g "$SVC_USER" -m 0750 "$DATA"
  say "коннектор зібрано в $BIN"
}

step_register() {
  if [ -f "$DATA/appsettings.local.json" ]; then say "коннектор уже зареєстровано ($DATA/appsettings.local.json)"; return; fi
  local created key
  created="$(api POST /connectors '{"name":"Стенд — прилади (емулятори)","pollIntervalSec":30,"heartbeatIntervalSec":30}')"
  key="$(printf '%s' "$created" | python3 -c 'import json,sys; print(json.load(sys.stdin)["installKey"])')"
  sudo -u "$SVC_USER" "$BIN/MedLink.LabConnector" setup --server "$LIS_URL" --install-key "$key" --name "Стенд lab-v2" --data-dir "$DATA" --status-port 5193 >/dev/null
  chmod 600 "$DATA/appsettings.local.json"
  say "коннектор зареєстровано; ключ API збережено лише у $DATA/appsettings.local.json"
}

connector_id() { python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["Server"]["ConnectorId"])' "$DATA/appsettings.local.json"; }

step_analyzers() {
  local cid list; cid="$(connector_id)"
  list="$(api GET '/analyzers')"
  for p in $PROFILES; do
    local code="${CODE[$p]}" port="${PORT[$p]}" auto=true
    [ "${MODE[$p]}" = download ] && auto=false
    local body
    body="$(printf '%s' "$list" | python3 - "$code" "$cid" "$port" "$auto" <<'PY'
import json, sys
items = json.load(sys.stdin)
items = items.get("items", items) if isinstance(items, dict) else items
code, cid, port, auto = sys.argv[1], sys.argv[2], int(sys.argv[3]), sys.argv[4] == "true"
a = next((x for x in items if x["code"] == code), None)
if a is None: sys.exit(f"прилад {code} не знайдено")
req = {k: a.get(k) for k in ["code", "name", "analyzerTypeId", "departmentId", "comPort", "baudRate", "parity", "dataBits", "stopBits", "flowControl", "filePath", "filePollSec", "isActive"]}
req.update(connectorId=cid, connectionMode="TCP", tcpHost="127.0.0.1", tcpPort=port, isTcpServer=False, autoQueryOrders=auto, scanner=a.get("scanner"),
           parameterMap=[{k: m.get(k) for k in ["analyzerCode", "testCode", "factor", "offset", "unitOverride", "linearityLow", "linearityHigh", "autoDilutionFactor", "methodCode"]} for m in a["parameterMap"]])
print(a["id"]); print(json.dumps(req, ensure_ascii=False))
PY
)"
    local id="${body%%$'\n'*}" json="${body#*$'\n'}"
    api PUT "/analyzers/$id" "$json" >/dev/null
    printf 'EMU_ARGS=--listen %s --mode %s%s --qc-min 120 --status-min 15 --run-sec 30\n' "$port" "${MODE[$p]}" \
      "$([ "${MODE[$p]}" = query ] && printf ' --lis-feed %s --analyzer-id %s --feed-sec 60' "$DATA" "$id")" > "/etc/medlink/device-emulator-$p.env"
    say "$code: коннектор, 127.0.0.1:$port, режим ${MODE[$p]}"
  done
}

step_services() {
  install -d -m 0755 /etc/medlink
  install -m 0644 "$HERE/medlink-lab-connector-v2.service" /etc/systemd/system/
  install -m 0644 "$HERE/medlink-device-emulator@.service" /etc/systemd/system/
  systemctl daemon-reload
  for p in $PROFILES; do [ -f "/etc/medlink/device-emulator-$p.env" ] || die "спершу крок analyzers"; systemctl enable --now "medlink-device-emulator@$p"; done
  systemctl enable --now medlink-lab-connector-v2
  say "служби запущено"
}

step_status() {
  systemctl --no-pager --lines=0 status medlink-lab-connector-v2 || true
  for p in $PROFILES; do systemctl --no-pager --lines=3 status "medlink-device-emulator@$p" || true; done
  curl -fsS "http://127.0.0.1:5193/status.json" | head -c 2000 || true; echo
}

case "${1:-}" in
  publish) step_publish ;; register) step_register ;; analyzers) step_analyzers ;; services) step_services ;; status) step_status ;;
  *) sed -n '2,12p' "$0"; exit 2 ;;
esac
