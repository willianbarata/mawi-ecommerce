'use client';

import { configureApiClient } from '@orbe/api-client';
import { OrbeThemeProvider, PLATFORM_BRAND } from '@orbe/ui';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';

const TOKEN_STORAGE_KEY = 'orbe_console_token';

export function getStoredConsoleToken(): string | undefined {
  if (typeof window === 'undefined') return undefined;
  return window.sessionStorage.getItem(TOKEN_STORAGE_KEY) ?? undefined;
}

export function setStoredConsoleToken(token: string | null): void {
  if (typeof window === 'undefined') return;
  if (token) window.sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
  else window.sessionStorage.removeItem(TOKEN_STORAGE_KEY);
}

// Chamadas passam pelo proxy BFF (/api/bff), que lê o cookie HttpOnly ou repassa o Bearer da sessão.
configureApiClient({
  baseUrl: '/api/bff',
  getAccessToken: () => getStoredConsoleToken(),
});

export function ConsoleProviders({ children }: { children: ReactNode }) {
  const [queryClient] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            staleTime: 15_000,
            retry: (count, error) => count < 1 && !(error instanceof Error && error.name === 'ApiError'),
          },
        },
      }),
  );

  return (
    <QueryClientProvider client={queryClient}>
      <OrbeThemeProvider brand={PLATFORM_BRAND}>{children}</OrbeThemeProvider>
    </QueryClientProvider>
  );
}
