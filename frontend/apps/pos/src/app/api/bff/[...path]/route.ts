import { NextResponse, type NextRequest } from 'next/server';
import { apiBaseUrl, getAccessToken, getDeviceKey, refreshSession } from '@/lib/session';

/**
 * Proxy BFF do PDV: /api/bff/api/v1/... → API com o Bearer do operador e a chave do aparelho (cookies HttpOnly).
 * Repassa só cabeçalhos permitidos.
 */
const FORWARDED_REQUEST_HEADERS = ['content-type', 'accept', 'idempotency-key', 'if-match', 'x-establishment-id'];
const FORWARDED_RESPONSE_HEADERS = ['content-type', 'location', 'etag', 'idempotent-replayed', 'retry-after'];

async function proxy(request: NextRequest, { params }: { params: Promise<{ path: string[] }> }) {
  const { path } = await params;
  if (path[0] !== 'api') return NextResponse.json({ title: 'Rota não permitida.' }, { status: 404 });

  const target = new URL(`${apiBaseUrl()}/${path.map(encodeURIComponent).join('/')}`);
  target.search = request.nextUrl.search;

  const headers = new Headers();
  for (const name of FORWARDED_REQUEST_HEADERS) {
    const value = request.headers.get(name);
    if (value) headers.set(name, value);
  }
  const device = await getDeviceKey();
  if (device) headers.set('x-pos-device', device);

  const body = ['GET', 'HEAD'].includes(request.method) ? undefined : await request.arrayBuffer();
  const send = (token?: string) => {
    if (token) headers.set('authorization', `Bearer ${token}`);
    return fetch(target, { method: request.method, headers, body, cache: 'no-store', redirect: 'manual' });
  };

  let upstream = await send(await getAccessToken());
  if (upstream.status === 401) {
    const renewed = await refreshSession();
    if (renewed) upstream = await send(renewed);
  }

  const responseHeaders = new Headers();
  for (const name of FORWARDED_RESPONSE_HEADERS) {
    const value = upstream.headers.get(name);
    if (value) responseHeaders.set(name, value);
  }
  return new NextResponse(upstream.status === 204 ? null : upstream.body, { status: upstream.status, headers: responseHeaders });
}

export const GET = proxy;
export const POST = proxy;
export const PUT = proxy;
export const PATCH = proxy;
export const DELETE = proxy;
