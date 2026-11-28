import http from 'k6/http';
import { check } from 'k6';

export const options = {
  scenarios: {
    incident_submission: {
      executor: 'constant-vus',
      vus: 5,
      duration: '30s',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500'],
    checks: ['rate==1.0'],
  },
};

export default function () {
  const response = http.post(
    `${__ENV.API_URL || 'http://localhost:8080'}/api/v1/incidents`,
    JSON.stringify({
      title: 'Synthetic load-test incident',
      description: 'Generated test data; contains no real incident details.',
      severity: 'low',
    }),
    {
      headers: {
        'Content-Type': 'application/json',
        'X-Tenant-Id': 'load-test',
      },
    },
  );
  check(response, { 'incident accepted': (result) => result.status === 201 });
}
