import { NextResponse } from 'next/server';
import { callApi, clearSession, getRefreshToken } from '@/lib/session';

export async function POST() {
  const refreshToken = await getRefreshToken();
  if (refreshToken) {
    await callApi('/api/v1/auth/logout', { method: 'POST', body: JSON.stringify({ refreshToken }) }).catch(() => undefined);
  }

  await clearSession();
  return NextResponse.json({ ok: true });
}
