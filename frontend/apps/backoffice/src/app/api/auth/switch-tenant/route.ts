import { NextResponse, type NextRequest } from 'next/server';
import { callApi, getAccessToken, publicSession, refreshSession, storeSession, type ApiSession } from '@/lib/session';

/** Troca a empresa ativa: emite uma nova sessão para o tenant escolhido. */
export async function POST(request: NextRequest) {
  const body = await request.text();
  const send = (token?: string) => callApi('/api/v1/auth/switch-tenant', { method: 'POST', body, token });

  let response = await send(await getAccessToken());
  if (response.status === 401) {
    const renewed = await refreshSession();
    if (renewed) response = await send(renewed);
  }

  if (!response.ok) {
    return new NextResponse(await response.text(), { status: response.status, headers: { 'content-type': 'application/problem+json' } });
  }

  const session = (await response.json()) as ApiSession;
  await storeSession(session);
  return NextResponse.json(publicSession(session));
}
