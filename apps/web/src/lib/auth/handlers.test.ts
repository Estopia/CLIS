import assert from 'node:assert/strict';
import test from 'node:test';
import { AuthError, type createBff } from './bff.ts';
import { authenticationReadiness, handleAuthentication } from './handlers.ts';

const source = {
  CLIS_AUTH_ENABLED: 'true',
  CLIS_AUTH_TENANT_ID: '11111111-1111-4111-8111-111111111111',
  CLIS_AUTH_CLIENT_ID: '22222222-2222-4222-8222-222222222222',
  CLIS_AUTH_API_CLIENT_ID: '33333333-3333-4333-8333-333333333333',
  CLIS_AUTH_ORIGIN: 'https://localhost:3000',
};

function boundaryBff(): Awaited<ReturnType<typeof createBff>> {
  const cookie = {
    name: '__Host-clis_session',
    value: 'synthetic-opaque-handle',
    maxAge: 600,
    secure: true,
    httpOnly: true,
    path: '/',
    sameSite: 'lax' as const,
  };
  const transactionCookie = { ...cookie, name: '__Host-clis_signin', value: '', maxAge: 0 };
  return {
    async cancelSignIn(transaction) {
      assert.equal(transaction, 'synthetic-transaction');
    },
    async beginSignIn(_request, transaction) {
      assert.equal(transaction, 'synthetic-transaction');
      return {
        redirectTo: 'https://login.microsoftonline.com/synthetic-authorisation',
        cookie: { ...cookie, name: '__Host-clis_signin' },
        transactionCookie: undefined,
      };
    },
    async finishSignIn(_callback, transaction, previousSession) {
      assert.equal(transaction, 'synthetic-transaction');
      assert.equal(previousSession, 'synthetic-session');
      return { redirectTo: source.CLIS_AUTH_ORIGIN, cookie, transactionCookie };
    },
    async sessionStatus(handle) {
      assert.equal(handle, 'synthetic-session');
      return {
        status: 'signed-in',
        expiresAt: 1800000000000,
        accessToken: 'synthetic-private-token',
        objectId: 'synthetic-private-identity',
      };
    },
    async signOut(_request, handle, transaction) {
      assert.equal(handle, 'synthetic-session');
      assert.equal(transaction, 'synthetic-transaction');
      return {
        redirectTo: source.CLIS_AUTH_ORIGIN,
        cookie: { ...cookie, value: '', maxAge: 0 },
        transactionCookie,
      };
    },
  };
}

function boundaryRequest(action: string, method = 'GET') {
  return new Request(`${source.CLIS_AUTH_ORIGIN}/auth/${action}`, {
    method,
    headers: {
      Cookie: '__Host-clis_session=synthetic-session; __Host-clis_signin=synthetic-transaction',
    },
  });
}

test('default route status is explicitly disabled with no cookies or identity details', async () => {
  const response = await handleAuthentication(new Request('https://localhost:3000/auth/session'), {
    source: {},
  });
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { status: 'disabled', laboratoryAccess: 'unavailable' });
  assert.equal(response.headers.get('Set-Cookie'), null);
  assert.equal(response.headers.get('Cache-Control'), 'no-store');
  assert.equal(response.headers.get('Referrer-Policy'), 'no-referrer');
});

test('enabled configuration without durable sessions remains unavailable, never mock signed-in', async () => {
  for (const [path, method] of [
    ['session', 'GET'],
    ['sign-in', 'POST'],
    ['callback', 'GET'],
    ['sign-out', 'POST'],
  ]) {
    const response = await handleAuthentication(
      new Request(`https://localhost:3000/auth/${path}`, { method }),
      { source },
    );
    assert.equal(response.status, 503);
    assert.equal(response.headers.get('Set-Cookie'), null);
    assert.deepEqual(await response.json(), {
      status: 'unavailable',
      laboratoryAccess: 'unavailable',
    });
  }
});

test('invalid settings have a safe error response and do not start discovery', async () => {
  const response = await handleAuthentication(new Request('https://localhost:3000/auth/session'), {
    source: { ...source, CLIS_AUTH_ORIGIN: 'synthetic-private-setting' },
  });
  assert.equal(response.status, 503);
  assert.doesNotMatch(
    await response.text(),
    /synthetic-private-setting|11111111|22222222|33333333/,
  );
});

test('unknown actions and unsafe methods cannot trigger sign-in or sign-out', async () => {
  for (const action of ['sign-in', 'sign-out']) {
    const response = await handleAuthentication(
      new Request(`https://localhost:3000/auth/${action}`),
      { source },
    );
    assert.equal(response.status, 405);
    assert.equal(response.headers.get('Allow'), 'POST');
    assert.equal(response.headers.get('Set-Cookie'), null);
    assert.equal(response.headers.get('Cache-Control'), 'no-store');
  }
  assert.equal(
    (await handleAuthentication(new Request('https://localhost:3000/auth/unknown'))).status,
    404,
  );
});

test('readiness distinguishes disconnected defaults from unavailable connected prerequisites', () => {
  assert.equal(authenticationReadiness({}), 'disabled');
  assert.equal(authenticationReadiness(source), 'unavailable');
  assert.equal(
    authenticationReadiness({ ...source, CLIS_AUTH_TENANT_ID: 'invalid' }),
    'unavailable',
  );
});

test('command responses serialise secure host-only cookies and redirect with no cacheable content', async () => {
  for (const [action, method] of [
    ['sign-in', 'POST'],
    ['callback', 'GET'],
    ['sign-out', 'POST'],
  ]) {
    const response = await handleAuthentication(boundaryRequest(action, method), {
      source,
      bff: boundaryBff(),
    });
    assert.equal(response.status, 303);
    assert.equal(
      response.headers.get('Location'),
      new URL(
        action === 'sign-in'
          ? 'https://login.microsoftonline.com/synthetic-authorisation'
          : source.CLIS_AUTH_ORIGIN,
      ).href,
    );
    assert.equal(response.headers.get('Cache-Control'), 'no-store');
    const cookies = response.headers.getSetCookie();
    assert.equal(cookies.length, action === 'sign-in' ? 1 : 2);
    for (const cookie of cookies) {
      assert.match(cookie, /^__Host-clis_(session|signin)=/);
      for (const attribute of ['Secure', 'HttpOnly', 'SameSite=lax', 'Path=/'])
        assert.ok(cookie.includes(attribute));
      assert.doesNotMatch(cookie, /Domain=|private-token|private-identity/i);
    }
    if (action !== 'sign-in')
      assert.match(
        cookies.find((cookie) => cookie.startsWith('__Host-clis_signin='))!,
        /Max-Age=0/,
      );
    if (action === 'sign-out') assert.ok(cookies.every((cookie) => cookie.includes('Max-Age=0')));
  }
});

test('signed-in route JSON allows only public expiry and status, never tokens or identity', async () => {
  const response = await handleAuthentication(boundaryRequest('session'), {
    source,
    bff: boundaryBff(),
  });
  assert.deepEqual(await response.json(), {
    status: 'signed-in',
    expiresAt: 1800000000000,
    laboratoryAccess: 'unavailable',
  });
  assert.equal(response.headers.get('Set-Cookie'), null);
});

test('failed cancellation retains the browser binding and reports unavailable instead of clearing it', async () => {
  const bff = {
    ...boundaryBff(),
    async finishSignIn() {
      throw new AuthError('invalid-session');
    },
    async cancelSignIn() {
      throw new Error('synthetic-private-cancellation-failure');
    },
  };
  const response = await handleAuthentication(boundaryRequest('callback'), { source, bff });
  assert.equal(response.status, 503);
  assert.equal(response.headers.get('Set-Cookie'), null);
  assert.equal(response.headers.get('Cache-Control'), 'no-store');
  assert.doesNotMatch(await response.text(), /synthetic-private/);
});

test('callback failures clear the binding cookie and map safe errors without leaking details', async () => {
  for (const [error, status] of [
    [new AuthError('invalid-request'), 400],
    [new AuthError('invalid-session'), 401],
    [new AuthError('unavailable'), 503],
    [new Error('synthetic-private-store-detail'), 503],
  ] as const) {
    const bff = {
      ...boundaryBff(),
      async finishSignIn() {
        throw error;
      },
    };
    const response = await handleAuthentication(boundaryRequest('callback'), { source, bff });
    assert.equal(response.status, status);
    assert.deepEqual(await response.json(), {
      title: 'Authentication request could not be completed',
      status,
    });
    assert.equal(response.headers.get('Cache-Control'), 'no-store');
    assert.match(response.headers.get('Set-Cookie')!, /^__Host-clis_signin=;.*Max-Age=0/);
    assert.equal(response.cookies.get('__Host-clis_signin')?.secure, true);
    assert.equal(response.cookies.get('__Host-clis_signin')?.httpOnly, true);
  }
});
