import 'server-only';
import { createHash, randomBytes } from 'node:crypto';
import * as oidc from 'openid-client';
import type { EnabledAuthConfiguration } from './configuration.ts';

const transactionLifetime = 5 * 60 * 1000;
const sessionLifetime = 15 * 60 * 1000;
const clockSkew = 30 * 1000;
const handlePattern = /^[A-Za-z0-9_-]{43}$/;
const identityPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export interface SignInTransaction {
  state: string;
  nonce: string;
  verifier: string;
  createdAt: number;
  expiresAt: number;
}

export interface ServerSession {
  tenantId: string;
  objectId: string;
  accessToken: string;
  createdAt: number;
  expiresAt: number;
}

export interface AuthStore {
  putTransaction(key: string, value: SignInTransaction): Promise<void>;
  claimTransaction(key: string): Promise<SignInTransaction | undefined>;
  completeSignIn(
    transactionKey: string,
    sessionKey: string,
    session: ServerSession,
    previousSessionKey?: string,
  ): Promise<boolean>;
  cancelSignIn(transactionKey: string): Promise<void>;
  getSession(key: string): Promise<ServerSession | undefined>;
  deleteSession(key: string): Promise<void>;
}

export class AuthError extends Error {
  readonly code: 'unavailable' | 'invalid-request' | 'invalid-session';

  constructor(code: AuthError['code']) {
    super('The authentication request could not be completed.');
    this.name = 'AuthError';
    this.code = code;
  }
}

function digest(handle: string): string {
  return createHash('sha256').update(handle).digest('hex');
}

function cookie(name: string, value: string, maxAge: number) {
  return { name, value, maxAge, httpOnly: true, secure: true, sameSite: 'lax' as const, path: '/' };
}

function sameOriginPost(request: Request, origin: string) {
  if (
    request.method !== 'POST' ||
    new URL(request.url).origin !== origin ||
    request.headers.get('Origin') !== origin ||
    ![null, 'same-origin'].includes(request.headers.get('Sec-Fetch-Site')) ||
    request.headers.get('Content-Type')?.split(';')[0].trim() !==
      'application/x-www-form-urlencoded'
  ) {
    throw new AuthError('invalid-request');
  }
}

export async function createBff({
  configuration,
  store,
  privateKey,
  certificateThumbprint,
  fetch: fetcher = globalThis.fetch,
  now = Date.now,
}: {
  configuration: EnabledAuthConfiguration;
  store: AuthStore;
  privateKey: CryptoKey;
  certificateThumbprint: string;
  fetch?: typeof fetch;
  now?: () => number;
}) {
  if (
    !store ||
    privateKey.type !== 'private' ||
    privateKey.algorithm.name !== 'RSA-PSS' ||
    (privateKey.algorithm as RsaHashedKeyAlgorithm).modulusLength < 2048 ||
    (privateKey.algorithm as RsaHashedKeyAlgorithm).hash.name !== 'SHA-256' ||
    !privateKey.usages.includes('sign') ||
    !handlePattern.test(certificateThumbprint)
  ) {
    throw new AuthError('unavailable');
  }

  let provider: oidc.Configuration;
  try {
    provider = await oidc.discovery(
      new URL(configuration.issuer),
      configuration.clientId,
      { token_endpoint_auth_method: 'private_key_jwt', id_token_signed_response_alg: 'RS256' },
      oidc.PrivateKeyJwt(privateKey, {
        [oidc.modifyAssertion](header, claims) {
          header['x5t#S256'] = certificateThumbprint;
          const tokenEndpoint = provider.serverMetadata().token_endpoint;
          if (!tokenEndpoint) throw new AuthError('unavailable');
          claims.aud = tokenEndpoint;
        },
      }),
      {
        timeout: 10,
        execute: [oidc.enableNonRepudiationChecks],
        [oidc.customFetch]: async (input, options) => {
          const url = new URL(input);
          if (
            url.origin !== 'https://login.microsoftonline.com' ||
            url.username ||
            url.password ||
            url.hash
          ) {
            throw new AuthError('unavailable');
          }
          const body =
            options.body instanceof Uint8Array ? new Uint8Array(options.body) : options.body;
          return fetcher(input, { ...options, body, redirect: 'error', credentials: 'omit' });
        },
      },
    );
    const metadata = provider.serverMetadata();
    for (const endpoint of [
      metadata.authorization_endpoint,
      metadata.token_endpoint,
      metadata.jwks_uri,
    ]) {
      if (
        !endpoint ||
        new URL(endpoint).origin !== 'https://login.microsoftonline.com' ||
        new URL(endpoint).username ||
        new URL(endpoint).password ||
        new URL(endpoint).hash
      ) {
        throw new AuthError('unavailable');
      }
    }
  } catch {
    throw new AuthError('unavailable');
  }

  async function cancelSignIn(handle: string | undefined) {
    try {
      if (handle && handlePattern.test(handle)) await store.cancelSignIn(digest(handle));
    } catch {
      throw new AuthError('unavailable');
    }
  }

  return Object.freeze({
    cancelSignIn,
    async beginSignIn(request: Request, previousTransaction?: string) {
      sameOriginPost(request, configuration.origin);
      try {
        await cancelSignIn(previousTransaction);
        const handle = randomBytes(32).toString('base64url');
        const verifier = oidc.randomPKCECodeVerifier();
        const state = oidc.randomState();
        const nonce = oidc.randomNonce();
        const createdAt = now();
        const redirectTo = oidc.buildAuthorizationUrl(provider, {
          redirect_uri: configuration.redirectUri,
          scope: configuration.scope,
          response_type: 'code',
          response_mode: 'query',
          code_challenge: await oidc.calculatePKCECodeChallenge(verifier),
          code_challenge_method: 'S256',
          state,
          nonce,
        });
        await store.putTransaction(digest(handle), {
          state,
          nonce,
          verifier,
          createdAt,
          expiresAt: createdAt + transactionLifetime,
        });
        return {
          redirectTo: redirectTo.href,
          cookie: cookie('__Host-clis_signin', handle, transactionLifetime / 1000),
          transactionCookie: undefined,
        };
      } catch {
        throw new AuthError('unavailable');
      }
    },

    async finishSignIn(
      callback: URL,
      transactionHandle: string | undefined,
      previousSession?: string,
    ) {
      if (
        callback.origin + callback.pathname !== configuration.redirectUri ||
        callback.username ||
        callback.password ||
        callback.hash ||
        callback.searchParams.getAll('state').length !== 1 ||
        callback.searchParams.getAll('code').length !== 1 ||
        callback.searchParams.has('error') ||
        !transactionHandle ||
        !handlePattern.test(transactionHandle)
      ) {
        throw new AuthError('invalid-request');
      }
      let transaction: SignInTransaction | undefined;
      try {
        transaction = await store.claimTransaction(digest(transactionHandle));
      } catch {
        throw new AuthError('unavailable');
      }
      if (
        !transaction ||
        !Number.isFinite(transaction.createdAt) ||
        !Number.isFinite(transaction.expiresAt) ||
        transaction.createdAt > now() + clockSkew ||
        transaction.expiresAt <= now() ||
        transaction.expiresAt - transaction.createdAt > transactionLifetime
      ) {
        throw new AuthError('invalid-session');
      }

      let session: ServerSession;
      try {
        const tokens = await oidc.authorizationCodeGrant(provider, callback, {
          pkceCodeVerifier: transaction.verifier,
          expectedState: transaction.state,
          expectedNonce: transaction.nonce,
          idTokenExpected: true,
        });
        const claims = tokens.claims();
        const objectId = claims?.oid;
        const expiresIn = tokens.expires_in;
        if (
          claims?.tid !== configuration.tenantId ||
          claims?.ver !== '2.0' ||
          typeof objectId !== 'string' ||
          !identityPattern.test(objectId) ||
          objectId === '00000000-0000-0000-0000-000000000000' ||
          tokens.token_type.toLowerCase() !== 'bearer' ||
          !tokens.scope?.split(' ').includes(`api://${configuration.apiClientId}/clis.access`) ||
          !Number.isSafeInteger(expiresIn) ||
          !expiresIn ||
          expiresIn <= 0
        ) {
          throw new AuthError('invalid-session');
        }
        session = {
          tenantId: configuration.tenantId,
          objectId: objectId.toLowerCase(),
          accessToken: tokens.access_token,
          createdAt: now(),
          expiresAt: now() + Math.min(expiresIn * 1000, sessionLifetime),
        };
      } catch {
        throw new AuthError('invalid-session');
      }

      try {
        const handle = randomBytes(32).toString('base64url');
        const previousSessionKey =
          previousSession && handlePattern.test(previousSession)
            ? digest(previousSession)
            : undefined;
        const completed = await store.completeSignIn(
          digest(transactionHandle),
          digest(handle),
          session,
          previousSessionKey,
        );
        if (!completed) throw new AuthError('invalid-session');
        return {
          redirectTo: configuration.origin,
          cookie: cookie(
            '__Host-clis_session',
            handle,
            Math.floor((session.expiresAt - now()) / 1000),
          ),
          transactionCookie: cookie('__Host-clis_signin', '', 0),
        };
      } catch (error) {
        if (error instanceof AuthError) throw error;
        throw new AuthError('unavailable');
      }
    },

    async sessionStatus(handle: string | undefined) {
      if (!handle || !handlePattern.test(handle)) return { status: 'signed-out' as const };
      try {
        const session = await store.getSession(digest(handle));
        if (!session) return { status: 'signed-out' as const };
        if (
          !Number.isFinite(session.createdAt) ||
          !Number.isFinite(session.expiresAt) ||
          session.createdAt > now() + clockSkew ||
          session.expiresAt <= now() ||
          session.expiresAt - session.createdAt > sessionLifetime ||
          session.tenantId !== configuration.tenantId
        ) {
          await store.deleteSession(digest(handle));
          return { status: 'signed-out' as const };
        }
        return { status: 'signed-in' as const, expiresAt: session.expiresAt };
      } catch {
        throw new AuthError('unavailable');
      }
    },

    async signOut(request: Request, handle: string | undefined, transactionHandle?: string) {
      sameOriginPost(request, configuration.origin);
      try {
        if (handle && handlePattern.test(handle)) await store.deleteSession(digest(handle));
        await cancelSignIn(transactionHandle);
        return {
          redirectTo: configuration.origin,
          cookie: cookie('__Host-clis_session', '', 0),
          transactionCookie: cookie('__Host-clis_signin', '', 0),
        };
      } catch {
        throw new AuthError('unavailable');
      }
    },
  });
}
