#!/usr/bin/env bash
# Applies tools/deploy/lab-v2-medlink-shared.sql to the /lab-v2 stand database (idempotent): MedLink security profiles and
# their assignment to lab employees, ehd_organization from tenant settings, archive of demo-cleanup MIS events.
# Run by the stand coordinator (from the dev PC, over ssh), after the API with Lab__MedLink__Enabled=true is deployed.
# Usage:  tools/deploy/lab-v2-medlink-shared.sh            apply on the stand
#         tools/deploy/lab-v2-medlink-shared.sh --local    print the SQL (to pipe into psql of another database)
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
SQL="$HERE/lab-v2-medlink-shared.sql"
if [ "${1:-}" = "--local" ]; then cat "$SQL"; exit 0; fi
SSH="ssh -i $HOME/.ssh/medone_ed25519 -o BatchMode=yes root@94.130.180.117"
$SSH "docker exec -i medlink-lab-v2-pg psql -U postgres -d lis_v3 -v ON_ERROR_STOP=1" < "$SQL"
