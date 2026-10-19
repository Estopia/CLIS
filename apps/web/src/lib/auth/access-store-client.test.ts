import assert from 'node:assert/strict';
import test from 'node:test';
import { ApiError } from '../api/client.ts';
import { createAccessStoreClient } from './access-store-client.ts';

const transaction = 'a'.repeat(64);
const session = 'b'.repeat(64);
const previous = 'c'.repeat(64);

interface Seen {
  url: URL;
  method: string;
  headers: Headers;
  body?: string;
  redirect?: string;
  credentials?: string;
}

function harness(respond: (seen: Seen) => Response) {
  const seen: Seen[] = [];
  const fetcher: typeof fetch = async (input, init) => {
    const entry: Seen = {
      url: new URL(String(input)),
      method: init?.method ?? 'GET',
      headers: new Headers(init?.headers),
      body: typeof init?.body === 'string' ? init.body : undefined,
      redirect: init?.redirect,
      credentials: init?.credentials,
    };
    seen.push(entry);
    return respond(entry);
  };
  const client = createAccessStoreClient({
    baseUrl: 'https://api.example.test',
    workloadToken: async () => 'synthetic-workload-token',
    fetch: fetcher,
  });
  return { seen, client };
}

const empty = (status = 204) => new Response(null, { status });
const json = (body: object, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

test('every request is HTTPS, server-authenticated, redirect-free and credential-free', async () => {
  const { seen, client } = harness(() => empty());
  await client.putTransaction(transaction, {
    state: 's',
    nonce: 'n',
    verifier: 'v',
    createdAt: 1,
    expiresAt: 2,
  });
  await client.cancelSignIn(transaction);
  await client.deleteSession(session);

  assert.deepEqual(
    seen.map((entry) => [entry.method, entry.url.pathname]),
    [
      ['POST', '/internal/v1/access/transactions'],
      ['POST', `/internal/v1/access/transactions/${transaction}/cancel`],
      ['DELETE', `/internal/v1/access/sessions/${session}`],
    ],
  );
  for (const entry of seen) {
    assert.equal(entry.headers.get('Authorization'), 'Bearer synthetic-workload-token');
    assert.equal(entry.redirect, 'error');
    assert.equal(entry.credentials, 'omit');
    assert.equal(entry.url.origin, 'https://api.example.test');
  }
  assert.deepEqual(JSON.parse(seen[0].body ?? ''), {
    transactionDigest: transaction,
    state: 's',
    nonce: 'n',
    codeVerifier: 'v',
  });
});

test('claim maps the API response and treats a conflict as no transaction', async () => {
  let conflict = false;
  const { client } = harness(() =>
    conflict
      ? empty(409)
      : json({
          state: 's',
          nonce: 'n',
          codeVerifier: 'v',
          createdAtUnixMilliseconds: 10,
          expiresAtUnixMilliseconds: 20,
        }),
  );
  assert.deepEqual(await client.claimTransaction(transaction), {
    state: 's',
    nonce: 'n',
    verifier: 'v',
    createdAt: 10,
    expiresAt: 20,
  });
  conflict = true;
  assert.equal(await client.claimTransaction(transaction), undefined);
});

test('completion sends only digests and the user token and maps conflict to false', async () => {
  let status = 204;
  const { seen, client } = harness(() => empty(status));
  const value = {
    tenantId: 't',
    objectId: 'o',
    accessToken: 'synthetic-user-token',
    createdAt: 1,
    expiresAt: 2,
  };

  assert.equal(await client.completeSignIn(transaction, session, value, previous), true);
  assert.equal(seen[0].url.pathname, `/internal/v1/access/transactions/${transaction}/complete`);
  assert.deepEqual(JSON.parse(seen[0].body ?? ''), {
    transactionDigest: transaction,
    sessionDigest: session,
    previousSessionDigest: previous,
    accessToken: 'synthetic-user-token',
  });
  status = 409;
  assert.equal(await client.completeSignIn(transaction, session, value), false);
  assert.equal(JSON.parse(seen[1].body ?? '').previousSessionDigest, null);
});

test('session reads map the response and 404 means signed out', async () => {
  let found = true;
  const { client } = harness(() =>
    found
      ? json({
          tenantId: 't',
          objectId: 'o',
          accessToken: 'tok',
          createdAtUnixMilliseconds: 1,
          expiresAtUnixMilliseconds: 2,
        })
      : empty(404),
  );
  assert.deepEqual(await client.getSession(session), {
    tenantId: 't',
    objectId: 'o',
    accessToken: 'tok',
    createdAt: 1,
    expiresAt: 2,
  });
  found = false;
  assert.equal(await client.getSession(session), undefined);
});

test('outages, malformed bodies and unexpected statuses are errors, never empty results', async () => {
  for (const response of [
    () => empty(503),
    () => empty(500),
    () => empty(401),
    () => empty(429),
    () => empty(400),
    () => json({ state: 1 }),
    () => new Response('<html>', { status: 200, headers: { 'Content-Type': 'text/html' } }),
  ]) {
    const { client } = harness(response);
    await assert.rejects(client.claimTransaction(transaction), ApiError);
    await assert.rejects(client.getSession(session), ApiError);
  }
});

test('invalid digests never reach the network and insecure bases are refused', async () => {
  const { seen, client } = harness(() => empty());
  await assert.rejects(client.cancelSignIn('../admin'), ApiError);
  await assert.rejects(client.getSession('A'.repeat(64)), ApiError);
  assert.equal(seen.length, 0);
  assert.throws(
    () =>
      createAccessStoreClient({
        baseUrl: 'http://api.example.test',
        workloadToken: async () => 't',
      }),
    ApiError,
  );
});

const signedIn = {
  tenantId: 't',
  objectId: 'o',
  accessToken: 'synthetic-user-token',
  createdAt: 1,
  expiresAt: 2,
};
const stored = { state: 's', nonce: 'n', verifier: 'v', createdAt: 1, expiresAt: 2 };

function assertNoSecrets(error: Error, secrets: string[]) {
  const rendered = [
    error.message,
    String(error),
    JSON.stringify(error),
    JSON.stringify(Object.fromEntries(Object.entries(error))),
  ].join('\n');
  for (const secret of secrets) assert.equal(rendered.includes(secret), false);
}

test('errors never contain either token, even when the server echoes them', async () => {
  const problem = () =>
    new Response(
      JSON.stringify({
        title: 'Failure',
        detail: 'echo synthetic-user-token and synthetic-workload-token',
      }),
      { status: 503, headers: { 'Content-Type': 'application/problem+json' } },
    );
  const { client } = harness(problem);
  await assert.rejects(client.completeSignIn(transaction, session, signedIn), (error: Error) => {
    assert.ok(error instanceof ApiError);
    assert.equal(error.kind, 'http');
    assert.equal(error.status, 503);
    assertNoSecrets(error, ['synthetic-user-token', 'synthetic-workload-token']);
    return true;
  });
});

test('a failing workload credential never leaks its message', async () => {
  const seen: string[] = [];
  const client = createAccessStoreClient({
    baseUrl: 'https://api.example.test',
    workloadToken: async () => {
      throw new Error('credential failure synthetic-secret-value');
    },
    fetch: async (input) => {
      seen.push(String(input));
      return empty();
    },
  });
  await assert.rejects(client.deleteSession(session), (error: Error) => {
    assert.ok(error instanceof ApiError);
    assert.equal(error.kind, 'configuration');
    assertNoSecrets(error, ['synthetic-secret-value']);
    return true;
  });
  assert.equal(seen.length, 0);
});

test('no-content operations accept only 204, never a JSON or other 2xx response', async () => {
  const unexpected = [
    () => json({ ok: true }),
    () => json({}, 201),
    () => empty(200),
    () => empty(205),
  ];
  for (const response of unexpected) {
    const { client } = harness(response);
    await assert.rejects(client.putTransaction(transaction, stored), ApiError);
    await assert.rejects(client.completeSignIn(transaction, session, signedIn), ApiError);
    await assert.rejects(client.cancelSignIn(transaction), ApiError);
    await assert.rejects(client.deleteSession(session), ApiError);
  }
});

test('a 200 JSON response never reports a completed sign-in', async () => {
  const { client } = harness(() => json({ completed: true }));
  let result: boolean | undefined;
  await assert.rejects(async () => {
    result = await client.completeSignIn(transaction, session, signedIn);
  }, ApiError);
  assert.equal(result, undefined);
});

test('204 on claim or session read is an error, not an empty result', async () => {
  const { client } = harness(() => empty(204));
  await assert.rejects(client.claimTransaction(transaction), ApiError);
  await assert.rejects(client.getSession(session), ApiError);
});

test('a base URL with a path is a configuration error', () => {
  for (const baseUrl of ['https://api.example.test/v1', 'https://api.example.test/v1/']) {
    assert.throws(
      () => createAccessStoreClient({ baseUrl, workloadToken: async () => 't' }),
      (error: Error) => error instanceof ApiError && error.kind === 'configuration',
    );
  }
});

test('a missing or malformed workload token fails before any request', async () => {
  const seen: string[] = [];
  const client = createAccessStoreClient({
    baseUrl: 'https://api.example.test',
    workloadToken: async () => 'bad token',
    fetch: async (input) => {
      seen.push(String(input));
      return empty();
    },
  });
  await assert.rejects(client.deleteSession(session), ApiError);
  assert.equal(seen.length, 0);
});
