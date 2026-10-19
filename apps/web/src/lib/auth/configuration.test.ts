import assert from 'node:assert/strict';
import test from 'node:test';
import { AuthConfigurationError, readAuthConfiguration } from './configuration.ts';

const valid = {
  CLIS_AUTH_ENABLED: 'true',
  CLIS_AUTH_TENANT_ID: '11111111-1111-4111-8111-111111111111',
  CLIS_AUTH_CLIENT_ID: '22222222-2222-4222-8222-222222222222',
  CLIS_AUTH_API_CLIENT_ID: '33333333-3333-4333-8333-333333333333',
  CLIS_AUTH_ORIGIN: 'https://localhost:3000',
};

test('authentication is disabled by default without inspecting connected settings', () => {
  assert.deepEqual(readAuthConfiguration({}), { enabled: false });
  assert.deepEqual(
    readAuthConfiguration({ ...valid, CLIS_AUTH_ENABLED: 'false', CLIS_AUTH_TENANT_ID: 'invalid' }),
    { enabled: false },
  );
});

test('only explicit true or false enables or disables authentication', () => {
  for (const value of ['', 'TRUE', '1', 'yes', ' false ']) {
    assert.throws(
      () => readAuthConfiguration({ ...valid, CLIS_AUTH_ENABLED: value }),
      AuthConfigurationError,
    );
  }
});

test('enabled configuration derives one exact tenant, callback and delegated API scope', () => {
  const config = readAuthConfiguration(valid);
  assert.equal(config.enabled, true);
  if (!config.enabled) return;
  assert.equal(
    config.issuer,
    `https://login.microsoftonline.com/${valid.CLIS_AUTH_TENANT_ID}/v2.0`,
  );
  assert.equal(config.redirectUri, 'https://localhost:3000/auth/callback');
  assert.equal(config.scope, `openid api://${valid.CLIS_AUTH_API_CLIENT_ID}/clis.access`);
  assert.equal(config.origin, valid.CLIS_AUTH_ORIGIN);
});

test('enabled configuration requires three distinct non-empty GUID identity settings', () => {
  for (const field of ['CLIS_AUTH_TENANT_ID', 'CLIS_AUTH_CLIENT_ID', 'CLIS_AUTH_API_CLIENT_ID']) {
    for (const value of [
      undefined,
      '',
      'common',
      'organisations',
      'not-a-guid',
      '00000000-0000-0000-0000-000000000000',
    ]) {
      assert.throws(
        () => readAuthConfiguration({ ...valid, [field]: value }),
        AuthConfigurationError,
      );
    }
  }
  assert.throws(
    () => readAuthConfiguration({ ...valid, CLIS_AUTH_API_CLIENT_ID: valid.CLIS_AUTH_CLIENT_ID }),
    AuthConfigurationError,
  );
});

test('the origin must be an exact HTTPS origin without user information or routing', () => {
  for (const origin of [
    undefined,
    '',
    'http://localhost:3000',
    'https://user:password@localhost:3000',
    'https://localhost:3000/auth',
    'https://localhost:3000/?query=1',
    'https://localhost:3000/#fragment',
    'https://localhost:3000/',
    'https://localhost:3000\\other',
    'https://LOCALHOST:3000',
    'https://localhost:3000\n',
  ]) {
    assert.throws(
      () => readAuthConfiguration({ ...valid, CLIS_AUTH_ORIGIN: origin }),
      AuthConfigurationError,
    );
  }
});

test('configuration failures do not echo rejected values', () => {
  assert.throws(
    () => readAuthConfiguration({ ...valid, CLIS_AUTH_ORIGIN: 'synthetic-private-value' }),
    (error: Error) => {
      assert.ok(error instanceof AuthConfigurationError);
      assert.equal(error.message, 'Authentication configuration is invalid.');
      assert.doesNotMatch(error.message, /synthetic-private-value/);
      return true;
    },
  );
});
