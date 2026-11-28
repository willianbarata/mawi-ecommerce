'use client';

import Box from '@mui/material/Box';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useTheme } from '@mui/material/styles';
import type { PublicMenuGroupDto } from '@orbe/api-client';
import { t } from '@/lib/i18n';
import type { ModifierSelection } from '@/lib/modifiers';

/** Fatia de pizza (setor do círculo) do ângulo a ao b, em graus a partir do topo. */
function slice(cx: number, cy: number, r: number, a: number, b: number): string {
  const point = (deg: number) => {
    const rad = ((deg - 90) * Math.PI) / 180;
    return `${cx + r * Math.cos(rad)} ${cy + r * Math.sin(rad)}`;
  };
  const large = b - a > 180 ? 1 : 0;
  return `M ${cx} ${cy} L ${point(a)} A ${r} ${r} 0 ${large} 1 ${point(b)} Z`;
}

/**
 * Visual da pizza dividida (F5-FE-02): cada sabor escolhido ocupa uma fração igual.
 * As cores vêm do tema da loja; o texto dos sabores fica na legenda (acessível).
 */
export function PizzaBuilder({ group, selection }: { group: PublicMenuGroupDto; selection: ModifierSelection }) {
  const theme = useTheme();
  const chosen = Object.entries(selection[group.id] ?? {})
    .filter(([, q]) => q > 0)
    .flatMap(([id, q]) => Array.from({ length: q }, () => group.options.find((o) => o.id === id)?.name ?? ''));
  const parts = Math.max(chosen.length, 1);
  const palette = [theme.palette.primary.main, theme.palette.secondary.main, theme.palette.warning.main, theme.palette.success.main];
  const size = 160;
  const c = size / 2;
  const r = c - 6;

  return (
    <Stack direction="row" spacing={2} alignItems="center" sx={{ py: 1 }}>
      <Box component="svg" viewBox={`0 0 ${size} ${size}`} sx={{ width: 120, height: 120, flexShrink: 0 }} aria-hidden>
        <circle cx={c} cy={c} r={r + 4} fill={theme.palette.warning.light} />
        {chosen.length === 0 ? (
          <circle cx={c} cy={c} r={r} fill={theme.palette.action.hover} stroke={theme.palette.divider} strokeDasharray="6 6" />
        ) : chosen.length === 1 ? (
          <circle cx={c} cy={c} r={r} fill={palette[0]} />
        ) : (
          chosen.map((_, i) => (
            <path key={i} d={slice(c, c, r, (360 / parts) * i, (360 / parts) * (i + 1))} fill={palette[i % palette.length]} stroke={theme.palette.background.paper} strokeWidth={3} />
          ))
        )}
      </Box>
      <Stack spacing={0.5} sx={{ minWidth: 0 }}>
        <Typography variant="subtitle2">{t('menu.flavorsChosen', { count: chosen.length, max: group.max })}</Typography>
        {chosen.map((name, i) => (
          <Stack key={`${name}-${i}`} direction="row" spacing={1} alignItems="center">
            <Box sx={{ width: 12, height: 12, borderRadius: '50%', bgcolor: palette[i % palette.length], flexShrink: 0 }} />
            <Typography variant="body2" noWrap>
              {t('menu.pizzaFraction', { count: 1, total: parts })} {name}
            </Typography>
          </Stack>
        ))}
        <Typography variant="caption" color="text.secondary">
          {group.pricing === 'Average' ? t('menu.flavorsHintAverage', { max: group.max }) : t('menu.flavorsHint', { max: group.max })}
        </Typography>
      </Stack>
    </Stack>
  );
}
