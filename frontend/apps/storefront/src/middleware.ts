import { NextResponse, type NextRequest } from 'next/server';
import { parseStoreHost } from './lib/host';

/**
 * Reescreve qualquer rota pública para /s/<host>/..., isolando cache e páginas por loja.
 * O tenant real é resolvido pela API a partir do host (nunca por parâmetro do cliente).
 */
export function middleware(request: NextRequest) {
  const store = parseStoreHost(request.headers.get('host') ?? '');
  const url = request.nextUrl.clone();

  if (store.kind === 'platform') {
    url.pathname = '/loja-nao-encontrada';
    return NextResponse.rewrite(url);
  }

  url.pathname = `/s/${encodeURIComponent(store.host)}${request.nextUrl.pathname}`;
  return NextResponse.rewrite(url);
}

export const config = {
  // Arquivos estáticos (com extensão, ex.: /demo/banner.svg) passam direto.
  matcher: ['/((?!_next/|api/|loja-nao-encontrada|.*\\..*).*)'],
};
