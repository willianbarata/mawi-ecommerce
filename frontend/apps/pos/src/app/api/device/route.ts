import { NextResponse, type NextRequest } from 'next/server';
import { clearDeviceKey, getAccessToken, getDeviceKey, storeDeviceKey } from '@/lib/session';

/** Chave do aparelho pareado (F7-FE-01): fica num cookie HttpOnly e o BFF a envia como X-Pos-Device. */
export async function POST(request: NextRequest) {
  const { deviceKey } = (await request.json()) as { deviceKey?: string };
  if (!deviceKey || deviceKey.length > 200) return NextResponse.json({ title: 'Chave inválida.' }, { status: 400 });
  await storeDeviceKey(deviceKey);
  return new NextResponse(null, { status: 204 });
}

/** Estado do aparelho para a tela inicial (sem expor a chave nem o token). */
export async function GET() {
  return NextResponse.json({ paired: Boolean(await getDeviceKey()), loggedIn: Boolean(await getAccessToken()) });
}

export async function DELETE() {
  await clearDeviceKey();
  return new NextResponse(null, { status: 204 });
}
