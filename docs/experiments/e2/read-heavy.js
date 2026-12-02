import http from 'k6/http';
import { check } from 'k6';
import { Counter } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080';
const USER_COUNT = Number(__ENV.USER_COUNT || 20);

const cacheHits = new Counter('cache_hits');
const cacheMisses = new Counter('cache_misses');

export const options = {
  stages: [
    { duration: '10s', target: 25 },
    { duration: '30s', target: 50 },
    { duration: '10s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate<0.01'],
  },
};

export function setup() {
  const runId = Date.now();
  const tokens = [];

  for (let i = 0; i < USER_COUNT; i++) {
    const email = `e2-${runId}-${i}@payflow.test`;
    const password = 'E2UserPass123';

    http.post(`${BASE_URL}/api/auth/register`, JSON.stringify({ email, password }), {
      headers: { 'Content-Type': 'application/json' },
    });

    const loginRes = http.post(`${BASE_URL}/api/auth/login`, JSON.stringify({ email, password }), {
      headers: { 'Content-Type': 'application/json' },
    });
    const token = loginRes.json('accessToken');

    http.post(`${BASE_URL}/api/wallets`, JSON.stringify({ currency: 'NGN' }), {
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
    });

    tokens.push(token);
  }

  return { tokens };
}

export default function (data) {
  const token = data.tokens[__VU % data.tokens.length];
  const res = http.get(`${BASE_URL}/api/wallets/me`, {
    headers: { Authorization: `Bearer ${token}` },
  });

  if (res.headers['X-Cache'] === 'HIT') {
    cacheHits.add(1);
  } else if (res.headers['X-Cache'] === 'MISS') {
    cacheMisses.add(1);
  }

  check(res, { 'balance 200': (r) => r.status === 200 });
}
