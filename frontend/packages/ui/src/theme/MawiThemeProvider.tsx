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

/**
 * Prévia de outra marca dentro de um app que já tem tema. Usa cores diretas porque o MUI não gera as
 * variáveis CSS de um provedor aninhado, e a prévia sairia com a marca do app. Sem CssBaseline, que é global.
 */
export function MawiThemePreview({ brand, children }: { brand: TenantBrand; children: ReactNode }) {
  const theme = useMemo(() => createMawiTheme(brand, 'light', false), [brand]);
  return <ThemeProvider theme={theme}>{children}</ThemeProvider>;
}
