import { AppRouterCacheProvider } from '@mui/material-nextjs/v15-appRouter';
import { DEFAULT_BRAND } from '@orbe/ui/brand';
import type { Metadata, Viewport } from 'next';
import type { ReactNode } from 'react';
import { PosProviders } from './PosProviders';

export const metadata: Metadata = { title: 'PDV', applicationName: 'PDV' };
export const viewport: Viewport = { width: 'device-width', initialScale: 1, viewportFit: 'cover', themeColor: DEFAULT_BRAND.primary };

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="pt-BR">
      <body>
        <AppRouterCacheProvider options={{ key: 'mui' }}>
          <PosProviders>{children}</PosProviders>
        </AppRouterCacheProvider>
      </body>
    </html>
  );
}
