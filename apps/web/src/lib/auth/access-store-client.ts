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
  createApiClient({ baseUrl });
  const base = new URL(baseUrl);
  if (base.protocol !== 'https:') {
    throw new ApiError('configuration', 'The access store API must use HTTPS.');
  }
  if (base.pathname !== '/') {
    throw new ApiError('configuration', 'The access store API base URL must not include a path.');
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
    let status: number | undefined;
    const api = createApiClient({
      baseUrl,
      fetch: async (input, init) => {
        const response = await (fetcher ?? globalThis.fetch)(input, init);
        status = response.status;
        return response;
      },
    });
    try {
      const value = await api.request(`/internal/v1/access${path}`, {
        method,
        headers: { Authorization: `Bearer ${token}` },
        json,
        parse,
      });
      return { value, status };
    } catch (error) {
      // Problem Details may echo request data, so only safe metadata survives.
      if (error instanceof ApiError) {
        throw new ApiError(error.kind, error.message, {
          status: error.status,
          correlationId: error.correlationId,
        });
      }
      throw error;
    }
  }

  async function body<Result>(
    method: 'GET' | 'POST',
    path: string,
    parse: (value: JsonValue) => Result,
  ) {
    const { value, status } = await call(method, path, parse);
    if (value === undefined || status !== 200)
      throw new ApiError('response', 'The API returned an unexpected response.');
    return value;
  }

  async function noContent(method: 'POST' | 'DELETE', path: string, json?: JsonValue) {
    const { status } = await call(
      method,
      path,
      () => {
        throw new Error('Unexpected response body.');
      },
      json,
    );
    if (status !== 204) throw new ApiError('response', 'The API returned an unexpected response.');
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
      await noContent('POST', '/transactions', {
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
        await noContent('POST', `/transactions/${digest(transactionKey)}/complete`, {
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
      await noContent('POST', `/transactions/${digest(transactionKey)}/cancel`);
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
      await noContent('DELETE', `/sessions/${digest(key)}`);
    },
  };
}
