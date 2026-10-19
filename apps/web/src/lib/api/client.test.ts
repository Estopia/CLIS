import assert from 'node:assert/strict';
import test from 'node:test';
import { ApiError, createApiClient, type JsonValue } from './client.ts';

const parse = (value: JsonValue) => value;

test('construction is inert; explicit requests decode JSON and forward request options', async () => {
  let calls = 0;
  const signal = new AbortController().signal;
  const fetcher: typeof fetch = async (input, init) => {
    calls += 1;
    assert.equal(String(input), 'http://localhost:5000/api/v1/system/info');
    assert.equal(init?.signal, signal);
    assert.equal(init?.method, 'POST');
    assert.equal(init?.credentials, 'omit');
    assert.equal(init?.redirect, 'error');
    assert.equal(new Headers(init?.headers).get('Accept'), 'application/json');
    assert.equal(new Headers(init?.headers).get('Content-Type'), 'application/json');
    assert.equal(init?.body, '{"mode":"development"}');
    return Response.json({ status: 'ok' });
  };
  const client = createApiClient({ baseUrl: 'http://localhost:5000/', fetch: fetcher });
  assert.equal(calls, 0);
  assert.deepEqual(
    await client.request('/api/v1/system/info', {
      method: 'POST',
      signal,
      json: { mode: 'development' },
      parse,
    }),
    { status: 'ok' },
  );
  assert.equal(calls, 1);
});

test('empty 204 responses do not require a JSON body', async () => {
  const client = createApiClient({ fetch: async () => new Response(null, { status: 204 }) });
  assert.equal(await client.request('/health', { parse }), undefined);
});

test('Problem Details retain typed metadata without placing body content in the error message', async () => {
  const client = createApiClient({
    fetch: async () =>
      Response.json(
        {
          type: 'about:blank',
          title: 'Unavailable',
          status: 503,
          detail: 'Synthetic response detail',
          instance: '/synthetic',
          traceId: 'trace-1',
          correlationId: 'body-id',
        },
        {
          status: 503,
          headers: { 'Content-Type': 'application/problem+json', 'X-Correlation-ID': 'header-id' },
        },
      ),
  });
  await assert.rejects(client.request('/health', { parse }), (error: Error) => {
    assert.ok(error instanceof ApiError);
    assert.equal(error.kind, 'http');
    assert.equal(error.status, 503);
    assert.equal(error.problem?.detail, 'Synthetic response detail');
    assert.equal(error.problem?.traceId, 'trace-1');
    assert.equal(error.correlationId, 'header-id');
    assert.doesNotMatch(error.message, /Synthetic|Unavailable/);
    return true;
  });
});

test('invalid or non-JSON error bodies preserve HTTP status without leaking payloads', async () => {
  for (const body of [
    'synthetic private text',
    '{broken',
    '{"title":7,"status":"invalid"}',
    '[]',
  ]) {
    const client = createApiClient({
      fetch: async () =>
        new Response(body, {
          status: 502,
          headers: { 'Content-Type': 'application/problem+json' },
        }),
    });
    await assert.rejects(client.request('/health', { parse }), (error: Error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.kind, 'http');
      assert.equal(error.status, 502);
      assert.doesNotMatch(error.message, /private|broken|invalid/);
      return true;
    });
  }
});

test('malformed JSON and unexpected success content types are response errors', async () => {
  for (const response of [
    new Response('{broken', { headers: { 'Content-Type': 'application/json' } }),
    new Response('<html>synthetic</html>', { headers: { 'Content-Type': 'text/html' } }),
    new Response('', { headers: { 'Content-Type': 'application/json' } }),
  ]) {
    const client = createApiClient({ fetch: async () => response });
    await assert.rejects(client.request('/health', { parse }), (error: Error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.kind, 'response');
      assert.equal(error.status, 200);
      return true;
    });
  }
});

test('caller decoders validate the JSON contract at the boundary', async () => {
  const client = createApiClient({ fetch: async () => Response.json({ status: 7 }) });
  await assert.rejects(
    client.request('/health', {
      parse(value) {
        if (
          !value ||
          typeof value !== 'object' ||
          Array.isArray(value) ||
          typeof value.status !== 'string'
        ) {
          throw new TypeError('Synthetic internal validation detail');
        }
        return { status: value.status };
      },
    }),
    (error: Error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.kind, 'response');
      assert.doesNotMatch(error.message, /Synthetic/);
      return true;
    },
  );
});

test('network errors have a safe message', async () => {
  const client = createApiClient({
    fetch: async () => {
      throw new TypeError('Synthetic transport detail');
    },
  });
  await assert.rejects(client.request('/health', { parse }), (error: Error) => {
    assert.ok(error instanceof ApiError);
    assert.equal(error.kind, 'network');
    assert.doesNotMatch(error.message, /Synthetic/);
    return true;
  });
});

test('AbortSignal cancellation remains distinguishable from a network error', async () => {
  const controller = new AbortController();
  controller.abort();
  const client = createApiClient({
    fetch: async (_, init) => {
      init?.signal?.throwIfAborted();
      return Response.json({ status: 'ok' });
    },
  });
  await assert.rejects(client.request('/health', { parse, signal: controller.signal }), {
    name: 'AbortError',
  });
});

test('response-body cancellation is not converted into an HTTP error', async () => {
  const response = new Response(
    new ReadableStream({
      start(controller) {
        controller.error(new DOMException('Cancelled', 'AbortError'));
      },
    }),
    { headers: { 'Content-Type': 'application/json' } },
  );
  const client = createApiClient({ fetch: async () => response });
  await assert.rejects(client.request('/health', { parse }), { name: 'AbortError' });
});

test('configuration rejects credentials, non-HTTP URLs, queries and fragments', () => {
  for (const baseUrl of [
    '/relative',
    'file:///tmp/example',
    'https://name:password@example.invalid',
    'https://example.invalid/?key=x',
    'https://example.invalid/#x',
  ]) {
    assert.throws(
      () => createApiClient({ baseUrl }),
      (error: Error) => {
        assert.ok(error instanceof ApiError);
        assert.equal(error.kind, 'configuration');
        return true;
      },
    );
  }
});

test('request paths cannot escape the configured origin', async () => {
  let calls = 0;
  const client = createApiClient({
    fetch: async () => {
      calls += 1;
      return Response.json({});
    },
  });
  for (const requestPath of [
    'https://example.invalid',
    '//example.invalid',
    '/\\example.invalid',
    '/health#fragment',
  ]) {
    await assert.rejects(client.request(requestPath, { parse }), (error: Error) => {
      assert.ok(error instanceof ApiError);
      assert.equal(error.kind, 'configuration');
      return true;
    });
  }
  assert.equal(calls, 0);
});
