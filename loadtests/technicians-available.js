// k6 load test for the main public read in the RepairConnect workflow:
// GET /api/technicians/available (the "choose a technician" list a client sees).
//
// Run (PowerShell, from the repo root, API already running):
//   k6 run -e BASE_URL=http://localhost:5202 -e LABEL=baseline loadtests/technicians-available.js
// See docs/PERFORMANCE.md for the full before/after procedure.

import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5202';
const LABEL = __ENV.LABEL || 'run';
const VUS = Number(__ENV.VUS || 20);
const DURATION = __ENV.DURATION || '60s';

const listingDuration = new Trend('technician_listing_duration', true);

export const options = {
  scenarios: {
    browse_technicians: {
      executor: 'constant-vus',
      vus: VUS,
      duration: DURATION,
      gracefulStop: '5s',
    },
  },
  // The run "passes" only if p95 stays under 1 s and fewer than 1% of requests fail.
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<1000'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

// Runs once before the test: read the category ids so the request mix uses real filters.
export function setup() {
  const response = http.get(`${BASE_URL}/api/categories`);
  check(response, { 'categories loaded': (r) => r.status === 200 });
  let ids = [];
  try {
    const body = response.json();
    const items = Array.isArray(body) ? body : (body.items || []);
    ids = items.map((c) => c.id);
  } catch (_) {
    ids = [];
  }
  return { categoryIds: ids };
}

function pick(list) {
  return list[Math.floor(Math.random() * list.length)];
}

function dateInDays(days) {
  const d = new Date(Date.now() + days * 24 * 60 * 60 * 1000);
  return d.toISOString().slice(0, 10);
}

// Request mix: 50% no filter, 30% one category, 20% category + date + time.
export default function (data) {
  const roll = Math.random();
  let url = `${BASE_URL}/api/technicians/available`;
  let kind = 'all';
  if (data.categoryIds.length > 0 && roll >= 0.5) {
    url += `?categoryIds=${pick(data.categoryIds)}`;
    kind = 'category';
    if (roll >= 0.8) {
      url += `&date=${dateInDays(1 + Math.floor(Math.random() * 7))}&time=10:00`;
      kind = 'category_date';
    }
  }

  const response = http.get(url, { tags: { kind } });
  listingDuration.add(response.timings.duration, { kind });
  check(response, {
    'status is 200': (r) => r.status === 200,
    'returns a list': (r) => {
      try { return Array.isArray(r.json()); } catch (_) { return false; }
    },
  });

  sleep(0.2); // short "think time" between clicks
}

// Writes a machine-readable result file and a short text summary for the report.
export function handleSummary(data) {
  const m = data.metrics;
  const reqs = m.http_reqs ? m.http_reqs.values : { count: 0, rate: 0 };
  const dur = m.http_req_duration ? m.http_req_duration.values : {};
  const failed = m.http_req_failed ? m.http_req_failed.values.rate : 0;
  const line = (name, value) => `${name.padEnd(22)} ${value}\n`;
  const text =
    `RepairConnect load test - ${LABEL}\n` +
    line('Date (UTC)', new Date().toISOString()) +
    line('Target', BASE_URL) +
    line('Virtual users', VUS) +
    line('Duration', DURATION) +
    line('Requests', reqs.count) +
    line('Requests/second', reqs.rate.toFixed(1)) +
    line('p50 latency (ms)', (dur.med || 0).toFixed(1)) +
    line('p95 latency (ms)', (dur['p(95)'] || 0).toFixed(1)) +
    line('p99 latency (ms)', (dur['p(99)'] || 0).toFixed(1)) +
    line('Error rate', `${(failed * 100).toFixed(2)}%`);
  return {
    stdout: text,
    [`docs/performance/results/${LABEL}.json`]: JSON.stringify(data, null, 2),
    [`docs/performance/results/${LABEL}.txt`]: text,
  };
}
