#!/usr/bin/env bash
# Коннектор і емулятори приладів для демо-організації ХОКЛ на стенді ЛІС /lab-v2 (виконується на сервері стенду, root).
# Коннектор «Коннектор ургентної лабораторії» засіяний сідером ХОКЛ (PENDING); до нього приєднуються прилади КДЛ ХОКЛ на емуляторах.
# Кроки: register | analyzers | emuenv (лише параметри емуляторів) | services | status. Коннектор має бути вже зібраний (stand-setup.sh publish).
# Змінні: LIS_AUTH_HEADER — заголовок авторизації адміністратора ХОКЛ для API ЛІС, не друкується;
#         LIS_URL (http://127.0.0.1:5191/lab-v2), STATUS_PORT (5197), PG_CONTAINER (medlink-lab-v2-pg), PG_DB (lis_v3).
set -euo pipefail
LIS_URL="${LIS_URL:-http://127.0.0.1:5191/lab-v2}"
API="$LIS_URL/api/v1/lab"
APP_ROOT=/srv/medlink-lab-v2
BIN="$APP_ROOT/connector"
DATA="$APP_ROOT/connector-data-hokl"
SVC_USER=medlinklab
STATUS_PORT="${STATUS_PORT:-5197}"
PG_CONTAINER="${PG_CONTAINER:-medlink-lab-v2-pg}"
PG_DB="${PG_DB:-lis_v3}"
CONNECTOR_NAME="Коннектор ургентної лабораторії"
HOKL_TENANT=0c0f1a00-0000-4000-8000-0000000000c1   # HoklDemoSeeder.DefaultTenantId
PROFILES="sysmex-xn coag-ca600 cobas-e411"
QC_AT="${QC_AT:-07:40,13:40}"
# файли команд оператора стенду (qc-now, qc-fail, offline 10, online, sample-error 1): echo qc-now > $CONTROL_DIR/hokl-<профіль>.cmd
CONTROL_DIR="${CONTROL_DIR:-/var/lib/medlink-device-emulator}"
HERE="$(cd "$(dirname "$0")" && pwd)"
declare -A CODE=([sysmex-xn]=OKL-HEMA [coag-ca600]=OKL-COAG [cobas-e411]=OKL-COBAS-E402)
declare -A PORT=([sysmex-xn]=47111 [coag-ca600]=47113 [cobas-e411]=47114)
declare -A MODE=([sysmex-xn]=query [coag-ca600]=download [cobas-e411]=download)
# Карти каналів засіває сідер ХОКЛ; запасний варіант для старих баз — з приладу того ж типу (довідник) або явна (Sysmex XN — як SYSMEX-XN-1)
declare -A MAPFROM=([sysmex-xn]="" [coag-ca600]=ZONCI_XL1000E [cobas-e411]=COBAS_E411)
SYSMEX_MAP='HCT:HCT HGB:HGB LYMPH%:LYMPH_PCT MCH:MCH MCHC:MCHC MCV:MCV NEUT%:NEUT_PCT PLT:PLT RBC:RBC WBC:WBC'

say() { printf '==> %s\n' "$*" >&2; }
die() { echo "ПОМИЛКА: $*" >&2; exit 1; }
api() { # api METHOD PATH [JSON]; заголовок авторизації не друкується
  local m="$1" p="$2" body="${3:-}"
  [ -n "${LIS_AUTH_HEADER:-}" ] || die "задайте LIS_AUTH_HEADER (авторизація адміністратора ХОКЛ)"
  if [ -n "$body" ]; then curl -fsS -X "$m" -H "$LIS_AUTH_HEADER" -H 'Content-Type: application/json' --data-binary "$body" "$API$p"
  else curl -fsS -X "$m" -H "$LIS_AUTH_HEADER" "$API$p"; fi
}

step_register() {
  install -d -o "$SVC_USER" -g "$SVC_USER" -m 0750 "$DATA"
  if [ -f "$DATA/appsettings.local.json" ]; then say "коннектор ХОКЛ уже зареєстровано ($DATA/appsettings.local.json)"; return; fi
  local key
  # одноразовий ключ інсталяції з бази (не друкується); після setup ключ позначається використаним
  key="$(docker exec "$PG_CONTAINER" psql -U postgres -d "$PG_DB" -t -A -c "select install_key from lab_connector_installation where tenant_id::text='$HOKL_TENANT' and name='$CONNECTOR_NAME' and status='PENDING' and not install_key_used limit 1")"
  [ -n "$key" ] || die "PENDING-інсталяцію «$CONNECTOR_NAME» не знайдено"
  sudo -u "$SVC_USER" "$BIN/MedLink.LabConnector" setup --server "$LIS_URL" --install-key "$key" --name "$CONNECTOR_NAME" --data-dir "$DATA" --status-port "$STATUS_PORT" >/dev/null
  chmod 600 "$DATA/appsettings.local.json"
  say "коннектор ХОКЛ зареєстровано; ключ API лише у $DATA/appsettings.local.json"
}

connector_id() { python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["Server"]["ConnectorId"])' "$DATA/appsettings.local.json"; }

step_analyzers() {
  local cid list; cid="$(connector_id)"
  list="$(api GET '/analyzers')"
  install -d -m 0755 /etc/medlink
  for p in $PROFILES; do
    local code="${CODE[$p]}" port="${PORT[$p]}" auto=true
    [ "${MODE[$p]}" = download ] && auto=false
    local body
    body="$(printf '%s' "$list" | python3 "$HERE/analyzer_req.py" "$code" "$cid" "$port" "$auto" "${MAPFROM[$p]}" "$([ "$p" = sysmex-xn ] && echo "$SYSMEX_MAP")")"
    local id="${body%%$'\n'*}" json="${body#*$'\n'}"
    api PUT "/analyzers/$id" "$json" >/dev/null
    write_env "$p" "$id"
    say "$code: коннектор ХОКЛ, 127.0.0.1:$port, режим ${MODE[$p]}"
  done
}

# EMU_ARGS приладу: ВКЯ за розкладом лабораторії (07:40 і 13:40 за Києвом) лотами, зареєстрованими в ХОКЛ (--qc-lots lis; раніше емулятор
# надсилав лоти профілю, яких у довіднику ХОКЛ немає, і ЛІС відхиляла контроль «Лот ВКЯ … не знайдено»), провал Вестгарда раз на добу
# на одному з трьох приладів, без розрахункових MCV/MCH/MCHC, файл команд оператора стенду
write_env() {
  local p="$1" id="$2" i=0 n=0 q
  for q in $PROFILES; do [ "$q" = "$p" ] && i=$n; n=$((n + 1)); done
  install -d -m 0755 /etc/medlink "$CONTROL_DIR"
  printf 'EMU_ARGS=--listen %s --mode %s %s --analyzer-id %s --qc-lots lis --qc-at %s --qc-tz Europe/Kyiv --qc-fail-rota %s/%s --control-file %s --status-min 15 --run-sec 30\n' \
    "${PORT[$p]}" "${MODE[$p]}" "$([ "${MODE[$p]}" = query ] && printf -- '--lis-feed %s --received-only --feed-sec 60' "$DATA" || printf -- '--lis-data %s' "$DATA")" \
    "$id" "$QC_AT" "$i" "$n" "$CONTROL_DIR/hokl-$p.cmd" > "/etc/medlink/device-emulator-hokl-$p.env"
}

# лише переписати EMU_ARGS (id приладу — з бази), без змін приладів через API; далі перезапуск емуляторів ХОКЛ
step_emuenv() {
  local id
  for p in $PROFILES; do
    id="$(docker exec "$PG_CONTAINER" psql -U postgres -d "$PG_DB" -t -A -c "select id from lab_analyzer where tenant_id::text='$HOKL_TENANT' and code='${CODE[$p]}' and record_state<>4 limit 1")"
    [ -n "$id" ] || die "прилад ${CODE[$p]} ХОКЛ не знайдено"
    write_env "$p" "$id"
    say "${CODE[$p]}: /etc/medlink/device-emulator-hokl-$p.env"
  done
  say "перезапустіть: systemctl restart 'medlink-device-emulator-hokl@*'"
}

step_services() {
  sed -e "s/--status-port [0-9]*/--status-port $STATUS_PORT/" "$HERE/medlink-lab-connector-v2-hokl.service" > /etc/systemd/system/medlink-lab-connector-v2-hokl.service
  install -m 0644 "$HERE/medlink-device-emulator-hokl@.service" /etc/systemd/system/
  chmod 0644 /etc/systemd/system/medlink-lab-connector-v2-hokl.service
  systemctl daemon-reload
  for p in $PROFILES; do [ -f "/etc/medlink/device-emulator-hokl-$p.env" ] || die "спершу крок analyzers"; systemctl enable --now "medlink-device-emulator-hokl@$p"; done
  systemctl enable --now medlink-lab-connector-v2-hokl
  say "служби ХОКЛ запущено"
}

step_status() {
  systemctl is-active medlink-lab-connector-v2-hokl || true
  for p in $PROFILES; do systemctl is-active "medlink-device-emulator-hokl@$p" || true; done
  curl -fsS "http://127.0.0.1:$STATUS_PORT/status.json" | head -c 2000 || true; echo
}

case "${1:-}" in
  register) step_register ;; analyzers) step_analyzers ;; emuenv) step_emuenv ;; services) step_services ;; status) step_status ;;
  *) sed -n '2,6p' "$0"; exit 2 ;;
esac
