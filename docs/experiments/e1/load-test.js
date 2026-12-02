import http from 'k6/http';
import { check } from 'k6';
import { Counter } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080';
const ADMIN_EMAIL = __ENV.ADMIN_EMAIL || 'admin@payflow.local';
const ADMIN_PASSWORD = __ENV.ADMIN_PASSWORD || 'ScaleTestAdmin123';
const USER_COUNT = Number(__ENV.USER_COUNT || 20);

const transferSuccess = new Counter('transfer_success');
const balanceReads = new Counter('balance_reads');

export const options = {
  stages: [
    { duration: '10s', target: 20 },
    { duration: '30s', target: 50 },
    { duration: '10s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500'],
  },
};

function login(email, password) {
  const res = http.post(
    `${BASE_URL}/api/auth/login`,
    JSON.stringify({ email, password }),
    { headers: { 'Content-Type': 'application/json' } }
  );
  check(res, { 'login 200': (r) => r.status === 200 });
  return res.json('accessToken');
}

export function setup() {
  const adminToken = login(ADMIN_EMAIL, ADMIN_PASSWORD);
  const runId = Date.now();
  const users = [];

  for (let i = 0; i < USER_COUNT; i++) {
    const email = `k6-${runId}-${i}@payflow.test`;
    const password = 'K6UserPass123';

    const reg = http.post(
      `${BASE_URL}/api/auth/register`,
      JSON.stringify({ email, password }),
      { headers: { 'Content-Type': 'application/json' } }
    );
    check(reg, { 'register 201': (r) => r.status === 201 });

    const token = login(email, password);

    const walletRes = http.post(
      `${BASE_URL}/api/wallets`,
      JSON.stringify({ currency: 'NGN' }),
      {
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${token}`,
        },
      }
    );
    check(walletRes, { 'create wallet 201': (r) => r.status === 201 });
    const walletId = walletRes.json('id');

    const depRes = http.post(
      `${BASE_URL}/api/admin/deposits`,
      JSON.stringify({ destinationWalletId: walletId, amount: 1000000, currency: 'NGN' }),
      {
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${adminToken}`,
          'Idempotency-Key': `k6-seed-${runId}-${i}`,
        },
      }
    );
    check(depRes, { 'seed deposit 200': (r) => r.status === 200 });

    users.push({ token, walletId });
  }

  return { users, runId };
}

export default function (data) {
  const idx = __VU % data.users.length;
  const nextIdx = (idx + 1) % data.users.length;
  const sender = data.users[idx];
  const recipient = data.users[nextIdx];

  // 70% balance reads, 30% transfers
  if (__ITER % 10 < 7) {
    const res = http.get(`${BASE_URL}/api/wallets/me`, {
      headers: { Authorization: `Bearer ${sender.token}` },
    });
    check(res, { 'balance 200': (r) => r.status === 200 });
    balanceReads.add(1);
  } else {
    const key = `k6-${data.runId}-${__VU}-${__ITER}`;
    const res = http.post(
      `${BASE_URL}/api/transfers`,
      JSON.stringify({ destinationWalletId: recipient.walletId, amount: 10, currency: 'NGN' }),
      {
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${sender.token}`,
          'Idempotency-Key': key,
        },
      }
    );
    if (check(res, { 'transfer 200': (r) => r.status === 200 })) {
      transferSuccess.add(1);
    }
  }
}
