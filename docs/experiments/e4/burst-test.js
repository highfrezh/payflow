import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080';

const allowed = new Counter('requests_allowed');
const throttled = new Counter('requests_throttled_429');

export const options = {
  scenarios: {
    burst: {
      executor: 'per-vu-iterations',
      vus: 10,
      iterations: 20,
      maxDuration: '30s',
    },
  },
};

export function setup() {
  const email = `e4-${Date.now()}@payflow.test`;
  const password = 'E4UserPass123';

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

  return { token };
}

export default function (data) {
  const res = http.get(`${BASE_URL}/api/wallets/me`, {
    headers: { Authorization: `Bearer ${data.token}` },
  });

  if (res.status === 200) {
    allowed.add(1);
  } else if (res.status === 429) {
    throttled.add(1);
  }

  check(res, {
    'status is 200 or 429': (r) => r.status === 200 || r.status === 429,
  });
  sleep(0.05);
}
