# E4. Distributed rate limiting with Redis

**Question:** How do Fixed Window and Sliding Window rate limiters backed by Redis behave across multiple API instances under burst traffic?

| Part | Status |
|---|---|
| Redis service + `RedisRateLimiter` (`FixedWindow` & `SlidingWindow` Lua) | **Implemented** |
| Multi-instance integration test (`RateLimitingTests`) | **Implemented** |
| Burst comparison run (`docs/experiments/e4/burst-test.js`) | **Ready to run** |

---

## 1. Hypotheses

| # | Hypothesis |
|---|---|
| H1 | Across 2 API instances behind Nginx, a shared Redis counter enforces the exact global `PermitLimit` (whereas per-instance in-memory counters would allow `2 × PermitLimit`). |
| H2 | `FixedWindow` allows up to `2 × PermitLimit` requests across a window boundary burst, whereas `SlidingWindow` (`ZSET`) caps any rolling `WindowSeconds` span strictly at `PermitLimit`. |

---

## 2. How to reproduce

1. Start 2 API instances + Redis + Nginx with a tight limit (`50` requests per `30s`):
   ```powershell
   $env:RATE_LIMIT_ALGORITHM="SlidingWindow"; $env:RATE_LIMIT_PERMIT="50"; $env:RATE_LIMIT_WINDOW_SECONDS="30"
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --build --scale api=2
   ```
2. Run the burst test (200 requests across 10 VUs):
   ```powershell
   Get-Content docs/experiments/e4/burst-test.js -Raw | docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run -
   ```
3. Switch `RATE_LIMIT_ALGORITHM="FixedWindow"` and repeat to compare `requests_allowed` vs `requests_throttled_429`.

---

## 3. Results

| Algorithm | API Instances | Configured Limit | Requests Sent | Allowed (`200`) | Throttled (`429`) |
|---|---|---|---|---|---|
| `SlidingWindow` | 2 | 50 / 30s | 200 | _TBD_ | _TBD_ |
| `FixedWindow` | 2 | 50 / 30s | 200 | _TBD_ | _TBD_ |
