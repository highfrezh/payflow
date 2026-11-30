-- usage: psql -v wallets=5 -v opening=1000000 -f invariants.sql
-- Every check should show "ok". Anything else means money was lost, created or double-spent.
SELECT 'money is conserved (total never changes)' AS check,
       CASE WHEN SUM(balance_kobo) = (:wallets)::bigint * (:opening)::bigint THEN 'ok'
            ELSE 'FAILED: total is ' || SUM(balance_kobo) || ' instead of ' || ((:wallets)::bigint * (:opening)::bigint) END AS result
  FROM wallets
UNION ALL
SELECT 'no wallet is negative',
       CASE WHEN COUNT(*) FILTER (WHERE balance_kobo < 0) = 0 THEN 'ok' ELSE 'FAILED' END FROM wallets
UNION ALL
SELECT 'every wallet: opening + credits - debits = balance (ledger reconciles)',
       CASE WHEN COUNT(*) = 0 THEN 'ok' ELSE 'FAILED for ' || COUNT(*) || ' wallet(s)' END
  FROM (
        SELECT w.id
          FROM wallets w
          LEFT JOIN ledger_entries e ON e.wallet_id = w.id
         GROUP BY w.id, w.balance_kobo
        HAVING (:opening)::bigint
               + COALESCE(SUM(CASE WHEN e.direction = 'Credit' THEN e.amount_kobo ELSE -e.amount_kobo END), 0)
               <> w.balance_kobo
       ) bad
UNION ALL
SELECT 'every transfer has exactly 2 ledger entries that net to zero',
       CASE WHEN COUNT(*) = 0 THEN 'ok' ELSE 'FAILED for ' || COUNT(*) || ' transfer(s)' END
  FROM (
        SELECT t.id
          FROM transfers t
          LEFT JOIN ledger_entries e ON e.transfer_id = t.id
         GROUP BY t.id
        HAVING COUNT(e.id) <> 2
            OR SUM(CASE WHEN e.direction = 'Credit' THEN e.amount_kobo ELSE -e.amount_kobo END) <> 0
       ) bad
UNION ALL
SELECT 'every completed idempotency record points at exactly one transfer',
       CASE WHEN COUNT(*) = 0 THEN 'ok' ELSE 'FAILED for ' || COUNT(*) || ' record(s)' END
  FROM idempotency_records WHERE transfer_id IS NULL;