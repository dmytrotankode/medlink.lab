#!/usr/bin/env bash
# Підключення коннектора та емуляторів приладів до стенду ЛІС /lab-v2 (виконується на сервері стенду, root).
# Обмін іде справжнім шляхом: емулятор (TCP) ↔ коннектор ↔ API ЛІС 127.0.0.1:5191/lab-v2. Див. README.md поруч.
#
# Кроки:  publish   — зібрати коннектор (linux-x64) з репозиторію в /srv/medlink-lab-v2/connector (на машині з dotnet SDK)
#         register  — створити інсталяцію коннектора через API і зареєструвати коннектор (ключ API — лише у файлі даних коннектора)
#         analyzers — приєднати прилади до коннектора й вказати TCP-адреси емуляторів (PUT /analyzers/{id})
#         emuenv    — лише переписати параметри емуляторів (/etc/medlink/device-emulator-*.env) без змін приладів (id — з бази)
#         services — встановити й запустити systemd-служби коннектора та емуляторів
#         status    — стан служб і приладів
# Змінні: LIS_AUTH_HEADER — заголовок авторизації співробітника-адміністратора для API ЛІС (напр. "Authorization: Bearer …"), не друкується;
#         LIS_URL (http://127.0.0.1:5191/lab-v2), REPO (шлях до репозиторію для publish), PROFILES ("sysmex-xn mindray-bs coag-ca600 cobas-e411"),
#         STATUS_PORT — порт сторінки стану коннектора (типово 5196; ХОКЛ — 5197, див. stand-setup-hokl.sh).
set -euo pipefail

LIS_URL="${LIS_URL:-http://127.0.0.1:5191/lab-v2}"
API="$LIS_URL/api/v1/lab"
APP_ROOT=/srv/medlink-lab-v2
BIN="$APP_ROOT/connector"
DATA="$APP_ROOT/connector-data"
SVC_USER=medlinklab
PROFILES="${PROFILES:-sysmex-xn mindray-bs coag-ca600 cobas-e411}"
# порт сторінки стану коннектора (127.0.0.1); 5193 на сервері стенду зайнятий іншою службою
STATUS_PORT="${STATUS_PORT:-5196}"
PG_CONTAINER="${PG_CONTAINER:-medlink-lab-v2-pg}"
PG_DB="${PG_DB:-lis_v3}"
QC_AT="${QC_AT:-07:40,13:40}"
# файли команд оператора стенду (qc-now, qc-fail, offline 10, online, sample-error 1): echo qc-now > $CONTROL_DIR/kdl-<профіль>.cmd
CONTROL_DIR="${CONTROL_DIR:-/var/lib/medlink-device-emulator}"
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
  created="$(api POST /connectors '{"name":"Шлюз приладів КДЛ","pollIntervalSec":30,"heartbeatIntervalSec":30}')"
  key="$(printf '%s' "$created" | python3 -c 'import json,sys; print(json.load(sys.stdin)["installKey"])')"
  sudo -u "$SVC_USER" "$BIN/MedLink.LabConnector" setup --server "$LIS_URL" --install-key "$key" --name "kdl-gw-01" --data-dir "$DATA" --status-port "$STATUS_PORT" >/dev/null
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
    body="$(printf '%s' "$list" | python3 "$HERE/analyzer_req.py" "$code" "$cid" "$port" "$auto")"
    local id="${body%%$'\n'*}" json="${body#*$'\n'}"
    api PUT "/analyzers/$id" "$json" >/dev/null
    write_env "$p" "$id"
    say "$code: коннектор, 127.0.0.1:$port, режим ${MODE[$p]}"
  done
}

# EMU_ARGS приладу: ВКЯ за розкладом лабораторії (07:40 і 13:40 за Києвом) лотами з ЛІС, провал Вестгарда раз на добу на одному
# приладі (ротація за порядком у PROFILES), без розрахункових MCV/MCH/MCHC, файл команд оператора стенду
write_env() {
  local p="$1" id="$2" i=0 n=0 q
  for q in $PROFILES; do [ "$q" = "$p" ] && i=$n; n=$((n + 1)); done
  install -d -m 0755 /etc/medlink "$CONTROL_DIR"
  printf 'EMU_ARGS=--listen %s --mode %s %s --analyzer-id %s --qc-lots lis --qc-at %s --qc-tz Europe/Kyiv --qc-fail-rota %s/%s --control-file %s --status-min 15 --run-sec 30\n' \
    "${PORT[$p]}" "${MODE[$p]}" "$([ "${MODE[$p]}" = query ] && printf -- '--lis-feed %s --received-only --feed-sec 60' "$DATA" || printf -- '--lis-data %s' "$DATA")" \
    "$id" "$QC_AT" "$i" "$n" "$CONTROL_DIR/kdl-$p.cmd" > "/etc/medlink/device-emulator-$p.env"
}

# лише переписати EMU_ARGS (id приладу — з бази за коннектором), без змін приладів через API; далі перезапуск емуляторів
step_emuenv() {
  local cid id; cid="$(connector_id)"
  for p in $PROFILES; do
    id="$(docker exec "$PG_CONTAINER" psql -U postgres -d "$PG_DB" -t -A -c "select id from lab_analyzer where connector_id='$cid' and code='${CODE[$p]}' and record_state<>4 limit 1")"
    [ -n "$id" ] || die "прилад ${CODE[$p]} коннектора не знайдено"
    write_env "$p" "$id"
    say "${CODE[$p]}: /etc/medlink/device-emulator-$p.env"
  done
  say "перезапустіть: systemctl restart 'medlink-device-emulator@*'"
}

step_services() {
  install -d -m 0755 /etc/medlink
  sed -e "s/--status-port [0-9]*/--status-port $STATUS_PORT/" "$HERE/medlink-lab-connector-v2.service" > /etc/systemd/system/medlink-lab-connector-v2.service
  chmod 0644 /etc/systemd/system/medlink-lab-connector-v2.service
  install -m 0644 "$HERE/medlink-device-emulator@.service" /etc/systemd/system/
  systemctl daemon-reload
  for p in $PROFILES; do [ -f "/etc/medlink/device-emulator-$p.env" ] || die "спершу крок analyzers"; systemctl enable --now "medlink-device-emulator@$p"; done
  systemctl enable --now medlink-lab-connector-v2
  say "служби запущено"
}

step_status() {
  systemctl --no-pager --lines=0 status medlink-lab-connector-v2 || true
  for p in $PROFILES; do systemctl --no-pager --lines=3 status "medlink-device-emulator@$p" || true; done
  curl -fsS "http://127.0.0.1:$STATUS_PORT/status.json" | head -c 2000 || true; echo
}

case "${1:-}" in
  publish) step_publish ;; register) step_register ;; analyzers) step_analyzers ;; emuenv) step_emuenv ;; services) step_services ;; status) step_status ;;
  *) sed -n '2,13p' "$0"; exit 2 ;;
esac
