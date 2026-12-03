# E3. PostgreSQL streaming replication & replica lag

**Question:** How much replication lag appears between the PostgreSQL primary and streaming standby, and which PayFlow reads can safely use the replica?

| Part | Status |
|---|---|
| `PayFlowReadDbContext` + `WalletRepository.GetStatementAsync` routing | **Implemented** |
| `docker-compose.replica.yml` (Primary + Streaming Standby) | **Implemented** |
| `ReadReplicaRoutingTests` (integration test) | **Implemented** |
| Replica-lag demo (`docs/experiments/e3/replica-lag-demo.ps1`) | **Ready to run** |

---

## 1. Design Rule

| Query | Target | Consistency Requirement |
|---|---|---|
| Transfers, deposits, balance checks (`GET /api/wallets/me` on cache miss) | **Primary (`PayFlowDbContext`)** | **Strong** — reading a lagged balance could cause false `InsufficientFunds` or stale UI after transfer |
| Paged statement history (`GET /api/wallets/me/history`) | **Read Replica (`PayFlowReadDbContext`)** | **Eventual** — a 50 ms–2 s delay before a new statement row appears is acceptable and offloads heavy `ORDER BY created_at DESC` scans from the primary |

---

## 2. How to reproduce the replica-lag demo

1. Start Primary + Standby with a `2s` simulated apply delay (`recovery_min_apply_delay=2s`):
   ```powershell
   $env:REPLICA_DELAY="2s"
   docker compose -f docker-compose.replica.yml up -d --build
   ```
2. Run the demo script:
   ```powershell
   .\docs\experiments\e3\replica-lag-demo.ps1
   ```
   - At `t = 0.0s` immediately after deposit: `GET /api/wallets/me` (Primary) shows `5000 NGN`, while `GET /api/wallets/me/history` (Replica) shows `0` entries.
   - At `t = 3.0s` after the WAL stream applies: `GET /api/wallets/me/history` shows `1` entry.
3. Inspect replication lag directly on Primary:
   ```powershell
   docker exec payflow-pg-primary psql -U payflow -c "SELECT client_addr, state, replay_lag FROM pg_stat_replication;"
   ```
4. Tear down when finished:
   ```powershell
   docker compose -f docker-compose.replica.yml down -v
   ```
