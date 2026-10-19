import { environment } from '../config/environment.ts';

export type JsonValue =
  string | number | boolean | null | JsonValue[] | { [key: string]: JsonValue };

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  correlationId?: string;
}

type ErrorKind = 'configuration' | 'network' | 'http' | 'response';
type ErrorMetadata = { status?: number; problem?: ProblemDetails; correlationId?: string };

export class ApiError extends Error {
  readonly kind: ErrorKind;
  readonly status?: number;
  readonly problem?: ProblemDetails;
  readonly correlationId?: string;

  constructor(kind: ErrorKind, message: string, metadata: ErrorMetadata = {}) {
    super(message);
    this.name = 'ApiError';
    this.kind = kind;
    this.status = metadata.status;
    this.problem = metadata.problem;
    this.correlationId = metadata.correlationId;
  }
}

export type ApiRequestOptions<Result> = Omit<RequestInit, 'body' | 'credentials' | 'redirect'> & {
  json?: JsonValue;
  parse: (value: JsonValue) => Result;
};

function parseProblem(text: string): ProblemDetails | undefined {
  try {
    const value: JsonValue = JSON.parse(text);
    if (!value || typeof value !== 'object' || Array.isArray(value)) return;
    return {
      type: typeof value.type === 'string' ? value.type : undefined,
      title: typeof value.title === 'string' ? value.title : undefined,
      status: typeof value.status === 'number' ? value.status : undefined,
      detail: typeof value.detail === 'string' ? value.detail : undefined,
      instance: typeof value.instance === 'string' ? value.instance : undefined,
      traceId: typeof value.traceId === 'string' ? value.traceId : undefined,
      correlationId: typeof value.correlationId === 'string' ? value.correlationId : undefined,
    };
  } catch {
    return;
  }
}

function isCancellation(
  error: Error | object | string | number | boolean | null | undefined,
  signal?: AbortSignal | null,
) {
  return signal?.aborted || (error instanceof Error && error.name === 'AbortError');
}

export function createApiClient({
  baseUrl = environment.apiBaseUrl,
  fetch: fetcher = globalThis.fetch,
}: { baseUrl?: string; fetch?: typeof fetch } = {}) {
  let base: URL;
  try {
    base = new URL(baseUrl);
    if (
      !['http:', 'https:'].includes(base.protocol) ||
      base.username ||
      base.password ||
      base.search ||
      base.hash
    ) {
      throw new Error();
    }
  } catch {
    throw new ApiError(
      'configuration',
      'The API base URL must be an HTTP or HTTPS address without credentials, a query or a fragment.',
    );
  }

  return {
    async request<Result>(
      requestPath: string,
      options: ApiRequestOptions<Result>,
    ): Promise<Result | undefined> {
      let url: URL;
      try {
        url = new URL(requestPath, base);
        if (
          !requestPath.startsWith('/') ||
          requestPath.startsWith('//') ||
          url.origin !== base.origin ||
          url.hash
        ) {
          throw new Error();
        }
      } catch {
        throw new ApiError(
          'configuration',
          'The API request must use a root-relative path on the configured origin, without a fragment.',
        );
      }

      const { parse, json, ...init } = options;
      const headers = new Headers(init.headers);
      if (!headers.has('Accept')) headers.set('Accept', 'application/json');
      let body: string | undefined;
      if (json !== undefined) {
        try {
          body = JSON.stringify(json);
        } catch {
          throw new ApiError('configuration', 'The API request body must be JSON serialisable.');
        }
        headers.set('Content-Type', 'application/json');
      }

      let response: Response;
      let text: string;
      try {
        response = await fetcher(url, {
          ...init,
          headers,
          body,
          credentials: 'omit',
          redirect: 'error',
        });
        text = await response.text();
      } catch (error) {
        if (init.signal?.aborted || (error instanceof Error && isCancellation(error, init.signal)))
          throw error;
        throw new ApiError(
          'network',
          'The API could not be reached or its response was interrupted.',
        );
      }

      const mediaType = response.headers.get('Content-Type')?.split(';')[0].trim().toLowerCase();
      const isJson = mediaType === 'application/json' || mediaType?.endsWith('+json');
      const correlationHeader = response.headers.get('X-Correlation-ID');
      const correlationId =
        correlationHeader && /^[A-Za-z0-9._-]{1,128}$/.test(correlationHeader)
          ? correlationHeader
          : undefined;
      const metadata = { status: response.status, correlationId };

      if (!response.ok) {
        throw new ApiError('http', `The API request failed with status ${response.status}.`, {
          ...metadata,
          problem: isJson ? parseProblem(text) : undefined,
        });
      }
      if (response.status === 204 || response.status === 205) return;
      if (!isJson)
        throw new ApiError('response', 'The API returned an unexpected content type.', metadata);

      try {
        const value: JsonValue = JSON.parse(text);
        return parse(value);
      } catch {
        throw new ApiError(
          'response',
          'The API response did not match the expected JSON format.',
          metadata,
        );
      }
    },
  };
}
