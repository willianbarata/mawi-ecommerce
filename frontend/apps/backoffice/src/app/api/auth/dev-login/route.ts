import { SignJWT } from 'jose';
import { NextResponse, type NextRequest } from 'next/server';
import { setSession } from '@/lib/session';

/**
 * LOGIN DE DESENVOLVEDOR — somente em desenvolvimento, até o módulo Identity (F1) emitir tokens reais.
 * Gera um JWT de proprietário ("*") para o tenant informado, assinado com DEV_JWT_SIGNING_KEY.
 * Em produção esta rota responde 404.
 */
export async function POST(request: NextRequest) {
  const key = process.env.DEV_JWT_SIGNING_KEY;
  if (process.env.NODE_ENV === 'production' || !key) {
    return NextResponse.json({ title: 'Não encontrado.' }, { status: 404 });
  }

  const body = (await request.json().catch(() => ({}))) as { tenantId?: string };
  const tenantId = body.tenantId?.trim();
  if (!tenantId || !/^[0-9a-f-]{36}$/i.test(tenantId)) {
    return NextResponse.json({ title: 'Informe um tenant (UUID) válido.', errors: { tenantId: ['UUID inválido.'] } }, { status: 400 });
  }

  const expiresIn = 60 * 60 * 8;
  const token = await new SignJWT({ tenant_id: tenantId, perm: ['*'] })
    .setProtectedHeader({ alg: 'HS256' })
    .setSubject(crypto.randomUUID())
    .setIssuer('orbe')
    .setAudience('orbe-api')
    .setIssuedAt()
    .setExpirationTime(`${expiresIn}s`)
    .sign(new TextEncoder().encode(key));

  await setSession(token, expiresIn);
  return NextResponse.json({ ok: true });
}
