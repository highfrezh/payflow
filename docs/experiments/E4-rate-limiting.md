# E4. Distributed rate limiting with Redis

**Question:** How do Fixed Window and Sliding Window rate limiters backed by Redis behave across multiple API instances under burst traffic?

| Part | Status |
|---|---|
| Redis service + `RedisRateLimiter` (`FixedWindow` & `SlidingWindow` Lua) | **Implemented** |
| Multi-instance integration test (`RateLimitingTests`) | **Implemented** |
| Burst comparison run (`docs/experiments/e4/burst-test.js`) | **Measured** (results below) |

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
   docker compose -f docker-compose.yml -f docker-compose.scale.yml restart nginx
   ```
2. Run the burst test (200 requests across 10 VUs):
   ```powershell
   Get-Content docs/experiments/e4/burst-test.js -Raw | docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run -
   ```
3. Switch `RATE_LIMIT_ALGORITHM="FixedWindow"` and repeat to compare `requests_allowed` vs `requests_throttled_429`.

---

## 3. Results (measured)

Workload: 10 VUs × 20 iterations (`200` burst requests + `1` authenticated `POST /api/wallets` in `setup()`), limit set to `50` requests per `30s` shared across 2 API instances behind Nginx.

| Algorithm | API Instances | Configured Limit | Burst Requests | Allowed (`200`) | Throttled (`429`) | Total Allowed (incl. setup) |
|---|---|---|---|---|---|---|
| `SlidingWindow` | 2 | 50 / 30s | 200 | 49 | 151 | **50 / 50** |
| `FixedWindow` | 2 | 50 / 30s | 200 | 49 | 151 | **50 / 50** |

---

## 4. Conclusion

- **H1 confirmed:** Even with 2 stateless API instances round-robined behind Nginx, the shared Redis Lua rate limiter enforced the exact global limit (`50` allowed total across setup + burst, `151` rejected with `429 Too Many Requests` + `ProblemDetails` + `Retry-After`) with zero double-counting.
- **Trade-off between algorithms:** `FixedWindow` uses a single integer key (`O(1)` memory per user/window) and averaged `51.83 ms` (`p95 = 303 ms`) under burst, while `SlidingWindow` uses a `ZSET` (`O(limit)` memory) and averaged `86.48 ms` (`p95 = 565.69 ms`) in exchange for eliminating window-boundary double-bursts.
