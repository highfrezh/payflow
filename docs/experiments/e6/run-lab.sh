#!/usr/bin/env bash
# E6 SQL lab: runs every scenario against the docker-compose PostgreSQL and checks the invariants.
# Run from the repo root (Git Bash, WSL, Linux or macOS):   bash docs/experiments/e6/run-lab.sh
# Needs:  docker compose up -d
set -uo pipefail
export MSYS_NO_PATHCONV=1   # stops Git Bash from rewriting /tmp/... paths

# How to reach psql/pgbench. The defaults use the docker-compose container; override them to use a local PostgreSQL.
PSQL=${PSQL:-"docker compose exec -T postgres psql -U payflow -d payflow_lab"}
PGBENCH=${PGBENCH:-"docker compose exec -T postgres pgbench -U payflow"}
LAB=${LAB:-/tmp/e6}                  # where the lab files are, as seen from psql/pgbench
CLIENTS=${CLIENTS:-32}               # simultaneous clients
LONG=${LONG:-10}                     # seconds for the locking scenarios
SHORT=${SHORT:-5}                    # seconds for the other scenarios

if [ -z "${LAB_SKIP_SETUP:-}" ]; then
  docker compose cp docs/experiments/e6/. postgres:"$LAB"
  docker compose exec -T postgres dropdb -U payflow --if-exists payflow_lab
  docker compose exec -T postgres createdb -U payflow payflow_lab
fi

$PSQL -q -v ON_ERROR_STOP=1 -f "$LAB/schema.sql"

run() {  # name script wallets opening mode seconds
  local name="$1" script="$2" wallets="$3" opening="$4" mode="$5" secs="$6"
  echo "=============================================================="
  echo "SCENARIO: $name"
  echo "  (clients=$CLIENTS, wallets=$wallets, opening=$opening kobo each, mode=$mode, ${secs}s)"
  $PSQL -q -v wallets="$wallets" -v opening="$opening" -f "$LAB/seed.sql"
  $PGBENCH -n -f "$LAB/$script" -D wallets="$wallets" -D mode="$mode" -c "$CLIENTS" -j 4 -T "$secs" payflow_lab 2>&1 \
    | grep -E "error|number of transactions actually processed|tps =|latency average"
  echo "-- outcomes:"
  $PSQL -tA -F '  ' -c "SELECT result, count(*) FROM outcomes GROUP BY 1 ORDER BY 2 DESC"
  echo "-- invariants:"
  $PSQL -tA -F ' => ' -v wallets="$wallets" -v opening="$opening" -f "$LAB/invariants.sql"
}

run "S1 PayFlow approach: ordered locking, 5 wallets, random transfers"                  random_pairs.pgb 5 1000000 ordered "$LONG"
run "S2 NEGATIVE CONTROL: naive locking (sender first), 2 wallets, opposite directions"  random_pairs.pgb 2 1000000 naive   "$LONG"
run "S3 PayFlow approach on the same 2-wallet worst case"                                random_pairs.pgb 2 1000000 ordered "$LONG"
run "S4 NEGATIVE CONTROL: no locks at all, 2 wallets"                                    random_pairs.pgb 2 1000000 none    "$LONG"

run "S5 Idempotency storm: 50 distinct keys, requested over and over"                    key_storm.pgb    5 1000000 ordered "$SHORT"
echo "-- transfers created / keys stored / replays served:"
$PSQL -tA -F '  ' -c "SELECT (SELECT count(*) FROM transfers), (SELECT count(*) FROM idempotency_records), (SELECT count(*) FROM outcomes WHERE result='REPLAY')"

run "S6 Overspend: wallet 1 holds 100 x NGN 1.00, every client sends NGN 1.00"           drain.pgb        2 10000   ordered "$SHORT"
echo "-- final balances, and keys stored (only successes should leave a key):"
$PSQL -tA -F '  ' -c "SELECT 'wallet '||right(id::text,1), balance_kobo FROM wallets ORDER BY id"
$PSQL -tA -c "SELECT 'idempotency keys stored: '||count(*) FROM idempotency_records"

run "S7 NEGATIVE CONTROL: the same overspend scenario with NO locks"                     drain.pgb        2 10000   none    "$SHORT"
echo "-- transfers recorded (a wallet with 10,000 kobo can only afford 100):"
$PSQL -tA -c "SELECT count(*) FROM transfers"