import { NextResponse, type NextRequest } from 'next/server';
import { cookies } from 'next/headers';
import { CONSOLE_COOKIE } from '../../../../lib/session-cookie';

const apiBaseUrl = (): string => process.env.MAWI_API_URL ?? 'http://localhost:5080';
const secure = (): boolean => process.env.NODE_ENV === 'production';

export async function GET() {
  const token = (await cookies()).get(CONSOLE_COOKIE)?.value;
  return NextResponse.json({ authenticated: Boolean(token) });
}

export async function POST(request: NextRequest) {
  const body = (await request.json().catch(() => ({}))) as { token?: string; login?: string; password?: string; mfaCode?: string };
  let token = body.token?.trim();

  if (!token && body.login && body.password) {
    const response = await fetch(`${apiBaseUrl()}/api/v1/auth/login`, {
      method: 'POST',
      headers: { 'content-type': 'application/json', accept: 'application/json' },
      body: JSON.stringify({ login: body.login, password: body.password, mfaCode: body.mfaCode }),
      cache: 'no-store',
    });
    if (!response.ok) {
      return new NextResponse(await response.text(), { status: response.status, headers: { 'content-type': 'application/problem+json' } });
    }
    const session = (await response.json()) as { accessToken?: string };
    token = session.accessToken;
  }

  if (!token) {
    return NextResponse.json({ title: 'Informe um token de administrador da plataforma (scope=platform) ou credenciais válidas.' }, { status: 400 });
  }

  (await cookies()).set(CONSOLE_COOKIE, token, {
    httpOnly: true,
    secure: secure(),
    sameSite: 'lax',
    path: '/',
    maxAge: 60 * 60 * 8,
  });

  return NextResponse.json({ authenticated: true });
}

export async function DELETE() {
  (await cookies()).delete(CONSOLE_COOKIE);
  return NextResponse.json({ authenticated: false });
}
