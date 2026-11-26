import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, configureApiClient, isBinary, orbeFetch } from './http';

afterEach(() => vi.unstubAllGlobals());

function stubFetch(status: number, body: unknown) {
  const fn = vi.fn(async (_url: string, _init: RequestInit) => new Response(body === undefined ? null : JSON.stringify(body), { status }));
  vi.stubGlobal('fetch', fn);
  return fn;
}

describe('orbeFetch', () => {
  it('devolve PDF como Blob (etiquetas, recibos)', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(new Uint8Array([37, 80, 68, 70]), { status: 200, headers: { 'Content-Type': 'application/pdf' } })));
    configureApiClient({ baseUrl: '' });

    const result = await orbeFetch<{ data: Blob; status: number }>('/api/v1/catalog/labels', { method: 'POST', body: '{}' });

    expect(result.data).toBeInstanceOf(Blob);
    expect(await result.data.text()).toBe('%PDF');
    expect(isBinary('application/json; charset=utf-8')).toBe(false);
    expect(isBinary('image/webp')).toBe(true);
  });

  it('envia token, unidade e Idempotency-Key em POST', async () => {
    const fetchMock = stubFetch(201, '0193a000-0000-7000-8000-000000000001');
    configureApiClient({ baseUrl: 'http://api', getAccessToken: () => 'abc', getEstablishmentId: () => 'est-1' });

    const result = await orbeFetch<{ data: string; status: number }>('/api/v1/template/items', { method: 'POST', body: '{}' });

    expect(result.status).toBe(201);
    const [url, init] = fetchMock.mock.calls[0]!;
    expect(url).toBe('http://api/api/v1/template/items');
    const headers = new Headers(init.headers);
    expect(headers.get('Authorization')).toBe('Bearer abc');
    expect(headers.get('X-Establishment-Id')).toBe('est-1');
    expect(headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/);
  });

  it('converte ProblemDetails em ApiError com código e erros por campo', async () => {
    stubFetch(400, { title: 'Um ou mais campos são inválidos.', code: 'validation.failed', errors: { name: ['Informe o nome.'] } });
    configureApiClient({ baseUrl: '' });

    const error = await orbeFetch('/x').catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).code).toBe('validation.failed');
    expect((error as ApiError).fieldErrors).toEqual({ name: 'Informe o nome.' });
  });

  it('avisa quando a sessão expira (401)', async () => {
    stubFetch(401, { title: 'Não autenticado' });
    const onUnauthorized = vi.fn();
    configureApiClient({ baseUrl: '', onUnauthorized });

    await expect(orbeFetch('/x')).rejects.toBeInstanceOf(ApiError);
    expect(onUnauthorized).toHaveBeenCalledOnce();
  });
});
