'use client';

import { OrbeThemeProvider } from '@orbe/ui';
import { useEffect, type ReactNode } from 'react';

export function PosProviders({ children }: { children: ReactNode }) {
  useEffect(() => {
    if ('serviceWorker' in navigator && process.env.NODE_ENV === 'production') {
      navigator.serviceWorker.register('/sw.js').catch(() => undefined);
    }
  }, []);

  return <OrbeThemeProvider>{children}</OrbeThemeProvider>;
}
