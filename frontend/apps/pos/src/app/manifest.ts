import { DEFAULT_BRAND } from '@mawi/ui/brand';
import type { MetadataRoute } from 'next';

/** PWA instalável: PDV, app do garçom, KDS, técnico e entregador (docs/50 §2). */
export default function manifest(): MetadataRoute.Manifest {
  return {
    name: 'PDV',
    short_name: 'PDV',
    description: 'Frente de caixa e apps de operação',
    start_url: '/',
    display: 'standalone',
    orientation: 'any',
    background_color: 'white',
    theme_color: DEFAULT_BRAND.primary,
    icons: [{ src: '/icon.svg', sizes: 'any', type: 'image/svg+xml', purpose: 'any' }],
  };
}
