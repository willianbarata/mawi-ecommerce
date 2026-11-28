import { AppRouterCacheProvider } from '@mui/material-nextjs/v15-appRouter';
import type { Viewport } from 'next';
import type { ReactNode } from 'react';

// O tema de cada loja é aplicado em s/[host]/layout (vem da API pública pelo host).
export const viewport: Viewport = { width: 'device-width', initialScale: 1, viewportFit: 'cover' };

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="pt-BR">
      <body>
        <AppRouterCacheProvider options={{ key: 'mui' }}>{children}</AppRouterCacheProvider>
      </body>
    </html>
  );
}
