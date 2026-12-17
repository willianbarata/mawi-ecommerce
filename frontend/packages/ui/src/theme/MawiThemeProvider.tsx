'use client';

import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { useMemo, type ReactNode } from 'react';
import { createMawiTheme, type TenantBrand } from './createMawiTheme';

export interface MawiThemeProviderProps {
  brand?: TenantBrand;
  mode?: 'light' | 'dark';
  children: ReactNode;
}

/** Provedor de tema white label. Nos apps Next.js, envolva com AppRouterCacheProvider (@mui/material-nextjs). */
export function MawiThemeProvider({ brand, mode = 'light', children }: MawiThemeProviderProps) {
  const theme = useMemo(() => createMawiTheme(brand, mode), [brand, mode]);
  return (
    <ThemeProvider theme={theme}>
      <CssBaseline enableColorScheme />
      {children}
    </ThemeProvider>
  );
}
