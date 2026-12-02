# E2. Redis cache-aside balance reads

**Question:** How much do Redis cache-aside balance reads improve read throughput and p95 latency while keeping PostgreSQL as the source of truth for transfers?

| Part | Status |
|---|---|
| `IWalletBalanceCache` + `RedisWalletBalanceCache` + post-commit invalidation | **Implemented** |
| Unit & integration tests (`WalletBalanceCacheTests`, `WalletCacheIntegrationTests`) | **Implemented** |
| Read-heavy benchmark (`docs/experiments/e2/read-heavy.js`) | **Ready to run** |

---

## 1. Hypotheses

| # | Hypothesis |
|---|---|
| H1 | Caching `GET /api/wallets/me` in Redis (`30s` TTL) achieves a >95% cache hit rate on read-heavy workloads, raising throughput and lowering p95 latency. |
| H2 | Invalidating sender and recipient caches *after* transaction commit ensures reads never observe stale pre-commit balances after transfers or deposits, while transfers themselves always read and lock PostgreSQL directly. |

---

## 2. How to reproduce

1. **Baseline (cache disabled):**
   ```powershell
   $env:WALLET_CACHE_ENABLED="false"
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --build --scale api=2
   Get-Content docs/experiments/e2/read-heavy.js -Raw | docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run -
   ```

2. **Cache-aside enabled:**
   ```powershell
   $env:WALLET_CACHE_ENABLED="true"
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --scale api=2
   Get-Content docs/experiments/e2/read-heavy.js -Raw | docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run -
   ```

---

## 3. Results

| Mode | Throughput (req/s) | p95 Latency (ms) | Cache Hit Rate | Error Rate |
|---|---|---|---|---|
| Cache disabled (`PostgreSQL` only) | _TBD_ | _TBD_ | 0% | _TBD_ |
| Cache enabled (`Redis` cache-aside) | _TBD_ | _TBD_ | _TBD_ | _TBD_ |
