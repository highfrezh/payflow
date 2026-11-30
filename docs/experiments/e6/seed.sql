-- usage: psql -v wallets=5 -v opening=1000000 -f seed.sql
TRUNCATE outcomes, idempotency_records, ledger_entries, transfers, wallets CASCADE;
INSERT INTO wallets (id, user_id, balance_kobo)
SELECT lab_id(n), lab_id(n), :opening FROM generate_series(1, :wallets) AS n;