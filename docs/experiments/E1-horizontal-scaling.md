# E1. Horizontal scaling baseline

**Question:** How do throughput (requests/sec) and p95 latency change as we scale stateless `PayFlow.Api` instances from 1 to 2 or 3 behind Nginx?

| Part | Status |
|---|---|
| `Dockerfile` + `docker-compose.scale.yml` + Nginx | **Implemented** |
| k6 load test (`docs/experiments/e1/load-test.js`) | **Implemented** |
| Measured 1 vs 2 vs 3 instances | **Pending run** (fill in table below after running) |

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
   docker run --rm -i --add-host=host.docker.internal:host-gateway -e BASE_URL=http://host.docker.internal:8080 grafana/k6 run - < docs/experiments/e1/load-test.js
   ```

2. Scale to **2 API instances** and re-run:
   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --scale api=2
   k6 run docs/experiments/e1/load-test.js
   ```

3. Scale to **3 API instances** and re-run:
   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --scale api=3
   k6 run docs/experiments/e1/load-test.js
   ```

4. Tear down when finished:
   ```powershell
   docker compose -f docker-compose.yml -f docker-compose.scale.yml down
   ```

---

## 3. Results (fill in after running)

| Instances | Throughput (req/s) | p95 Latency (ms) | Error Rate | Notes |
|---|---|---|---|---|
| 1 `api` | _TBD_ | _TBD_ | _TBD_ | Baseline |
| 2 `api` | _TBD_ | _TBD_ | _TBD_ | Round-robin via Nginx |
| 3 `api` | _TBD_ | _TBD_ | _TBD_ | Observe DB saturation point |
