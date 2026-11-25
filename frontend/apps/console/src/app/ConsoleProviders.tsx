'use client';

import { OrbeThemeProvider, PLATFORM_BRAND } from '@orbe/ui';
import type { ReactNode } from 'react';

export function ConsoleProviders({ children }: { children: ReactNode }) {
  return <OrbeThemeProvider brand={PLATFORM_BRAND}>{children}</OrbeThemeProvider>;
}
