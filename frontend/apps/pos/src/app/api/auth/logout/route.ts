import { NextResponse } from 'next/server';
import { clearSession } from '@/lib/session';

/** Troca de operador: encerra só o login; o aparelho continua pareado. */
export async function POST() {
  await clearSession();
  return new NextResponse(null, { status: 204 });
}
