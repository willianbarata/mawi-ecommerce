import 'server-only';
import { createSingleFlight } from '@mawi/utils';
import { cookies } from 'next/headers';

/**
 * Sessão do PDV pelo BFF (docs/50 §2): tokens do operador e a chave do aparelho pareado ficam em cookies HttpOnly.
 * O JavaScript do navegador nunca lê nenhum dos dois; toda chamada passa por /api/bff/*.
 */
export const SESSION_COOKIE = 'mawi_pos_session';
export const REFRESH_COOKIE = 'mawi_pos_refresh';
export const DEVICE_COOKIE = 'mawi_pos_device';
const REFRESH_MAX_AGE = 60 * 60 * 24 * 30;
const DEVICE_MAX_AGE = 60 * 60 * 24 * 365 * 5;

export const apiBaseUrl = (): string => process.env.MAWI_API_URL ?? 'http://localhost:5080';

export interface ApiSession {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  userId: string;
  userName: string;
  tenantId: string;
}

export const publicSession = (s: ApiSession) => ({ userId: s.userId, userName: s.userName, tenantId: s.tenantId });

const secure = () => process.env.NODE_ENV === 'production';

export async function getAccessToken(): Promise<string | undefined> {
  return (await cookies()).get(SESSION_COOKIE)?.value;
}

export async function getDeviceKey(): Promise<string | undefined> {
  return (await cookies()).get(DEVICE_COOKIE)?.value;
}

export async function storeSession(session: ApiSession): Promise<void> {
  const jar = await cookies();
  const accessMaxAge = Math.max(60, Math.floor((new Date(session.accessTokenExpiresAt).getTime() - Date.now()) / 1000));
  jar.set(SESSION_COOKIE, session.accessToken, { httpOnly: true, secure: secure(), sameSite: 'lax', path: '/', maxAge: accessMaxAge });
  jar.set(REFRESH_COOKIE, session.refreshToken, { httpOnly: true, secure: secure(), sameSite: 'strict', path: '/', maxAge: REFRESH_MAX_AGE });
}

export async function storeDeviceKey(key: string): Promise<void> {
  (await cookies()).set(DEVICE_COOKIE, key, { httpOnly: true, secure: secure(), sameSite: 'strict', path: '/', maxAge: DEVICE_MAX_AGE });
}

export async function clearDeviceKey(): Promise<void> {
  (await cookies()).delete(DEVICE_COOKIE);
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
  const refreshToken = (await cookies()).get(REFRESH_COOKIE)?.value;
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
