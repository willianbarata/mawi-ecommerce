import 'server-only';
import { resolveTerminology, type BusinessProfileCode, type Terminology } from '@orbe/i18n';
import type { TenantBrand } from '@orbe/ui/brand';
import { cache } from 'react';
import { callApi, getAccessToken } from './session';

export interface TenantBranding {
  brand?: TenantBrand;
  terminology: Terminology;
  tenantName?: string;
  logoUrl?: string | null;
  tenantId?: string;
}

/** Empresa da sessão lida do próprio token (claim tenant_id); só para a interface, a API valida a assinatura. */
function tenantIdFromToken(token: string): string | undefined {
  try {
    const payload = JSON.parse(Buffer.from(token.split('.')[1] ?? '', 'base64url').toString('utf8')) as { tenant_id?: string };
    return payload.tenant_id;
  } catch {
    return undefined;
  }
}

/**
 * Marca e terminologia do tenant, lidas no servidor por requisição (cache do React):
 * o tema MUI e as mensagens do next-intl já chegam personalizados no primeiro HTML.
 */
export const getTenantBranding = cache(async (): Promise<TenantBranding> => {
  const token = await getAccessToken();
  if (!token) return { terminology: resolveTerminology(undefined) };

  try {
    const [settingsRes, tenantRes] = await Promise.all([
      callApi('/api/v1/org/settings', { token }),
      callApi('/api/v1/platform/tenant', { token }),
    ]);
    const settings = settingsRes.ok
      ? ((await settingsRes.json()) as { logoUrl?: string | null; primaryColor: string; secondaryColor: string; fontFamily: TenantBrand['fontFamily']; radius: 0 | 8 | 16; terminology: Partial<Terminology> })
      : undefined;
    const tenant = tenantRes.ok ? ((await tenantRes.json()) as { name: string; profileCode: BusinessProfileCode }) : undefined;

    return {
      brand: settings ? { primary: settings.primaryColor, secondary: settings.secondaryColor, fontFamily: settings.fontFamily, radius: settings.radius } : undefined,
      terminology: resolveTerminology(tenant?.profileCode, settings?.terminology ?? {}),
      tenantName: tenant?.name,
      logoUrl: settings?.logoUrl,
      tenantId: tenantIdFromToken(token),
    };
  } catch {
    return { terminology: resolveTerminology(undefined) };
  }
});
