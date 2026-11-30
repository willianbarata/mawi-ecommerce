'use client';

import { configureApiClient } from '@orbe/api-client';
import { OrbeThemeProvider, type TenantBrand } from '@orbe/ui';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { readEstablishment } from '@/features/shell/palette';

// No navegador toda chamada passa pelo BFF (cookie HttpOnly); o token nunca fica acessível ao JS.
configureApiClient({
  baseUrl: '/api/bff',
  getEstablishmentId: readEstablishment,
  onUnauthorized: () => {
    if (typeof window !== 'undefined' && !window.location.pathname.startsWith('/login')) {
      window.location.href = '/login';
    }
  },
});

export function Providers({ brand, children }: { brand?: TenantBrand; children: ReactNode }) {
  const [queryClient] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: { staleTime: 30_000, retry: (count, error) => count < 2 && !(error instanceof Error && error.name === 'ApiError') },
        },
      }),
  );

  return (
    <QueryClientProvider client={queryClient}>
      <OrbeThemeProvider brand={brand}>{children}</OrbeThemeProvider>
    </QueryClientProvider>
  );
}
