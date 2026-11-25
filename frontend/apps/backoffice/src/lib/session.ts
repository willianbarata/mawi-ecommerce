import 'server-only';
import { cookies } from 'next/headers';

/**
 * Sessão do BFF (docs/50 §2): o access token fica em cookie HttpOnly e o navegador nunca o lê.
 * Todas as chamadas do navegador passam por /api/bff/*, que injeta o Bearer para a API .NET.
 */
export const SESSION_COOKIE = 'orbe_session';

export const apiBaseUrl = (): string => process.env.ORBE_API_URL ?? 'http://localhost:5080';

export async function getAccessToken(): Promise<string | undefined> {
  return (await cookies()).get(SESSION_COOKIE)?.value;
}

export async function setSession(token: string, maxAgeSeconds: number): Promise<void> {
  (await cookies()).set(SESSION_COOKIE, token, {
    httpOnly: true,
    secure: process.env.NODE_ENV === 'production',
    sameSite: 'lax',
    path: '/',
    maxAge: maxAgeSeconds,
  });
}

export async function clearSession(): Promise<void> {
  (await cookies()).delete(SESSION_COOKIE);
}
