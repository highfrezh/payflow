SET client_min_messages = warning;  -- hide "does not exist, skipping" notices
-- PayFlow concurrency lab: same tables and constraints as the EF Core migration, plus a function that
-- performs the same steps as TransferFundsHandler. Used only for experiments, never by the application.

DROP TABLE IF EXISTS outcomes, idempotency_records, ledger_entries, transfers, wallets CASCADE;
DROP FUNCTION IF EXISTS pf_transfer(uuid, uuid, uuid, bigint, text, text, text);
DROP FUNCTION IF EXISTS lab_id(int);

CREATE TABLE wallets (
    id            uuid PRIMARY KEY,
    user_id       uuid UNIQUE,
    currency      varchar(3) NOT NULL DEFAULT 'NGN',
    balance_kobo  bigint NOT NULL,
    is_system     boolean NOT NULL DEFAULT false,
    CONSTRAINT ck_wallets_balance_non_negative CHECK (balance_kobo >= 0)
);

CREATE TABLE transfers (
    id                    uuid PRIMARY KEY,
    type                  varchar(20) NOT NULL,
    source_wallet_id      uuid NOT NULL REFERENCES wallets(id) ON DELETE RESTRICT,
    destination_wallet_id uuid NOT NULL REFERENCES wallets(id) ON DELETE RESTRICT,
    amount_kobo           bigint NOT NULL,
    status                varchar(20) NOT NULL,
    created_at            timestamptz NOT NULL,
    CONSTRAINT ck_transfers_amount_positive CHECK (amount_kobo > 0),
    CONSTRAINT ck_transfers_different_wallets CHECK (source_wallet_id <> destination_wallet_id)
);

CREATE TABLE ledger_entries (
    id                 uuid PRIMARY KEY,
    transfer_id        uuid NOT NULL REFERENCES transfers(id) ON DELETE RESTRICT,
    wallet_id          uuid NOT NULL REFERENCES wallets(id) ON DELETE RESTRICT,
    direction          varchar(10) NOT NULL,
    amount_kobo        bigint NOT NULL,
    balance_after_kobo bigint NOT NULL,
    created_at         timestamptz NOT NULL,
    CONSTRAINT ck_ledger_entries_amount_positive CHECK (amount_kobo > 0)
);
CREATE INDEX ix_ledger_entries_wallet_id_created_at ON ledger_entries (wallet_id, created_at DESC);

CREATE TABLE idempotency_records (
    id              uuid PRIMARY KEY,
    user_id         uuid NOT NULL,
    idempotency_key varchar(100) NOT NULL,
    request_hash    varchar(64) NOT NULL,
    transfer_id     uuid REFERENCES transfers(id) ON DELETE RESTRICT,
    response_body   text,
    created_at      timestamptz NOT NULL
);
CREATE UNIQUE INDEX ux_idempotency_records_user_id_key ON idempotency_records (user_id, idempotency_key);

-- Lab only: what each simulated request ended with.
CREATE TABLE outcomes (result text NOT NULL);

-- Wallet number n (1..9) always has the same id, so pgbench scripts can refer to wallets by number.
CREATE FUNCTION lab_id(n int) RETURNS uuid LANGUAGE sql IMMUTABLE AS
$$ SELECT ('00000000-0000-0000-0000-00000000000' || n)::uuid $$;

/*
  One simulated request. Mirrors TransferFundsHandler:
    1. claim the idempotency key (INSERT ... ON CONFLICT DO NOTHING)   -> replay or conflict if already used
    2. lock both wallets                                               -> depends on p_mode (see below)
    3. read the balances, check funds, write the new balances (read-modify-write, like the C# code)
    4. insert the transfer and its two ledger entries, complete the idempotency record
  The inner BEGIN ... EXCEPTION block is a sub-transaction: if anything raises, EVERYTHING inside it,
  including the claimed key, is undone (just like the whole transaction rolling back in the C# code).

  p_mode:
    'ordered' : lock both wallets in ONE statement, ORDER BY id   <- what PayFlow does
    'naive'   : lock the sender first, then the recipient         <- the deadlock-prone way (negative control)
    'none'    : take no locks at all                              <- lost updates (negative control)
*/
CREATE FUNCTION pf_transfer(p_user uuid, p_src uuid, p_dst uuid, p_amount bigint,
                            p_key text, p_hash text, p_mode text)
RETURNS text LANGUAGE plpgsql AS $$
DECLARE
    v_reserved   int;
    v_old_hash   text;
    v_src_bal    bigint;
    v_dst_bal    bigint;
    v_transfer   uuid := gen_random_uuid();
    v_now        timestamptz := clock_timestamp();
BEGIN
    BEGIN
        -- 1. claim the key
        INSERT INTO idempotency_records (id, user_id, idempotency_key, request_hash, created_at)
        VALUES (gen_random_uuid(), p_user, p_key, p_hash, v_now)
        ON CONFLICT (user_id, idempotency_key) DO NOTHING;
        GET DIAGNOSTICS v_reserved = ROW_COUNT;

        IF v_reserved = 0 THEN
            SELECT request_hash INTO v_old_hash FROM idempotency_records
             WHERE user_id = p_user AND idempotency_key = p_key;
            IF v_old_hash <> p_hash THEN RETURN 'CONFLICT'; END IF;
            RETURN 'REPLAY';
        END IF;

        -- 2. lock the wallets
        IF p_mode = 'ordered' THEN
            PERFORM 1 FROM wallets WHERE id = ANY (ARRAY[p_src, p_dst]) ORDER BY id FOR UPDATE;
            PERFORM pg_sleep(0.002);
        ELSIF p_mode = 'naive' THEN
            PERFORM 1 FROM wallets WHERE id = p_src FOR UPDATE;
            PERFORM pg_sleep(0.002);                       -- the window in which the other transfer grabs its wallet
            PERFORM 1 FROM wallets WHERE id = p_dst FOR UPDATE;
        ELSE
            PERFORM pg_sleep(0.002);                       -- no locks
        END IF;

        -- 3. read, check, write
        SELECT balance_kobo INTO v_src_bal FROM wallets WHERE id = p_src;
        SELECT balance_kobo INTO v_dst_bal FROM wallets WHERE id = p_dst;

        IF v_src_bal < p_amount THEN
            RAISE EXCEPTION 'insufficient funds' USING ERRCODE = 'P0001';
        END IF;

        UPDATE wallets SET balance_kobo = v_src_bal - p_amount WHERE id = p_src;
        UPDATE wallets SET balance_kobo = v_dst_bal + p_amount WHERE id = p_dst;

        -- 4. record it
        INSERT INTO transfers VALUES (v_transfer, 'Transfer', p_src, p_dst, p_amount, 'Completed', v_now);
        INSERT INTO ledger_entries VALUES (gen_random_uuid(), v_transfer, p_src, 'Debit',  p_amount, v_src_bal - p_amount, v_now);
        INSERT INTO ledger_entries VALUES (gen_random_uuid(), v_transfer, p_dst, 'Credit', p_amount, v_dst_bal + p_amount, v_now);
        UPDATE idempotency_records SET transfer_id = v_transfer, response_body = 'ok'
         WHERE user_id = p_user AND idempotency_key = p_key;

        RETURN 'OK';
    EXCEPTION
        WHEN raise_exception   THEN RETURN 'INSUFFICIENT';
        WHEN check_violation   THEN RETURN 'CHECK_VIOLATION';   -- the database's last line of defense
        WHEN deadlock_detected THEN RETURN 'DEADLOCK';
    END;
END;
$$;