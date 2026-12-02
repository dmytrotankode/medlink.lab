#!/usr/bin/env bash
# Емулятор зовнішніх сервісів ЛІС (tools/MedLink.ExternalSandbox) на сервері стенду поруч з ЛІС: 127.0.0.1:5195.
#
#   На ПК розробника (корінь репозиторію):
#     tools/deploy/external-sandbox/install-external-sandbox.sh --package        → dist/medlink-external-sandbox.tar.gz
#   На сервері (root), після копіювання архіву й цього скрипта:
#     ./install-external-sandbox.sh --install medlink-external-sandbox.tar.gz
#   Перевірка: curl -s http://127.0.0.1:5195/health ; службова сторінка — http://127.0.0.1:5195/sandbox (через ssh-тунель).
#   Видалення: ./install-external-sandbox.sh --remove
#
# Потрібен ASP.NET Core runtime 8 або новіший (на стенді — лише .NET 10; юніт задає DOTNET_ROLL_FORWARD=Major).
# Шлях до dotnet визначається під час --install (command -v dotnet, запасний /usr/share/dotnet/dotnet). Секрети — лише в /etc/medlink/external-sandbox.env.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
APP=/opt/medlink-external-sandbox
ENV_FILE=/etc/medlink/external-sandbox.env
UNIT=medlink-external-sandbox.service
USER_NAME=medlink-sandbox

case "${1:-}" in
  --package)
    ROOT="$(cd "$HERE/../../.." && pwd)"
    OUT="$ROOT/dist/external-sandbox"
    rm -rf "$OUT" && mkdir -p "$OUT"
    dotnet publish "$ROOT/tools/MedLink.ExternalSandbox/MedLink.ExternalSandbox.csproj" -c Release -o "$OUT/app" --nologo -v q
    cp "$HERE/$UNIT" "$HERE/external-sandbox.env.example" "$HERE/install-external-sandbox.sh" "$OUT/"
    tar -C "$OUT" -czf "$ROOT/dist/medlink-external-sandbox.tar.gz" .
    echo "Пакет: $ROOT/dist/medlink-external-sandbox.tar.gz"
    ;;
  --install)
    PKG="${2:?шлях до medlink-external-sandbox.tar.gz}"
    [ "$(id -u)" = 0 ] || { echo "Потрібен root"; exit 1; }
    # шлях до dotnet: з PATH (з розкриттям символьного посилання), інакше типове розташування пакета Microsoft
    DOTNET="$(command -v dotnet 2>/dev/null || true)"
    [ -n "$DOTNET" ] && DOTNET="$(readlink -f "$DOTNET")"
    [ -x "${DOTNET:-}" ] || DOTNET=/usr/share/dotnet/dotnet
    [ -x "$DOTNET" ] || { echo "Немає dotnet (потрібен ASP.NET Core runtime 8 або новіший; збірка запускається з DOTNET_ROLL_FORWARD=Major)"; exit 1; }
    TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
    tar -C "$TMP" -xzf "$PKG"
    id "$USER_NAME" >/dev/null 2>&1 || useradd --system --no-create-home --shell /usr/sbin/nologin "$USER_NAME"
    systemctl stop "$UNIT" 2>/dev/null || true
    mkdir -p "$APP" /etc/medlink /var/lib/medlink-external-sandbox
    rm -rf "${APP:?}"/*
    cp -r "$TMP/app/." "$APP/"
    chown -R root:root "$APP"
    chown "$USER_NAME:$USER_NAME" /var/lib/medlink-external-sandbox
    if [ ! -f "$ENV_FILE" ]; then
      cp "$TMP/external-sandbox.env.example" "$ENV_FILE"
      echo "Створено $ENV_FILE — заповніть секрети (ті самі, що в env ЛІС) і перезапустіть: systemctl restart $UNIT"
    fi
    chown root:"$USER_NAME" "$ENV_FILE"; chmod 0640 "$ENV_FILE"
    sed -e "s#^ExecStart=[^ ]*dotnet #ExecStart=$DOTNET #" "$TMP/$UNIT" > "/etc/systemd/system/$UNIT"
    chmod 0644 "/etc/systemd/system/$UNIT"
    systemctl daemon-reload
    systemctl enable --now "$UNIT"
    sleep 3
    curl -fsS http://127.0.0.1:5195/health && echo
    ;;
  --remove)
    [ "$(id -u)" = 0 ] || { echo "Потрібен root"; exit 1; }
    systemctl disable --now "$UNIT" 2>/dev/null || true
    rm -f "/etc/systemd/system/$UNIT"; systemctl daemon-reload
    rm -rf "$APP"
    echo "Видалено. Стан і налаштування лишились: /var/lib/medlink-external-sandbox, $ENV_FILE"
    ;;
  *)
    sed -n '2,12p' "$0"; exit 1 ;;
esac
