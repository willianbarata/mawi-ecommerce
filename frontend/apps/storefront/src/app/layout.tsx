import { AppRouterCacheProvider } from '@mui/material-nextjs/v15-appRouter';
import type { Metadata, Viewport } from 'next';
import type { ReactNode } from 'react';
import { StoreProviders } from './StoreProviders';

export const metadata: Metadata = { title: 'Loja' };
export const viewport: Viewport = { width: 'device-width', initialScale: 1, viewportFit: 'cover' };

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="pt-BR">
      <body>
        <AppRouterCacheProvider options={{ key: 'mui' }}>
          <StoreProviders>{children}</StoreProviders>
        </AppRouterCacheProvider>
      </body>
    </html>
  );
}
