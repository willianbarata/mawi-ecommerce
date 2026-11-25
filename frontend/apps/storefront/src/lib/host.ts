/**
 * Resolução do tenant pelo host (docs/10 §6.2 e docs/50 §2):
 * - pizzariadojoao.orbe.app → loja "pizzariadojoao" (subdomínio da plataforma)
 * - www.pizzariadojoao.com.br → domínio próprio (resolvido pela API em platform.tenant_domains)
 * Hosts reservados da plataforma não são lojas.
 */
export const PLATFORM_DOMAIN = process.env.NEXT_PUBLIC_PLATFORM_DOMAIN ?? 'orbe.app';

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
