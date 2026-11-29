import { NextResponse, type NextRequest } from 'next/server';
import { callApi, publicSession, storeSession, type ApiSession } from '@/lib/session';

/** Login do operador: repassa à API e guarda os tokens em cookies HttpOnly. */
export async function POST(request: NextRequest) {
  const response = await callApi('/api/v1/auth/login', {
    method: 'POST',
    body: await request.text(),
    headers: { 'user-agent': request.headers.get('user-agent') ?? 'pos' },
  });
  if (!response.ok) {
    return new NextResponse(await response.text(), { status: response.status, headers: { 'content-type': 'application/problem+json' } });
  }

  const session = (await response.json()) as ApiSession;
  await storeSession(session);
  return NextResponse.json(publicSession(session));
}
