import { ptBR as materialPtBR } from '@mui/material/locale';
import { createTheme, responsiveFontSizes, type Theme } from '@mui/material/styles';
import { ptBR as dataGridPtBR } from '@mui/x-data-grid/locales';
import { bestTextColor, ensureAccessible } from './contrast';

/** Marca do tenant (vem de GET /me/context ou GET /public/store). */
export interface TenantBrand {
  primary: string;
  secondary?: string;
  /** Lista curada (docs/50 §3.1). */
  fontFamily?: 'Inter' | 'Poppins' | 'Nunito' | 'Montserrat' | 'Roboto';
  /** 0, 8 ou 16. */
  radius?: 0 | 8 | 16;
  density?: 'comfortable' | 'compact';
}

export const DEFAULT_BRAND: TenantBrand = { primary: '#3949ab', secondary: '#00897b', fontFamily: 'Inter', radius: 8 };

/** Cores sugeridas no onboarding e na tela de aparência. */
export const BRAND_COLOR_PRESETS = ['#3949ab', '#d32f2f', '#2e7d32', '#ef6c00', '#6a1b9a', '#00838f', '#c2185b', '#37474f'] as const;

/** Marca neutra do console da plataforma (super admin). */
export const PLATFORM_BRAND: TenantBrand = { primary: '#263238', secondary: '#00897b', fontFamily: 'Inter', radius: 8 };

/**
 * Cores de status por domínio — fixas, não personalizáveis, iguais em todos os apps.
 * Usadas por StatusChip, KDS, mapa de mesas e kanbans.
 */
export const statusColors = {
  neutral: { light: '#607d8b', dark: '#90a4ae' },
  info: { light: '#0277bd', dark: '#4fc3f7' },
  progress: { light: '#6a1b9a', dark: '#ce93d8' },
  warning: { light: '#b26a00', dark: '#ffb74d' },
  success: { light: '#2e7d32', dark: '#81c784' },
  danger: { light: '#c62828', dark: '#e57373' },
} as const;

export type StatusTone = keyof typeof statusColors;

declare module '@mui/material/styles' {
  interface Theme {
    mawi: { status: Record<StatusTone, string>; touchTarget: number };
  }
  interface ThemeOptions {
    mawi?: { status?: Record<StatusTone, string>; touchTarget?: number };
  }
}

/**
 * Tema white label: tokens da marca do tenant + semântica fixa da plataforma.
 * `cssVariables` só é desligado nas prévias (MawiThemePreview).
 * Mobile-first: alvo de toque de 48 px e fonte de input ≥ 16 px (sem zoom no iOS).
 */
export function createMawiTheme(brand: TenantBrand = DEFAULT_BRAND, mode: 'light' | 'dark' = 'light', cssVariables = true): Theme {
  const primary = ensureAccessible(brand.primary);
  const secondary = ensureAccessible(brand.secondary ?? DEFAULT_BRAND.secondary!);
  const radius = brand.radius ?? 8;
  const compact = brand.density === 'compact';
  const status = Object.fromEntries(Object.entries(statusColors).map(([k, v]) => [k, v[mode]])) as Record<StatusTone, string>;

  const theme = createTheme({
    cssVariables,
    palette: {
      mode,
      primary: { main: primary, contrastText: bestTextColor(primary) },
      secondary: { main: secondary, contrastText: bestTextColor(secondary) },
      success: { main: statusColors.success[mode] },
      warning: { main: statusColors.warning[mode] },
      error: { main: statusColors.danger[mode] },
      info: { main: statusColors.info[mode] },
      ...(mode === 'light' ? { background: { default: '#f6f7f9', paper: '#ffffff' } } : {}),
    },
    shape: { borderRadius: radius },
    typography: {
      fontFamily: `"${brand.fontFamily ?? 'Inter'}", "Roboto", "Helvetica", "Arial", sans-serif`,
      button: { textTransform: 'none', fontWeight: 600 },
      h1: { fontWeight: 700 },
      h2: { fontWeight: 700 },
      h3: { fontWeight: 700 },
      h4: { fontWeight: 700 },
      h5: { fontWeight: 600 },
      h6: { fontWeight: 600 },
    },
    mawi: { status, touchTarget: 48 },
    components: {
      MuiButton: {
        defaultProps: { disableElevation: true },
        styleOverrides: { root: { minHeight: compact ? 40 : 48 } },
      },
      MuiIconButton: { styleOverrides: { root: { minWidth: 48, minHeight: 48 } } },
      MuiTextField: { defaultProps: { fullWidth: true, variant: 'outlined' } },
      MuiInputBase: { styleOverrides: { input: { fontSize: 16 } } },
      MuiCard: { defaultProps: { variant: 'outlined' } },
      MuiPaper: { defaultProps: { elevation: 0 } },
      MuiChip: { styleOverrides: { root: { fontWeight: 600 } } },
      MuiListItemButton: { styleOverrides: { root: { minHeight: 48 } } },
      MuiBottomNavigationAction: { styleOverrides: { root: { minWidth: 64 } } },
      MuiDialog: { defaultProps: { fullWidth: true, maxWidth: 'sm' } },
    },
  },
  // Textos internos do MUI e do DataGrid em português.
  materialPtBR,
  dataGridPtBR,
  );

  return responsiveFontSizes(theme);
}
