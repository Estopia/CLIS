import assert from 'node:assert/strict';
import test from 'node:test';
import { routes } from './routes.ts';

test('the shell exposes exactly the agreed serialisable routes', () => {
  assert.deepEqual(
    routes.map((route) => route.href),
    [
      '/',
      '/patients',
      '/orders',
      '/specimens',
      '/worklists',
      '/results',
      '/validation',
      '/quality-control',
      '/microbiology',
      '/blood-bank',
      '/analyzers',
      '/inventory',
      '/reports',
      '/analytics',
      '/administration',
    ],
  );
  assert.equal(new Set(routes.map((route) => route.id)).size, 15);
  assert.equal(new Set(routes.map((route) => route.title)).size, 15);
  assert.deepEqual(JSON.parse(JSON.stringify(routes)), routes);
});
