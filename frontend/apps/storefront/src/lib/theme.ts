import type { StorefrontThemeDto } from '@orbe/api-client';
import { DEFAULT_BRAND, type TenantBrand } from '@orbe/ui';

const FONTS = ['Inter', 'Poppins', 'Nunito', 'Montserrat', 'Roboto'] as const;

/** Converte o tema salvo no backoffice para a marca do design system (fontes curadas, raio 0/8/16). */
export function brandFromTheme(theme: StorefrontThemeDto | null | undefined): TenantBrand {
  if (!theme) return DEFAULT_BRAND;
  const px = Number.parseInt(theme.borderRadius, 10);
  const radius: TenantBrand['radius'] = Number.isNaN(px) ? 8 : px <= 2 ? 0 : px >= 12 ? 16 : 8;
  const fontFamily = FONTS.find((f) => theme.fontFamily.toLowerCase().includes(f.toLowerCase())) ?? 'Inter';
  return { primary: theme.primaryColor, secondary: theme.secondaryColor, fontFamily, radius };
}

export interface MenuLink {
  label: string;
  url: string;
}

/** Itens do menu chegam como JSON livre; só aceita links relativos ou https. */
export function parseMenu(json: string | null | undefined): MenuLink[] {
  try {
    const raw: unknown = JSON.parse(json ?? '[]');
    if (!Array.isArray(raw)) return [];
    return raw
      .filter((i): i is MenuLink => typeof i?.label === 'string' && typeof i?.url === 'string')
      .filter((i) => i.url.startsWith('/') || i.url.startsWith('https://'));
  } catch {
    return [];
  }
}

export function parseSettings(json: string | null | undefined): Record<string, unknown> {
  try {
    const raw: unknown = JSON.parse(json ?? '{}');
    return raw && typeof raw === 'object' && !Array.isArray(raw) ? (raw as Record<string, unknown>) : {};
  } catch {
    return {};
  }
}

export function whatsappLink(number: string, text?: string): string {
  const digits = number.replace(/\D/g, '');
  return `https://wa.me/${digits}${text ? `?text=${encodeURIComponent(text)}` : ''}`;
}
