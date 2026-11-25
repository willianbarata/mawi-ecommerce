'use client';

import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import { useMemo, type ReactNode } from 'react';
import { createOrbeTheme, type TenantBrand } from './createOrbeTheme';

export interface OrbeThemeProviderProps {
  brand?: TenantBrand;
  mode?: 'light' | 'dark';
  children: ReactNode;
}

/** Provedor de tema white label. Nos apps Next.js, envolva com AppRouterCacheProvider (@mui/material-nextjs). */
export function OrbeThemeProvider({ brand, mode = 'light', children }: OrbeThemeProviderProps) {
  const theme = useMemo(() => createOrbeTheme(brand, mode), [brand, mode]);
  return (
    <ThemeProvider theme={theme}>
      <CssBaseline enableColorScheme />
      {children}
    </ThemeProvider>
  );
}
