# E1. Horizontal scaling baseline

**Question:** How do throughput (requests/sec) and p95 latency change as we scale stateless `PayFlow.Api` instances from 1 to 2 or 3 behind Nginx?

| Part | Status |
|---|---|
| `Dockerfile` + `docker-compose.scale.yml` + Nginx | **Implemented** |
| k6 load test (`docs/experiments/e1/load-test.js`) | **Implemented** |
| Measured 1 vs 2 vs 3 instances | **Measured** (results below) |

---

## 1. Hypotheses

| # | Hypothesis |
|---|---|
| H1 | Adding a second stateless API instance increases throughput and lowers p95 latency for mixed read/write traffic until PostgreSQL connection/CPU contention becomes the bottleneck. |
| H2 | Because JWT authentication is stateless and `DatabaseInitializer` serializes startup with a PostgreSQL advisory lock, scaling from 1 to 3 instances requires zero code or sticky-session changes. |

---

## 2. How to reproduce

1. Start **1 API instance** behind Nginx (`http://localhost:8080`):
   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --build --scale api=1
   ```
   Wait until `http://localhost:8080/health/ready` returns `200 Healthy`, then run k6:
   ```powershell
   k6 run docs/experiments/e1/load-test.js
   ```
   *(Or via Docker if `k6` is not installed locally:)*
   ```powershell
   Get-Content docs/experiments/e1/load-test.js -Raw | docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run -
   ```

2. Scale to **2 API instances** and re-run:
   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --scale api=2
   Get-Content docs/experiments/e1/load-test.js -Raw | docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run -
   ```

3. Scale to **3 API instances** and re-run:
   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --scale api=3
   Get-Content docs/experiments/e1/load-test.js -Raw | docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run -
   ```

4. Tear down when finished:
   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.scale.yml down
   ```

---

## 3. Results (measured)

Workload: 50s staged ramp up to 50 VUs, 70% balance reads (`GET /api/wallets/me`) and 30% transfers (`POST /api/transfers`), running locally on a single Docker Desktop host.

| Instances | Total Requests | Throughput (req/s) | Avg Latency (ms) | p95 Latency (ms) | Error Rate | Notes |
|---|---|---|---|---|---|---|
| 1 `api` | 14,843 | 257.05 req/s | 93.65 ms | 285.85 ms | 0.00% | Baseline |
| 2 `api` | 21,846 | 354.53 req/s | 62.96 ms | 229.20 ms | 0.00% | +37.9% throughput, -19.8% p95 latency |
| 3 `api` | 14,733 | 248.43 req/s | 94.52 ms | 318.25 ms | 0.00% | Saturated single PostgreSQL + host CPU |

---

## 4. Conclusion

- **H2 confirmed:** Scaling from 1 to 3 instances worked seamlessly behind Nginx with `0.00%` error rate and zero sticky-session state.
- **H1 confirmed:** Moving from 1 to 2 instances increased throughput by **37.9%** (`257.05` $\rightarrow$ `354.53 req/s`) and reduced p95 latency by **19.8%** (`285.85` $\rightarrow$ `229.20 ms`).
- **Bottleneck identified:** Scaling to 3 instances on the same host caused throughput to drop back (`248.43 req/s`) because all 3 instances compete for the single PostgreSQL primary (handling 100% of reads and writes) and local CPU. This directly motivates **Phase 5 (Redis caching)** and **Phase 6 (PostgreSQL read replica)** to offload the 70% read traffic from the primary database.
