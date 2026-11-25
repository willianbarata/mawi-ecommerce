'use client';

import { OrbeThemeProvider } from '@orbe/ui';
import type { ReactNode } from 'react';

/** O tema da loja virá de GET /public/store (cores e fonte do tenant) — F4. */
export function StoreProviders({ children }: { children: ReactNode }) {
  return <OrbeThemeProvider>{children}</OrbeThemeProvider>;
}
