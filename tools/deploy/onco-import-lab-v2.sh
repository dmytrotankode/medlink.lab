#!/usr/bin/env bash
# Імпорт довідників Онкоцентру (EXPORT_ONCO_LAB) у єдиний стенд ЛІС /lab-v2 на 94.130.180.117:
# служба medlink-lab-v2 (127.0.0.1:5191, PathBase=/lab-v2), БД lis_v3 у контейнері medlink-lab-v2-pg (127.0.0.1:5444), код /srv/medlink-lab-v2/app.
# Адаптація tools/demo/server/onco-import-on-stand.sh (гілка fb-demo-stand, стенд /lab). Документація: docs/ONCO_IMPORT.md.
# Запуск з ПК розробника (Git Bash), з кореня репозиторію:
#   DRY_RUN=0 WINDOW_OK=1 bash tools/deploy/onco-import-lab-v2.sh <крок>     (за замовчуванням DRY_RUN=1: ssh/scp лише друкуються)
#
# Кроки: preflight | upload-export | backup | analyze | dryrun | apply (CONFIRM_APPLY=1) | rerun | verify | rollback | all
# Змінні: DRY_RUN, WINDOW_OK=1, CONFIRM_APPLY=1, TENANT=<GUID> (якщо порожнє — єдиний тенант БД), ONCO_DIR, NO_OBS=1, MAX_LOAD (2.0), MIN_MEM_MB (1500).
# Правила: прод (medlink-api, medlink-pg, medlink-redis, PG 5432/5434) не чіпається; службу не зупиняємо; імпорт — окремий процес під користувачем
# служби (medlinklab) через systemd-run (MemoryMax=1G, CPUQuota=100%, Nice) і flock /srv/work/.heavy.lock; ALTER ROLE ... BYPASSRLS НЕ використовується
# (CLI працює ролью lab_app з ConnectionStrings служби); паролі ніде не друкуються. Читання/дамп БД — роль postgres усередині контейнера.
set -euo pipefail

HOST="${DEMO_HOST:-root@94.130.180.117}"
KEY="${DEMO_SSH_KEY:-$HOME/.ssh/medone_ed25519}"
HEAVY_LOCK="${DEMO_HEAVY_LOCK:-/srv/work/.heavy.lock}"
WORK="${ONCO_WORK:-/srv/work/lab-import}"
BACKUPS="${ONCO_BACKUPS:-/srv/work/backups}"
DRY_RUN="${DRY_RUN:-1}"
ONCO_DIR="${ONCO_DIR:-/c/__MEDLINK___/EXPORT_ONCO_LAB}"
F_LOCAL="1_local_analyzer_services.json"; F_EH="2_ehealth_lab_services.json"
SSH_OPTS=(-i "$KEY" -o BatchMode=yes -o StrictHostKeyChecking=accept-new -o ConnectTimeout=15)

say() { printf '==> %s\n' "$*" >&2; }
die() { echo "ПОМИЛКА: $*" >&2; exit 1; }
dry() { [ "$DRY_RUN" = 1 ]; }
need_window() { dry && return 0; [ "${WINDOW_OK:-0}" = 1 ] || die "крок з навантаженням/записом: задайте WINDOW_OK=1 (сервер спільний)"; }

emit_remote_lib() { cat <<'REMOTE_LIB'
#!/usr/bin/env bash
# Серверна частина імпорту Онкоцентру в стенд /lab-v2. Паролі не друкує.
set -euo pipefail
WORK="${ONCO_WORK:-/srv/work/lab-import}"; BACKUPS="${ONCO_BACKUPS:-/srv/work/backups}"
SVC=medlink-lab-v2; SVC_USER=medlinklab; APP_DIR=/srv/medlink-lab-v2/app; APP_ENV=/srv/medlink-lab-v2/app.env
STAND_DLL="$APP_DIR/MedLink.LIS.Api.dll"; PORT=5191; PGC=medlink-lab-v2-pg; DB=lis_v3; PREFIX=v2-
MAX_LOAD="${MAX_LOAD:-2.0}"; MIN_MEM_MB="${MIN_MEM_MB:-1500}"
DOTNET=/usr/local/bin/dotnet; [ -x "$DOTNET" ] || DOTNET="$(command -v dotnet || true)"
say() { printf '== %s\n' "$*"; }
die() { echo "ПОМИЛКА: $*" >&2; exit 1; }
umask 077; mkdir -p "$WORK/reports" "$BACKUPS"

# env для CLI: копія app.env без Urls/Kestrel/PathBase (0600, власник — користувач служби); значення не друкуються
build_env() {
  { grep -vE '^(Urls|Kestrel__|PathBase|ASPNETCORE_URLS)' "$APP_ENV" || true
    echo "ASPNETCORE_ENVIRONMENT=Production"; echo "DOTNET_ROLL_FORWARD=Major"
    echo "Lab__SeedDemoData=false"; echo "Lab__DemoExtended=false"
    echo "Logging__LogLevel__Default=Warning"; echo "Logging__LogLevel__Microsoft=Warning"; echo "DOTNET_CLI_HOME=/tmp/onco-import-home"
  } > "$WORK/service.env"
  chown "$SVC_USER":"$SVC_USER" "$WORK/service.env"; chmod 600 "$WORK/service.env"
}
# читання БД: роль postgres у контейнері (лише SELECT; обходить RLS тільки для звірки лічильників, не для імпорту)
psql_ro() { docker exec -i "$PGC" psql -U postgres -d "$DB" -v ON_ERROR_STOP=1 -At "$@"; }
tenants() { psql_ro -F ' | ' -c "select id, name from tn_tenant order by created_at"; }
pick_tenant() {
  if [ -n "${TENANT:-}" ]; then echo "$TENANT"; return; fi
  local n; n="$(tenants | wc -l)"; [ "$n" = 1 ] || { echo "У БД $n тенантів — задайте TENANT=<GUID>:" >&2; tenants >&2; exit 2; }
  tenants | cut -d' ' -f1
}
counts() {
  local t="$1" tb
  for tb in lab_test_profile lab_test_definition lab_reference_layer lab_test_profile_item lab_analyzer; do
    printf '%s total=%s active=%s\n' "$tb" "$(psql_ro -c "select count(*) from $tb where tenant_id='$t'")" "$(psql_ro -c "select count(*) from $tb where tenant_id='$t' and record_state=2")"
  done
  printf 'lab_reference_layer onco_source=%s\n' "$(psql_ro -c "select count(*) from lab_reference_layer where tenant_id='$t' and source like 'Імпорт довідників Онкоцентру%'")"
  printf 'lab_method_type(global) total=%s\n' "$(psql_ro -c "select count(*) from lab_method_type")"
}
has_onco() { [ "$(strings -el "$1" 2>/dev/null | grep -cF -- --onco-import)" -gt 0 ]; }
run_cli() { # run_cli <ім'я-звіту> <аргументи...>
  local rep="$1"; shift; has_onco "$STAND_DLL" || die "код стенда не містить --onco-import"; build_env
  chmod 711 "$WORK"; chown "$SVC_USER":"$SVC_USER" "$WORK/reports" "$WORK/export" 2>/dev/null || true
  systemd-run --quiet --wait --collect --pipe --unit "onco-import-v2-$$" -p User="$SVC_USER" -p EnvironmentFile="$WORK/service.env" \
    -p WorkingDirectory="$APP_DIR" -p MemoryMax=1G -p CPUQuota=100% -p Nice=15 -p IOSchedulingClass=idle -p NoNewPrivileges=true \
    "$DOTNET" "$STAND_DLL" --onco-import --local "$WORK/export/1_local_analyzer_services.json" --ehealth "$WORK/export/2_ehealth_lab_services.json" \
    --report "$WORK/reports/$rep" "$@"
}
obs_flag() { if [ "${NO_OBS:-0}" = 1 ]; then echo --no-observation-tests; fi; }

case "${1:-}" in
preflight)
  say "навантаження: $(cut -d' ' -f1-3 /proc/loadavg), ядер: $(nproc); поріг MAX_LOAD=$MAX_LOAD"
  if awk -v l="$(cut -d' ' -f1 /proc/loadavg)" -v m="$MAX_LOAD" 'BEGIN{exit !(l+0>m+0)}'; then die "навантаження вище порога"; fi
  avail="$(awk '/MemAvailable/{printf "%d",$2/1024}' /proc/meminfo)"; say "вільна пам'ять: ${avail} МБ (потрібно >= $MIN_MEM_MB)"; [ "$avail" -ge "$MIN_MEM_MB" ] || die "мало пам'яті"
  say "диск: $(df -h --output=avail,target "$WORK" | tail -1)"
  say "служба $SVC: $(systemctl is-active $SVC); health: $(curl -s -m 5 http://127.0.0.1:$PORT/lab-v2/health | cut -c1-120)"
  say "DLL стенда: $(stat -c '%y  %s байт' "$STAND_DLL"); $(has_onco "$STAND_DLL" && echo 'МІСТИТЬ --onco-import' || echo 'НЕ містить --onco-import')"
  say "dotnet: $("$DOTNET" --list-runtimes 2>/dev/null | grep AspNetCore | tr '\n' ' ')"
  say "БД $DB (контейнер $PGC): $(psql_ro -c "select pg_size_pretty(pg_database_size(current_database()))")"
  say "останні міграції EF: $(psql_ro -c 'select "MigrationId" from "__EFMigrationsHistory" order by 1 desc limit 3' 2>&1 | tr '\n' ' ')"
  say "тенанти:"; tenants | sed 's/^/   /'
  T="$(pick_tenant)"; say "тенант для імпорту: $T"
  say "експорт: $(ls -l --time-style=+%F "$WORK/export" 2>/dev/null | tail -n +2 | awk '{print $7,$5}' | tr '\n' ';')"
  counts "$T" | tee "$WORK/reports/${PREFIX}counts-before.txt" | sed 's/^/   /'
  ;;
backup)
  stamp="$(date +%Y%m%d-%H%M%S)"; out="$BACKUPS/lab-v2-${DB}-pre-onco-${stamp}.dump"; tmp="$out.part"
  free_mb="$(df -m --output=avail "$BACKUPS" | tail -1 | tr -d ' ')"; dbb="$(psql_ro -c 'select pg_database_size(current_database())/1048576')"
  say "вільно ${free_mb} МБ, БД ${dbb} МБ"; [ "$free_mb" -gt $((dbb + 500)) ] || die "мало місця для дампа"
  trap 'rm -f "$tmp" "$tmp.list"' EXIT
  nice -n 15 ionice -c3 docker exec "$PGC" pg_dump -U postgres --format=custom --compress=6 --no-owner "$DB" > "$tmp"
  size="$(stat -c %s "$tmp")"; [ "$size" -gt 10000 ] || die "дамп підозріло малий ($size байт)"
  docker exec -i "$PGC" pg_restore --list < "$tmp" > "$tmp.list"
  grep -q ' lab_order ' "$tmp.list" || die "у дампі немає lab_order"
  grep -q ' lab_reference_layer ' "$tmp.list" || die "у дампі немає lab_reference_layer"
  mv "$tmp" "$out"; rm -f "$tmp.list"; trap - EXIT; chmod 600 "$out"; sha256sum "$out" > "$out.sha256"
  echo "$out" > "$WORK/reports/${PREFIX}last-backup.txt"; say "OK: $out ($(numfmt --to=iec "$size")); sha256 у $out.sha256"
  ;;
analyze) run_cli ${PREFIX}onco-analyze.json --analyze-only $(obs_flag) ;;
dryrun)
  T="$(pick_tenant)"; run_cli ${PREFIX}onco-dry-run.json --tenant "$T" $(obs_flag) | tee "$WORK/reports/${PREFIX}onco-dry-run.log"
  say "звіт: $WORK/reports/${PREFIX}onco-dry-run.json"
  ;;
apply)
  [ "${CONFIRM_APPLY:-0}" = 1 ] || die "немає CONFIRM_APPLY=1"
  b="$(cat "$WORK/reports/${PREFIX}last-backup.txt" 2>/dev/null || true)"; [ -n "$b" ] && [ -s "$b" ] || die "немає бекапа (крок backup)"
  [ -n "$(find "$b" -mmin "-${BACKUP_MAX_AGE_MIN:-240}")" ] || die "бекап старший за ${BACKUP_MAX_AGE_MIN:-240} хв"
  python3 - "$WORK/reports/${PREFIX}onco-dry-run.json" <<'PY' || die "dry-run відсутній або FAILED — apply заборонено"
import json,sys; r=json.load(open(sys.argv[1])); sys.exit(0 if r.get("status")!="FAILED" and r.get("dryRun") else 1)
PY
  T="$(pick_tenant)"; run_cli ${PREFIX}onco-apply.json --tenant "$T" --apply $(obs_flag) | tee "$WORK/reports/${PREFIX}onco-apply.log"
  ;;
rerun)
  T="$(pick_tenant)"; run_cli ${PREFIX}onco-rerun.json --tenant "$T" --apply $(obs_flag) | tee "$WORK/reports/${PREFIX}onco-rerun.log"
  python3 - "$WORK/reports/${PREFIX}onco-rerun.json" <<'PY'
import json,sys
r=json.load(open(sys.argv[1])); bad=[(k,v["created"],v["updated"]) for k,v in r["totals"].items() if v["created"] or v["updated"]]
broken = bool(bad) or r.get("status")=="FAILED"
print("ІДЕМПОТЕНТНІСТЬ:", "ПОРУШЕНА " + str(bad) if broken else "OK - повторний запуск нічого не створив і не оновив")
sys.exit(1 if broken else 0)
PY
  ;;
verify)
  T="$(pick_tenant)"; counts "$T" | tee "$WORK/reports/${PREFIX}counts-after.txt"
  say "різниця до/після (< було, > стало):"; diff "$WORK/reports/${PREFIX}counts-before.txt" "$WORK/reports/${PREFIX}counts-after.txt" || true
  h="$(curl -s -m 5 http://127.0.0.1:$PORT/lab-v2/health)"; say "health: $(echo "$h" | cut -c1-160)"; echo "$h" | grep -q Healthy || die "health не Healthy"
  say "служба: $(systemctl is-active $SVC)"
  ;;
*) die "невідома дія ${1:-}" ;;
esac
REMOTE_LIB
}

rsh() { if dry; then echo "[dry-run ssh $HOST] $*" >&2; return 0; fi; ssh "${SSH_OPTS[@]}" "$HOST" "$@"; }
rcp() { if dry; then echo "[dry-run scp] $1 -> $HOST:$2" >&2; return 0; fi; scp "${SSH_OPTS[@]}" "$1" "$HOST:$2"; }
push_lib() {
  rsh "umask 077; mkdir -p '$WORK' '$WORK/reports' '$BACKUPS' && chmod 711 '$WORK' && chmod 700 '$BACKUPS'"
  if dry; then echo "[dry-run] remote-lib.sh ($(emit_remote_lib | wc -l) рядків; bash -n: $(emit_remote_lib | bash -n && echo OK || echo FAIL))" >&2
  else emit_remote_lib | ssh "${SSH_OPTS[@]}" "$HOST" "cat > '$WORK/remote-lib.sh' && chmod 700 '$WORK/remote-lib.sh'"; fi
}
FWD="ONCO_WORK='$WORK' ONCO_BACKUPS='$BACKUPS' TENANT='${TENANT:-}' NO_OBS='${NO_OBS:-0}' CONFIRM_APPLY='${CONFIRM_APPLY:-0}' MAX_LOAD='${MAX_LOAD:-2.0}' MIN_MEM_MB='${MIN_MEM_MB:-1500}'"
rlib() { push_lib; rsh "env $FWD flock -w 1800 '$HEAVY_LOCK' '$WORK/remote-lib.sh' $1"; }

step_upload_export() {
  say "upload-export: лише два JSON, права 700/600"
  local f l r
  for f in "$F_LOCAL" "$F_EH"; do [ -f "$ONCO_DIR/$f" ] || { dry && echo "[dry-run] немає $ONCO_DIR/$f" >&2 || die "немає $ONCO_DIR/$f"; }; done
  rsh "umask 077; mkdir -p '$WORK/export' && chmod 700 '$WORK/export'"
  for f in "$F_LOCAL" "$F_EH"; do
    rcp "$ONCO_DIR/$f" "$WORK/export/$f"
    if ! dry; then
      l="$(sha256sum "$ONCO_DIR/$f" | cut -d' ' -f1)"; r="$(rsh "sha256sum '$WORK/export/$f'" | cut -d' ' -f1)"
      [ "$l" = "$r" ] || die "SHA-256 $f не збігається"; echo "$f: sha256 збігається ($l)"
    fi
  done
  rsh "chown -R medlinklab:medlinklab '$WORK/export' && chmod 700 '$WORK/export' && chmod 600 '$WORK/export/'*"
}
step_apply() {
  if [ "${CONFIRM_APPLY:-0}" != 1 ]; then echo "Зупинено: перегляньте dry-run звіт і повторіть з CONFIRM_APPLY=1." >&2; dry && return 0; exit 3; fi
  need_window; say "apply (одна транзакція; відкат — з дампа)"; rlib apply
}
step_rollback() {
  cat >&2 <<EOF
ВІДКАТ (виконує власник вручну; скрипт нічого не відновлює). Імпорт — одна транзакція, помилка під час apply відкочується сама.
Після успішного apply — лише з дампа $BACKUPS/lab-v2-lis_v3-pre-onco-<дата>.dump (sha256 поруч). На сервері під flock $HEAVY_LOCK:
  1) systemctl stop medlink-lab-v2                       # лише ця служба; прод і інші medlink-* не чіпаються
  2) docker exec -i medlink-lab-v2-pg pg_restore --list < <дамп> | head     # дамп має читатись
  3) docker exec -i medlink-lab-v2-pg pg_restore -U postgres --clean --if-exists --no-owner --single-transaction -d lis_v3 < <дамп>
  4) systemctl start medlink-lab-v2; curl -s http://127.0.0.1:5191/lab-v2/health     # Healthy; звірити ${WORK}/reports/v2-counts-before.txt з verify
Зміни користувачів стенда після apply при відновленні з дампа втрачаються.
EOF
}

main() {
  local cmd="${1:-all}"
  say "режим: $(dry && echo 'DRY_RUN=1 — на сервер не заходимо' || echo "DRY_RUN=0 — РЕАЛЬНІ дії на $HOST")"
  if ! dry; then [ -f "$KEY" ] || die "немає ключа $KEY"; fi
  case "$cmd" in
    preflight) rlib preflight;; upload-export) step_upload_export;;
    backup) need_window; rlib backup;; analyze) need_window; rlib analyze;; dryrun) need_window; rlib dryrun;;
    apply) step_apply;; rerun) need_window; rlib rerun;; verify) rlib verify;; rollback) step_rollback;;
    all) rlib preflight; step_upload_export; need_window; rlib backup; rlib analyze; rlib dryrun; step_apply
         if [ "${CONFIRM_APPLY:-0}" = 1 ]; then rlib rerun; rlib verify; fi; step_rollback;;
    emit-remote-lib) emit_remote_lib;;
    *) die "невідомий крок '$cmd'";;
  esac
}
main "$@"
