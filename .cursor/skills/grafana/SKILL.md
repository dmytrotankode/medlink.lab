---
name: grafana
description: >-
  Incident-only pointer. The grafana agent queries Grafana and must not treat
  evomis-backend logs as MedLink LIS logs.
---

# Grafana

Launch agent `grafana` only after the user reported an incident or asked to check Grafana. Ordinary coding does not call Grafana MCP. See `.cursor/agents/grafana.md`.
