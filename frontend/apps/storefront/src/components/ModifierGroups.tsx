'use client';

import AddIcon from '@mui/icons-material/Add';
import RemoveIcon from '@mui/icons-material/Remove';
import Box from '@mui/material/Box';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import Radio from '@mui/material/Radio';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import type { PublicModifierGroupDto } from '@orbe/api-client';
import { formatMoney } from '@orbe/utils';
import { t } from '@/lib/i18n';
import { canIncrement, choose, groupCount, type ModifierSelection } from '@/lib/modifiers';

interface Props {
  groups: PublicModifierGroupDto[];
  selection: ModifierSelection;
  onChange: (selection: ModifierSelection) => void;
}

function rule(g: PublicModifierGroupDto): string {
  if (g.max === 1) return t('store.modifierChooseOne');
  if (g.min === g.max) return t('store.modifierChooseExactly', { count: g.max });
  if (g.min > 0) return t('store.modifierChooseRange', { min: g.min, max: g.max });
  return t('store.modifierChooseUpTo', { max: g.max });
}

/** Complementos do produto (massa, borda, adicionais) respeitando mín/máx/repetição do catálogo. */
export function ModifierGroups({ groups, selection, onChange }: Props) {
  return (
    <Stack spacing={2}>
      {groups.map((g) => {
        const count = groupCount(selection, g.id);
        const done = count >= g.min;
        return (
          <Box key={g.id} component="fieldset" sx={{ border: 1, borderColor: done ? 'divider' : 'warning.main', borderRadius: 2, p: 1.5, m: 0 }}>
            <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 0.5 }}>
              <Typography component="legend" variant="subtitle1" fontWeight={700} sx={{ flex: 1 }}>
                {g.name}
              </Typography>
              <Chip size="small" color={g.min > 0 ? (done ? 'success' : 'warning') : 'default'} label={g.min > 0 ? t('store.modifierRequired') : t('store.modifierOptional')} />
            </Stack>
            <Typography variant="caption" color="text.secondary" display="block" sx={{ mb: 1 }}>
              {rule(g)}
              {g.pricing === 'Highest' && ` · ${t('store.modifierPricingHighest')}`}
              {g.pricing === 'Average' && ` · ${t('store.modifierPricingAverage')}`}
            </Typography>
            <Stack divider={<Box sx={{ borderTop: 1, borderColor: 'divider' }} />}>
              {g.options.map((o) => {
                const qty = selection[g.id]?.[o.id] ?? 0;
                const price = o.price > 0 ? t('store.modifierExtra', { price: formatMoney(o.price) }) : null;
                const label = (
                  <Stack direction="row" spacing={1} sx={{ width: '100%' }}>
                    <Typography sx={{ flex: 1, textDecoration: o.available ? 'none' : 'line-through' }}>{o.name}</Typography>
                    {price && <Typography color="text.secondary">{price}</Typography>}
                  </Stack>
                );
                if (g.allowRepeat && g.max > 1) {
                  return (
                    <Stack key={o.id} direction="row" alignItems="center" spacing={1} sx={{ py: 0.5 }}>
                      <Box sx={{ flex: 1 }}>{label}</Box>
                      <IconButton size="small" aria-label={t('store.removeOption', { name: o.name })} disabled={qty === 0} onClick={() => onChange(choose(g, selection, o.id, qty - 1))}>
                        <RemoveIcon fontSize="small" />
                      </IconButton>
                      <Typography sx={{ minWidth: 20, textAlign: 'center' }} aria-live="polite">
                        {qty}
                      </Typography>
                      <IconButton size="small" aria-label={t('store.addOption', { name: o.name })} disabled={!o.available || !canIncrement(g, selection, o.id)} onClick={() => onChange(choose(g, selection, o.id, qty + 1))}>
                        <AddIcon fontSize="small" />
                      </IconButton>
                    </Stack>
                  );
                }
                const single = g.max === 1;
                const Control = single ? Radio : Checkbox;
                return (
                  <FormControlLabel
                    key={o.id}
                    disabled={!o.available || (!single && qty === 0 && count >= g.max)}
                    sx={{ mx: 0, '& .MuiFormControlLabel-label': { flex: 1 } }}
                    control={
                      <Control
                        checked={qty > 0}
                        onChange={(_, checked) => onChange(choose(g, selection, o.id, single ? 1 : checked ? 1 : 0))}
                        onClick={single && qty > 0 && g.min === 0 ? () => onChange(choose(g, selection, o.id, 0)) : undefined}
                      />
                    }
                    label={label}
                  />
                );
              })}
            </Stack>
          </Box>
        );
      })}
    </Stack>
  );
}
