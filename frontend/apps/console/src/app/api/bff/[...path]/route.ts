import { NextResponse, type NextRequest } from 'next/server';
import { cookies } from 'next/headers';
import { CONSOLE_COOKIE } from '../../../../lib/session-cookie';

/**
 * Proxy BFF do Console: /api/bff/api/v1/... → API .NET com Authorization: Bearer <cookie HttpOnly ou Header>.
 */
const FORWARDED_REQUEST_HEADERS = ['content-type', 'accept', 'idempotency-key', 'if-match'];
const FORWARDED_RESPONSE_HEADERS = ['content-type', 'location', 'etag', 'idempotent-replayed', 'retry-after'];

const apiBaseUrl = (): string => process.env.MAWI_API_URL ?? 'http://localhost:5080';

async function proxy(request: NextRequest, { params }: { params: Promise<{ path: string[] }> }) {
  const { path } = await params;
  if (path[0] !== 'api') {
    return NextResponse.json({ title: 'Rota não permitida.' }, { status: 404 });
  }

  const target = new URL(`${apiBaseUrl()}/${path.map(encodeURIComponent).join('/')}`);
  target.search = request.nextUrl.search;

  const headers = new Headers();
  for (const name of FORWARDED_REQUEST_HEADERS) {
    const value = request.headers.get(name);
    if (value) headers.set(name, value);
  }

  const authHeader = request.headers.get('authorization');
  const cookieToken = (await cookies()).get(CONSOLE_COOKIE)?.value;
  if (authHeader) {
    headers.set('authorization', authHeader);
  } else if (cookieToken) {
    headers.set('authorization', `Bearer ${cookieToken}`);
  }

  const hasBody = !['GET', 'HEAD'].includes(request.method);
  const body = hasBody ? await request.arrayBuffer() : undefined;
  const upstream = await fetch(target, { method: request.method, headers, body, cache: 'no-store', redirect: 'manual' });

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
