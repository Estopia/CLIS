import 'server-only';
import { ApiError, createApiClient, type JsonValue } from '../api/client.ts';
import type { AuthStore, ServerSession, SignInTransaction } from './bff.ts';

const digestPattern = /^[0-9a-f]{64}$/;
const tokenPattern = /^[A-Za-z0-9._~+/=-]+$/;

export interface AccessStoreClientOptions {
  baseUrl: string;
  workloadToken: () => Promise<string>;
  fetch?: typeof fetch;
}

type Json = Record<string, JsonValue>;

function object(value: JsonValue): Json {
  if (!value || typeof value !== 'object' || Array.isArray(value))
    throw new Error('Unexpected response.');
  return value;
}

function text(value: JsonValue | undefined): string {
  if (typeof value !== 'string' || value.length === 0) throw new Error('Unexpected response.');
  return value;
}

function milliseconds(value: JsonValue | undefined): number {
  if (typeof value !== 'number' || !Number.isSafeInteger(value) || value <= 0)
    throw new Error('Unexpected response.');
  return value;
}

function digest(value: string): string {
  if (!digestPattern.test(value))
    throw new ApiError('configuration', 'The access store key is invalid.');
  return value;
}

export function createAccessStoreClient({
  baseUrl,
  workloadToken,
  fetch: fetcher,
}: AccessStoreClientOptions): AuthStore {
  const api = createApiClient({ baseUrl, fetch: fetcher });
  if (new URL(baseUrl).protocol !== 'https:') {
    throw new ApiError('configuration', 'The access store API must use HTTPS.');
  }

  async function call<Result>(
    method: 'GET' | 'POST' | 'DELETE',
    path: string,
    parse: (value: JsonValue) => Result,
    json?: JsonValue,
  ) {
    let token: string;
    try {
      token = await workloadToken();
    } catch {
      throw new ApiError('configuration', 'The workload credential is unavailable.');
    }
    if (typeof token !== 'string' || !tokenPattern.test(token)) {
      throw new ApiError('configuration', 'The workload credential is unavailable.');
    }
    return api.request(`/internal/v1/access${path}`, {
      method,
      headers: { Authorization: `Bearer ${token}` },
      json,
      parse,
    });
  }

  async function body<Result>(
    method: 'GET' | 'POST',
    path: string,
    parse: (value: JsonValue) => Result,
  ) {
    const result = await call(method, path, parse);
    if (result === undefined) throw new ApiError('response', 'The API returned no content.');
    return result;
  }

  async function unlessStatus<Result>(status: number, action: () => Promise<Result>) {
    try {
      return await action();
    } catch (error) {
      if (error instanceof ApiError && error.kind === 'http' && error.status === status)
        return undefined;
      throw error;
    }
  }

  return {
    async putTransaction(key: string, value: SignInTransaction) {
      await call('POST', '/transactions', () => undefined, {
        transactionDigest: digest(key),
        state: value.state,
        nonce: value.nonce,
        codeVerifier: value.verifier,
      });
    },

    claimTransaction: (key: string) =>
      unlessStatus(409, () =>
        body('POST', `/transactions/${digest(key)}/claim`, (value): SignInTransaction => {
          const response = object(value);
          return {
            state: text(response.state),
            nonce: text(response.nonce),
            verifier: text(response.codeVerifier),
            createdAt: milliseconds(response.createdAtUnixMilliseconds),
            expiresAt: milliseconds(response.expiresAtUnixMilliseconds),
          };
        }),
      ),

    async completeSignIn(transactionKey, sessionKey, session: ServerSession, previousSessionKey) {
      const completed = await unlessStatus(409, async () => {
        await call('POST', `/transactions/${digest(transactionKey)}/complete`, () => undefined, {
          transactionDigest: transactionKey,
          sessionDigest: digest(sessionKey),
          previousSessionDigest:
            previousSessionKey === undefined ? null : digest(previousSessionKey),
          accessToken: session.accessToken,
        });
        return true;
      });
      return completed === true;
    },

    async cancelSignIn(transactionKey: string) {
      await call('POST', `/transactions/${digest(transactionKey)}/cancel`, () => undefined);
    },

    getSession: (key: string) =>
      unlessStatus(404, () =>
        body('GET', `/sessions/${digest(key)}`, (value): ServerSession => {
          const response = object(value);
          return {
            tenantId: text(response.tenantId),
            objectId: text(response.objectId),
            accessToken: text(response.accessToken),
            createdAt: milliseconds(response.createdAtUnixMilliseconds),
            expiresAt: milliseconds(response.expiresAtUnixMilliseconds),
          };
        }),
      ),

    async deleteSession(key: string) {
      await call('DELETE', `/sessions/${digest(key)}`, () => undefined);
    },
  };
}
