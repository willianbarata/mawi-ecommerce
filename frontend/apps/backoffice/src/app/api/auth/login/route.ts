import { NextResponse, type NextRequest } from 'next/server';
import { callApi, publicSession, storeSession, type ApiSession } from '@/lib/session';

/** Login real: repassa à API e guarda os tokens em cookies HttpOnly. */
export async function POST(request: NextRequest) {
  const body = await request.text();
  const response = await callApi('/api/v1/auth/login', {
    method: 'POST',
    body,
    headers: { 'user-agent': request.headers.get('user-agent') ?? 'backoffice' },
  });

  if (!response.ok) {
    return new NextResponse(await response.text(), { status: response.status, headers: { 'content-type': 'application/problem+json' } });
  }

  const session = (await response.json()) as ApiSession;
  await storeSession(session);
  return NextResponse.json(publicSession(session));
}
