#!/usr/bin/env bash
# Build the minifab database from scratch: clean the CSVs, create tables, load, validate.
# Usage (from anywhere):  scripts/setup_db.sh
#   DB=minifab DATA_DIR="../Two-Stage Dataset" scripts/setup_db.sh
set -euo pipefail
cd "$(dirname "$0")/.."

DB="${DB:-minifab}"
DATA_DIR="${DATA_DIR:-../Two-Stage Dataset}"

echo "==> Cleaning raw CSVs from: $DATA_DIR"
python3 -I etl/build_load_files.py "$DATA_DIR" data/clean

echo "==> Creating database $DB (if missing)"
createdb "$DB" 2>/dev/null || true

echo "==> Schema, reference data, bulk load, views, checks"
psql -X -q -v ON_ERROR_STOP=1 -d "$DB" \
    -f db/00_schema.sql \
    -f db/01_seed.sql \
    -f db/02_load.sql \
    -f db/03_views.sql \
    -f db/04_validate.sql

echo "==> Done. Open the console with: psql $DB"
