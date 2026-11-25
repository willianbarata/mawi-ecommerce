import { NextResponse, type NextRequest } from 'next/server';
import { callApi, publicSession, storeSession, type ApiSession } from '@/lib/session';

/**
 * Cadastro público (onboarding passo 1–2): cria a conta e já entra.
 * Corpo: o mesmo de POST /api/v1/public/platform/signup.
 */
export async function POST(request: NextRequest) {
  const payload = (await request.json()) as { email?: string; phone?: string; password: string };
  const created = await callApi('/api/v1/public/platform/signup', { method: 'POST', body: JSON.stringify(payload) });
  if (!created.ok) {
    return new NextResponse(await created.text(), { status: created.status, headers: { 'content-type': 'application/problem+json' } });
  }

  const signup = (await created.json()) as { tenantId: string; slug: string; trialEndsAt: string };
  const login = await callApi('/api/v1/auth/login', {
    method: 'POST',
    body: JSON.stringify({ login: payload.email || payload.phone, password: payload.password, tenantId: signup.tenantId }),
  });
  if (!login.ok) {
    return NextResponse.json({ ...signup, loggedIn: false }, { status: 201 });
  }

  const session = (await login.json()) as ApiSession;
  await storeSession(session);
  return NextResponse.json({ ...signup, loggedIn: true, session: publicSession(session) }, { status: 201 });
}
