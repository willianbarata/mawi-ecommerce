/**
 * Resolução do tenant pelo host (docs/10 §6.2 e docs/50 §2):
 * - pizzariadojoao.mawi.app → loja "pizzariadojoao" (subdomínio da plataforma)
 * - www.pizzariadojoao.com.br → domínio próprio (resolvido pela API em platform.tenant_domains)
 * Hosts reservados da plataforma não são lojas.
 */
export const PLATFORM_DOMAIN = process.env.NEXT_PUBLIC_PLATFORM_DOMAIN ?? 'mawi.app';

const RESERVED = new Set(['app', 'api', 'admin', 'www', 'console', 'pdv', 'status', 'docs', 'mail', 'static', 'cdn']);

export type StoreHost =
  | { kind: 'subdomain'; slug: string; host: string }
  | { kind: 'custom-domain'; host: string }
  | { kind: 'platform'; host: string };

export function parseStoreHost(rawHost: string, platformDomain = PLATFORM_DOMAIN): StoreHost {
  const host = rawHost.toLowerCase().split(':')[0]!.replace(/\.$/, '');

  // Desenvolvimento: loja.localhost → subdomínio "loja".
  const local = /^([a-z0-9-]+)\.localhost$/.exec(host);
  if (local) return RESERVED.has(local[1]!) ? { kind: 'platform', host } : { kind: 'subdomain', slug: local[1]!, host };
  if (host === 'localhost' || host === '127.0.0.1') return { kind: 'platform', host };

  if (host === platformDomain) return { kind: 'platform', host };
  if (host.endsWith(`.${platformDomain}`)) {
    const slug = host.slice(0, -(platformDomain.length + 1));
    if (!/^[a-z0-9-]{3,40}$/.test(slug) || RESERVED.has(slug)) return { kind: 'platform', host };
    return { kind: 'subdomain', slug, host };
  }

  return { kind: 'custom-domain', host: host.replace(/^www\./, '') };
}

/**
 * Endereço absoluto de um caminho da loja (fotos para Open Graph e JSON-LD, que exigem URL completa).
 * Lojas em *.localhost (desenvolvimento) usam http; as demais, https.
 */
export function absoluteUrl(host: string, path: string | null | undefined): string | undefined {
  if (!path) return undefined;
  if (/^https?:\/\//.test(path)) return path;
  const scheme = /(^|\.)localhost(:\d+)?$/.test(host) ? 'http' : 'https';
  return `${scheme}://${host}${path.startsWith('/') ? '' : '/'}${path}`;
}

