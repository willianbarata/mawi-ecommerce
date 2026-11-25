import { AppRouterCacheProvider } from '@mui/material-nextjs/v15-appRouter';
import type { Metadata } from 'next';
import type { ReactNode } from 'react';
import { ConsoleProviders } from './ConsoleProviders';

export const metadata: Metadata = { title: 'Console da plataforma', robots: { index: false, follow: false } };

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="pt-BR">
      <body>
        <AppRouterCacheProvider options={{ key: 'mui' }}>
          <ConsoleProviders>{children}</ConsoleProviders>
        </AppRouterCacheProvider>
      </body>
    </html>
  );
}
