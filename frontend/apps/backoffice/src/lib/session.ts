import 'server-only';
import { createSingleFlight } from '@orbe/utils';
import { cookies } from 'next/headers';

/**
 * Sessão do BFF (docs/50 §2): access e refresh tokens ficam em cookies HttpOnly — o JavaScript do
 * navegador nunca lê os tokens. Toda chamada do navegador passa por /api/bff/*, que injeta o Bearer
 * e renova a sessão automaticamente quando o access token expira.
 */
export const SESSION_COOKIE = 'orbe_session';
export const REFRESH_COOKIE = 'orbe_refresh';
const REFRESH_MAX_AGE = 60 * 60 * 24 * 30;

export const apiBaseUrl = (): string => process.env.ORBE_API_URL ?? 'http://localhost:5080';

export interface ApiSession {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  userId: string;
  userName: string;
  tenantId: string;
  tenants: { tenantId: string; name?: string | null }[];
}

/** O que o navegador pode ver da sessão (sem tokens). */
export const publicSession = (s: ApiSession) => ({ userId: s.userId, userName: s.userName, tenantId: s.tenantId, tenants: s.tenants });

export async function getAccessToken(): Promise<string | undefined> {
  return (await cookies()).get(SESSION_COOKIE)?.value;
}

export async function getRefreshToken(): Promise<string | undefined> {
  return (await cookies()).get(REFRESH_COOKIE)?.value;
}

const secure = () => process.env.NODE_ENV === 'production';

export async function storeSession(session: ApiSession): Promise<void> {
  const jar = await cookies();
  const accessMaxAge = Math.max(60, Math.floor((new Date(session.accessTokenExpiresAt).getTime() - Date.now()) / 1000));
  jar.set(SESSION_COOKIE, session.accessToken, { httpOnly: true, secure: secure(), sameSite: 'lax', path: '/', maxAge: accessMaxAge });
  jar.set(REFRESH_COOKIE, session.refreshToken, { httpOnly: true, secure: secure(), sameSite: 'strict', path: '/', maxAge: REFRESH_MAX_AGE });
}

/** Mantido para o login de desenvolvimento (token sem refresh). */
export async function setSession(token: string, maxAgeSeconds: number): Promise<void> {
  (await cookies()).set(SESSION_COOKIE, token, { httpOnly: true, secure: secure(), sameSite: 'lax', path: '/', maxAge: maxAgeSeconds });
}

export async function clearSession(): Promise<void> {
  const jar = await cookies();
  jar.delete(SESSION_COOKIE);
  jar.delete(REFRESH_COOKIE);
}

/** Chama a API (servidor → servidor). */
export async function callApi(path: string, init: RequestInit & { token?: string } = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  headers.set('accept', 'application/json');
  if (init.body && !headers.has('content-type')) headers.set('content-type', 'application/json');
  if (init.token) headers.set('authorization', `Bearer ${init.token}`);
  return fetch(`${apiBaseUrl()}${path}`, { ...init, headers, cache: 'no-store' });
}

/**
 * Uma renovação por refresh token: as chamadas que recebem 401 juntas (e as que chegam até 30 s depois ainda com o
 * cookie antigo) compartilham a mesma sessão nova. O refresh token é de uso único; sem isto, as renovações
 * concorrentes falhavam e derrubavam a sessão.
 */
const renewals = createSingleFlight<ApiSession | undefined>(30_000);

/** Renova a sessão com o refresh token; retorna o novo access token ou undefined (sessão encerrada). */
export async function refreshSession(): Promise<string | undefined> {
  const refreshToken = await getRefreshToken();
  if (!refreshToken) return undefined;
  const session = await renewals(refreshToken, async () => {
    const response = await callApi('/api/v1/auth/refresh', { method: 'POST', body: JSON.stringify({ refreshToken }) });
    return response.ok ? ((await response.json()) as ApiSession) : undefined;
  });
  if (!session) {
    await clearSession();
    return undefined;
  }

  await storeSession(session);
  return session.accessToken;
}
