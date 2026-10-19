import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import test from 'node:test';
import {
  AuthError,
  createBff,
  type AuthStore,
  type ServerSession,
  type SignInTransaction,
} from './bff.ts';
import { readAuthConfiguration } from './configuration.ts';
import { handleAuthentication } from './handlers.ts';

const config = readAuthConfiguration({
  CLIS_AUTH_ENABLED: 'true',
  CLIS_AUTH_TENANT_ID: '11111111-1111-4111-8111-111111111111',
  CLIS_AUTH_CLIENT_ID: '22222222-2222-4222-8222-222222222222',
  CLIS_AUTH_API_CLIENT_ID: '33333333-3333-4333-8333-333333333333',
  CLIS_AUTH_ORIGIN: 'https://localhost:3000',
});
if (!config.enabled) throw new Error('Synthetic configuration must be enabled.');
const configuration = config;
const providerKeys = await crypto.subtle.generateKey(
  {
    name: 'RSASSA-PKCS1-v1_5',
    modulusLength: 2048,
    publicExponent: new Uint8Array([1, 0, 1]),
    hash: 'SHA-256',
  },
  true,
  ['sign', 'verify'],
);
const clientKeys = await crypto.subtle.generateKey(
  {
    name: 'RSA-PSS',
    modulusLength: 2048,
    publicExponent: new Uint8Array([1, 0, 1]),
    hash: 'SHA-256',
  },
  false,
  ['sign', 'verify'],
);
const publicJwk = {
  ...(await crypto.subtle.exportKey('jwk', providerKeys.publicKey)),
  kid: 'synthetic-key',
  alg: 'RS256',
  use: 'sig',
};

function post(origin = configuration.origin) {
  return new Request(`${configuration.origin}/auth/sign-in`, {
    method: 'POST',
    headers: {
      Origin: origin,
      'Content-Type': 'application/x-www-form-urlencoded',
      'Sec-Fetch-Site': 'same-origin',
    },
  });
}

async function fixture({
  claims = {},
  badSignature = false,
  metadata = {},
  expiresIn = 600,
  token = {},
  onToken,
}: {
  claims?: Record<string, unknown>;
  badSignature?: boolean;
  metadata?: Record<string, unknown>;
  expiresIn?: number;
  token?: Record<string, unknown>;
  onToken?: () => Promise<void>;
} = {}) {
  const transactions = new Map<string, SignInTransaction>();
  const sessions = new Map<string, ServerSession>();
  const claimed = new Set<string>();
  const completed = new Map<string, string>();
  const store: AuthStore = {
    async putTransaction(key, value) {
      transactions.set(key, value);
    },
    async claimTransaction(key) {
      if (claimed.has(key)) return undefined;
      const transaction = transactions.get(key);
      if (transaction) claimed.add(key);
      return transaction;
    },
    async completeSignIn(transactionKey, sessionKey, session, previousSessionKey) {
      const transaction = transactions.get(transactionKey);
      if (
        !transaction ||
        !claimed.has(transactionKey) ||
        completed.has(transactionKey) ||
        transaction.expiresAt <= session.createdAt
      )
        return false;
      if (previousSessionKey) sessions.delete(previousSessionKey);
      sessions.set(sessionKey, session);
      completed.set(transactionKey, sessionKey);
      return true;
    },
    async cancelSignIn(transactionKey) {
      const sessionKey = completed.get(transactionKey);
      if (sessionKey) sessions.delete(sessionKey);
      transactions.delete(transactionKey);
      claimed.delete(transactionKey);
      completed.delete(transactionKey);
    },
    async getSession(key) {
      return sessions.get(key);
    },
    async deleteSession(key) {
      sessions.delete(key);
    },
  };
  let instant = Date.now();
  let nonce = '';
  let verifier = '';
  let tokenCalls = 0;
  const fetcher: typeof fetch = async (input, init) => {
    assert.equal(init?.redirect, 'error');
    assert.equal(init?.credentials, 'omit');
    const url = new URL(String(input));
    assert.equal(url.origin, 'https://login.microsoftonline.com');
    if (url.pathname.endsWith('/.well-known/openid-configuration'))
      return Response.json({
        issuer: configuration.issuer,
        authorization_endpoint: `https://login.microsoftonline.com/${configuration.tenantId}/oauth2/v2.0/authorize`,
        token_endpoint: `https://login.microsoftonline.com/${configuration.tenantId}/oauth2/v2.0/token`,
        jwks_uri: `https://login.microsoftonline.com/${configuration.tenantId}/discovery/v2.0/keys`,
        response_types_supported: ['code'],
        subject_types_supported: ['public'],
        id_token_signing_alg_values_supported: ['RS256'],
        token_endpoint_auth_methods_supported: ['private_key_jwt'],
        ...metadata,
      });
    if (url.pathname.endsWith('/keys')) return Response.json({ keys: [publicJwk] });
    if (url.pathname.endsWith('/token')) {
      tokenCalls++;
      await onToken?.();
      const body = new URLSearchParams(String(init?.body));
      assert.equal(body.get('grant_type'), 'authorization_code');
      assert.equal(body.get('redirect_uri'), configuration.redirectUri);
      assert.equal(body.get('code_verifier'), verifier);
      assert.ok(body.get('client_assertion'));
      assert.equal(body.has('client_secret'), false);
      const assertion = body.get('client_assertion')!.split('.');
      const assertionHeader = JSON.parse(Buffer.from(assertion[0], 'base64url').toString());
      const assertionClaims = JSON.parse(Buffer.from(assertion[1], 'base64url').toString());
      assert.equal(assertionHeader.alg, 'PS256');
      assert.equal(assertionHeader['x5t#S256'], Buffer.alloc(32, 1).toString('base64url'));
      assert.equal(assertionClaims.aud, url.href);
      assert.equal(assertionClaims.iss, configuration.clientId);
      assert.equal(assertionClaims.sub, configuration.clientId);
      assert.ok(
        await crypto.subtle.verify(
          { name: 'RSA-PSS', saltLength: 32 },
          clientKeys.publicKey,
          Buffer.from(assertion[2], 'base64url'),
          new TextEncoder().encode(`${assertion[0]}.${assertion[1]}`),
        ),
      );
      const header = Buffer.from(JSON.stringify({ alg: 'RS256', kid: 'synthetic-key' })).toString(
        'base64url',
      );
      const payload = Buffer.from(
        JSON.stringify({
          iss: configuration.issuer,
          aud: configuration.clientId,
          sub: 'synthetic-subject',
          tid: configuration.tenantId,
          oid: '44444444-4444-4444-8444-444444444444',
          ver: '2.0',
          nonce,
          iat: Math.floor(instant / 1000),
          exp: Math.floor(instant / 1000) + 600,
          ...claims,
        }),
      ).toString('base64url');
      const signature = await crypto.subtle.sign(
        'RSASSA-PKCS1-v1_5',
        providerKeys.privateKey,
        new TextEncoder().encode(`${header}.${payload}`),
      );
      if (badSignature) new Uint8Array(signature)[0] ^= 1;
      return Response.json({
        access_token: 'synthetic-server-only-access-token',
        id_token: `${header}.${payload}.${Buffer.from(signature).toString('base64url')}`,
        token_type: 'Bearer',
        scope: `api://${configuration.apiClientId}/clis.access`,
        expires_in: expiresIn,
        ...token,
      });
    }
    throw new Error('Unexpected synthetic issuer request; real network is forbidden.');
  };
  const bff = await createBff({
    configuration,
    store,
    privateKey: clientKeys.privateKey,
    certificateThumbprint: Buffer.alloc(32, 1).toString('base64url'),
    fetch: fetcher,
    now: () => instant,
  });
  async function begin() {
    const result = await bff.beginSignIn(post());
    const destination = new URL(result.redirectTo);
    nonce = destination.searchParams.get('nonce') ?? '';
    verifier = transactions.get(
      createHash('sha256').update(result.cookie.value).digest('hex'),
    )!.verifier;
    const callback = new URL(configuration.redirectUri);
    callback.searchParams.set('code', 'synthetic-code');
    callback.searchParams.set('state', destination.searchParams.get('state') ?? '');
    return { ...result, destination, callback };
  }
  return {
    bff,
    store,
    transactions,
    sessions,
    begin,
    advance: (milliseconds: number) => {
      instant += milliseconds;
    },
    tokenCalls: () => tokenCalls,
  };
}

test('sign-in uses independent browser binding, state, nonce and S256 PKCE; only digests enter storage', async () => {
  const context = await fixture();
  const start = await context.begin();
  assert.equal(start.destination.searchParams.get('response_type'), 'code');
  assert.equal(start.destination.searchParams.get('code_challenge_method'), 'S256');
  assert.equal(start.destination.searchParams.get('scope'), configuration.scope);
  assert.notEqual(start.cookie.value, start.destination.searchParams.get('state'));
  assert.ok(start.cookie.secure && start.cookie.httpOnly && start.cookie.path === '/');
  assert.equal(start.cookie.sameSite, 'lax');
  assert.equal(context.transactions.has(start.cookie.value), false);
  assert.equal(
    context.transactions.has(createHash('sha256').update(start.cookie.value).digest('hex')),
    true,
  );
  const transaction = [...context.transactions.values()][0];
  assert.equal(
    start.destination.searchParams.get('code_challenge'),
    createHash('sha256').update(transaction.verifier).digest('base64url'),
  );
});

test('verified callback rotates the session, keeps tokens server-side and cannot be replayed', async () => {
  const context = await fixture();
  const start = await context.begin();
  const result = await context.bff.finishSignIn(start.callback, start.cookie.value);
  assert.notEqual(result.cookie.value, start.cookie.value);
  assert.equal(result.cookie.name, '__Host-clis_session');
  assert.equal(result.transactionCookie.maxAge, 0);
  assert.equal(context.sessions.size, 1);
  assert.equal([...context.sessions.values()][0].accessToken, 'synthetic-server-only-access-token');
  assert.doesNotMatch(JSON.stringify(result), /access-token|44444444|verifier|nonce/);
  const status = await context.bff.sessionStatus(result.cookie.value);
  assert.equal(status.status, 'signed-in');
  assert.doesNotMatch(JSON.stringify(status), /access-token|44444444|11111111/);
  await assert.rejects(context.bff.finishSignIn(start.callback, start.cookie.value), AuthError);
  assert.equal(context.tokenCalls(), 1);
});

test('missing browser binding and wrong or duplicated state cannot establish a session', async () => {
  for (const defect of [
    'binding',
    'state',
    'duplicate-state',
    'duplicate-code',
    'callback-origin',
  ]) {
    const context = await fixture();
    const start = await context.begin();
    if (defect === 'state') start.callback.searchParams.set('state', 'wrong-state');
    if (defect === 'duplicate-state') start.callback.searchParams.append('state', 'duplicate');
    if (defect === 'duplicate-code') start.callback.searchParams.append('code', 'duplicate');
    if (defect === 'callback-origin') start.callback.hostname = 'example.invalid';
    await assert.rejects(
      context.bff.finishSignIn(
        start.callback,
        defect === 'binding' ? undefined : start.cookie.value,
      ),
      AuthError,
    );
    assert.equal(context.sessions.size, 0);
    assert.equal(context.tokenCalls(), 0);
  }
});

test('expired transactions fail before code redemption', async () => {
  const context = await fixture();
  const start = await context.begin();
  context.advance(300001);
  await assert.rejects(context.bff.finishSignIn(start.callback, start.cookie.value), AuthError);
  assert.equal(context.tokenCalls(), 0);
});

test('API and BFF clocks may differ by at most thirty seconds', async () => {
  for (const [skew, accepted] of [
    [30000, true],
    [31000, false],
  ] as const) {
    const context = await fixture();
    const start = await context.begin();
    for (const transaction of context.transactions.values()) transaction.createdAt += skew;
    const outcome = context.bff.finishSignIn(start.callback, start.cookie.value);
    if (accepted) await outcome;
    else await assert.rejects(outcome, AuthError);

    if (accepted) {
      const handle = [...context.sessions.keys()][0];
      const session = context.sessions.get(handle)!;
      session.createdAt += skew;
      const cookieHandle = (await outcome).cookie.value;
      assert.equal((await context.bff.sessionStatus(cookieHandle)).status, 'signed-in');
      session.createdAt += 1000;
      assert.equal((await context.bff.sessionStatus(cookieHandle)).status, 'signed-out');
    }
  }
});

test('ID token signature, nonce, audience, issuer, tenant and object identity are verified', async () => {
  for (const options of [
    { badSignature: true },
    { claims: { nonce: 'wrong-nonce' } },
    { claims: { aud: configuration.apiClientId } },
    { claims: { iss: 'https://example.invalid' } },
    { claims: { tid: '55555555-5555-4555-8555-555555555555' } },
    { claims: { oid: '' } },
    { claims: { ver: '1.0' } },
  ]) {
    const context = await fixture(options);
    const start = await context.begin();
    await assert.rejects(
      context.bff.finishSignIn(start.callback, start.cookie.value),
      (error: Error) => {
        assert.ok(error instanceof AuthError);
        assert.equal(error.message, 'The authentication request could not be completed.');
        return true;
      },
    );
    assert.equal(context.sessions.size, 0);
  }
});

test('session expiry and same-origin sign-out invalidate server access', async () => {
  const context = await fixture();
  const first = await context.begin();
  const signedIn = await context.bff.finishSignIn(first.callback, first.cookie.value);
  await assert.rejects(
    context.bff.signOut(post('https://example.invalid'), signedIn.cookie.value),
    AuthError,
  );
  assert.equal((await context.bff.sessionStatus(signedIn.cookie.value)).status, 'signed-in');
  const signedOut = await context.bff.signOut(post(), signedIn.cookie.value);
  assert.equal(signedOut.cookie.maxAge, 0);
  assert.equal((await context.bff.sessionStatus(signedIn.cookie.value)).status, 'signed-out');
  const second = await context.begin();
  const expiring = await context.bff.finishSignIn(second.callback, second.cookie.value);
  context.advance(600001);
  assert.equal((await context.bff.sessionStatus(expiring.cookie.value)).status, 'signed-out');
  assert.equal(context.sessions.size, 0);
});

test('login CSRF, foreign metadata endpoints and unavailable storage fail closed', async () => {
  const context = await fixture();
  await assert.rejects(context.bff.beginSignIn(post('https://example.invalid')), AuthError);
  await assert.rejects(
    context.bff.beginSignIn(new Request(`${configuration.origin}/auth/sign-in`)),
    AuthError,
  );
  await assert.rejects(
    fixture({ metadata: { token_endpoint: 'https://example.invalid/token' } }),
    AuthError,
  );
  const start = await context.begin();
  context.store.claimTransaction = async () => {
    throw new Error('Synthetic private database detail');
  };
  await assert.rejects(
    context.bff.finishSignIn(start.callback, start.cookie.value),
    (error: Error) => {
      assert.ok(error instanceof AuthError);
      assert.equal(error.code, 'unavailable');
      assert.doesNotMatch(error.message, /database/);
      return true;
    },
  );
  assert.equal(context.tokenCalls(), 0);
});

test('concurrent callback consumption creates only one session', async () => {
  const context = await fixture();
  const start = await context.begin();
  const results = await Promise.allSettled([
    context.bff.finishSignIn(start.callback, start.cookie.value),
    context.bff.finishSignIn(start.callback, start.cookie.value),
  ]);
  assert.equal(results.filter((result) => result.status === 'fulfilled').length, 1);
  assert.equal(context.sessions.size, 1);
  assert.equal(context.tokenCalls(), 1);
});

test('reauthentication deletes the old session instead of reusing its handle', async () => {
  const context = await fixture();
  const first = await context.begin();
  const previous = await context.bff.finishSignIn(first.callback, first.cookie.value);
  const second = await context.begin();
  const current = await context.bff.finishSignIn(
    second.callback,
    second.cookie.value,
    previous.cookie.value,
  );
  assert.notEqual(current.cookie.value, previous.cookie.value);
  assert.equal((await context.bff.sessionStatus(previous.cookie.value)).status, 'signed-out');
  assert.equal((await context.bff.sessionStatus(current.cookie.value)).status, 'signed-in');
  assert.equal(context.sessions.size, 1);
});

test('sign-out cancels the pending transaction and rejects its later callback', async () => {
  const context = await fixture();
  const start = await context.begin();
  await context.bff.signOut(post(), undefined, start.cookie.value);
  await assert.rejects(context.bff.finishSignIn(start.callback, start.cookie.value), AuthError);
  assert.equal(context.tokenCalls(), 0);
});

test('sign-out cancels a callback already redeeming its code', async () => {
  const entered = Promise.withResolvers<void>();
  const release = Promise.withResolvers<void>();
  const context = await fixture({
    onToken: async () => {
      entered.resolve();
      await release.promise;
    },
  });
  const start = await context.begin();
  const finishing = context.bff.finishSignIn(start.callback, start.cookie.value);
  await entered.promise;
  await context.bff.signOut(post(), undefined, start.cookie.value);
  const rejection = assert.rejects(finishing, AuthError);
  release.resolve();
  await rejection;
  assert.equal(context.sessions.size, 0);
});

test('sign-out revokes a committed callback even before its session cookie reaches the browser', async () => {
  const context = await fixture();
  const start = await context.begin();
  const callback = await context.bff.finishSignIn(start.callback, start.cookie.value);
  await context.bff.signOut(post(), undefined, start.cookie.value);
  assert.deepEqual(await context.bff.sessionStatus(callback.cookie.value), {
    status: 'signed-out',
  });
  assert.equal(context.sessions.size, 0);
});

test('a transaction expiring during code redemption cannot commit a session', async () => {
  const context = await fixture({
    onToken: async () => {
      context.advance(300001);
    },
  });
  const start = await context.begin();
  await assert.rejects(context.bff.finishSignIn(start.callback, start.cookie.value), AuthError);
  assert.equal(context.sessions.size, 0);
});

test('a replacement login cancels the prior bound callback before overwriting its cookie', async () => {
  const entered = Promise.withResolvers<void>();
  const release = Promise.withResolvers<void>();
  const context = await fixture({
    onToken: async () => {
      entered.resolve();
      await release.promise;
    },
  });
  const start = await context.begin();
  const finishing = context.bff.finishSignIn(start.callback, start.cookie.value);
  await entered.promise;
  const replacement = await context.bff.beginSignIn(post(), start.cookie.value);
  assert.notEqual(replacement.cookie.value, start.cookie.value);
  const rejection = assert.rejects(finishing, AuthError);
  release.resolve();
  await rejection;
  assert.equal(context.sessions.size, 0);
});

test('a duplicate callback cannot discard logout cancellation while another callback is redeeming', async () => {
  const entered = Promise.withResolvers<void>();
  const release = Promise.withResolvers<void>();
  const context = await fixture({
    onToken: async () => {
      entered.resolve();
      await release.promise;
    },
  });
  const start = await context.begin();
  const source = {
    CLIS_AUTH_ENABLED: 'true',
    CLIS_AUTH_TENANT_ID: configuration.tenantId,
    CLIS_AUTH_CLIENT_ID: configuration.clientId,
    CLIS_AUTH_API_CLIENT_ID: configuration.apiClientId,
    CLIS_AUTH_ORIGIN: configuration.origin,
  };
  const request = () =>
    new Request(start.callback, {
      headers: { Cookie: `__Host-clis_signin=${start.cookie.value}` },
    });
  const finishing = handleAuthentication(request(), { source, bff: context.bff });
  await entered.promise;
  const duplicate = await handleAuthentication(request(), { source, bff: context.bff });
  assert.equal(duplicate.status, 401);
  assert.equal(duplicate.cookies.get('__Host-clis_signin')?.maxAge, 0);
  const logout = await handleAuthentication(
    new Request(`${configuration.origin}/auth/sign-out`, {
      method: 'POST',
      headers: {
        Origin: configuration.origin,
        'Content-Type': 'application/x-www-form-urlencoded',
      },
    }),
    { source, bff: context.bff },
  );
  assert.equal(logout.status, 303);
  release.resolve();
  assert.equal((await finishing).status, 401);
  assert.equal(context.sessions.size, 0);
});

test('missing scope, unusable token lifetime, missing ID token and expired ID tokens fail closed', async () => {
  for (const options of [
    { token: { scope: 'openid' } },
    { expiresIn: 0 },
    { token: { id_token: undefined } },
    { claims: { exp: Math.floor(Date.now() / 1000) - 120 } },
  ]) {
    const context = await fixture(options);
    const start = await context.begin();
    await assert.rejects(context.bff.finishSignIn(start.callback, start.cookie.value), AuthError);
    assert.equal(context.sessions.size, 0);
  }
});

test('a failed session write cannot return a browser session', async () => {
  const context = await fixture();
  const start = await context.begin();
  context.store.completeSignIn = async () => {
    throw new Error('Synthetic private write failure');
  };
  await assert.rejects(
    context.bff.finishSignIn(start.callback, start.cookie.value),
    (error: Error) => {
      assert.ok(error instanceof AuthError);
      assert.equal(error.code, 'unavailable');
      assert.doesNotMatch(error.message, /private/);
      return true;
    },
  );
  assert.equal(context.sessions.size, 0);
});
