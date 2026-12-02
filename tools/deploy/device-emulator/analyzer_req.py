# Тіло PUT /analyzers/{id}: прилад приєднується до коннектора й до TCP-адреси емулятора (для stand-setup*.sh).
# stdin — відповідь GET /analyzers; argv: КОД ID_КОННЕКТОРА ПОРТ AUTO(true|false) [КОД_ПРИЛАДУ_ЗРАЗКА] ["КАНАЛ:ТЕСТ …"]
# Вивід: рядок 1 — id приладу, рядок 2 — JSON запиту.
# Карта каналів: власна карта приладу; якщо порожня — з приладу-зразка того ж типу; якщо й там нема — явна з аргументу.
import json, sys

items = json.load(sys.stdin)
items = items.get("items", items) if isinstance(items, dict) else items
code, cid, port, auto = sys.argv[1], sys.argv[2], int(sys.argv[3]), sys.argv[4] == "true"
map_from = sys.argv[5] if len(sys.argv) > 5 else ""
explicit = sys.argv[6] if len(sys.argv) > 6 else ""
a = next((x for x in items if x["code"] == code), None)
if a is None:
    sys.exit(f"прилад {code} не знайдено")
keys = ["analyzerCode", "testCode", "factor", "offset", "unitOverride", "linearityLow", "linearityHigh", "autoDilutionFactor", "methodCode"]
pm = [{k: m.get(k) for k in keys} for m in a.get("parameterMap") or []]
if not pm and map_from:
    src = next((x for x in items if x["code"] == map_from), None)
    if src:
        pm = [{k: m.get(k) for k in keys} for m in src.get("parameterMap") or []]
if not pm and explicit:
    pm = [{"analyzerCode": p.split(":", 1)[0], "testCode": p.split(":", 1)[1], "factor": 1} for p in explicit.split()]
req = {k: a.get(k) for k in ["code", "name", "analyzerTypeId", "departmentId", "comPort", "baudRate", "parity", "dataBits", "stopBits", "flowControl", "filePath", "filePollSec", "isActive"]}
req.update(connectorId=cid, connectionMode="TCP", tcpHost="127.0.0.1", tcpPort=port, isTcpServer=False, autoQueryOrders=auto, scanner=a.get("scanner"), parameterMap=pm)
print(a["id"])
print(json.dumps(req, ensure_ascii=False))
