'use client';

import AddIcon from '@mui/icons-material/Add';
import RemoveIcon from '@mui/icons-material/Remove';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { formatMoney } from '@mawi/utils';
import { useMemo, useState } from 'react';
import { ResponsiveDialog } from '../layout/Page';
import { ModifierGroups } from './ModifierGroups';
import { describeSelection, estimateUnit, forVariant, pendingGroups, toChoices, type MenuItemLike, type ModifierChoice, type ModifierSelection } from './modifiers';
import { PizzaBuilder } from './PizzaBuilder';
import { t } from './text';

export interface PickedMenuItem {
  itemId: string;
  variantId: string | null;
  quantity: number;
  notes: string | null;
  modifiers: ModifierChoice[];
  /** Para a tela: "Grande · Sabores: Calabresa, Camarão · Borda: Catupiry". */
  description: string | null;
  unitEstimate: number;
}

export interface MenuItemPickerProps {
  item: MenuItemLike;
  /** Texto do botão; recebe o preço estimado formatado. */
  addLabel?: (price: string) => string;
  onClose: () => void;
  onAdd: (picked: PickedMenuItem) => void;
}

/**
 * Escolha do produto do cardápio (tamanho, sabores com a pizza dividida, complementos, observação e quantidade).
 * Mesma regra da loja (F5-FE-02), usada também pelo app do garçom (F8-FE-02). O preço é estimativa: o servidor recalcula.
 */
export function MenuItemPicker({ item, addLabel, onClose, onAdd }: MenuItemPickerProps) {
  const sizes = item.variants.filter((v) => v.available);
  const [variantId, setVariantId] = useState<string | null>(sizes.length === 1 ? sizes[0]!.id : null);
  const [selection, setSelection] = useState<ModifierSelection>({});
  const [quantity, setQuantity] = useState(1);
  const [notes, setNotes] = useState('');

  const groups = useMemo(() => item.modifierGroups.map((g) => forVariant(g, variantId)), [item, variantId]);
  const flavors = groups.find((g) => g.kind === 'PizzaFlavors');
  const others = groups.filter((g) => g !== flavors);
  const needsSize = item.variants.length > 0 && !variantId;
  const pending = pendingGroups(groups, selection);
  const overLimit = groups.some((g) => Object.values(selection[g.id] ?? {}).reduce((a, b) => a + b, 0) > g.max);
  const unit = estimateUnit(item, variantId, selection);
  const blocked = !item.available || needsSize || pending.length > 0 || overLimit;

  const changeSize = (id: string | null) => {
    if (!id) return;
    setVariantId(id);
    if (flavors) setSelection((s) => ({ ...s, [flavors.id]: {} }));
  };

  const add = () =>
    onAdd({
      itemId: item.id,
      variantId,
      quantity,
      notes: notes.trim() || null,
      modifiers: toChoices(selection),
      description: describeSelection(item, variantId, selection),
      unitEstimate: unit,
    });

  const price = formatMoney(unit * quantity);
  return (
    <ResponsiveDialog
      open
      title={item.name}
      onClose={onClose}
      actions={
        <Stack direction="row" spacing={1} alignItems="center" sx={{ width: '100%' }}>
          <IconButton aria-label={t('menu.decrease', { name: item.name })} disabled={quantity <= 1} onClick={() => setQuantity((q) => q - 1)}>
            <RemoveIcon />
          </IconButton>
          <Typography aria-live="polite" sx={{ minWidth: 24, textAlign: 'center' }}>
            {quantity}
          </Typography>
          <IconButton aria-label={t('menu.increase', { name: item.name })} disabled={quantity >= 99} onClick={() => setQuantity((q) => q + 1)}>
            <AddIcon />
          </IconButton>
          <Button variant="contained" size="large" fullWidth disabled={blocked} onClick={add}>
            {addLabel ? addLabel(price) : t('menu.add', { price })}
          </Button>
        </Stack>
      }
    >
      <Stack spacing={2}>
        {item.medium && <Box component="img" src={item.medium} alt="" sx={{ width: '100%', maxHeight: 200, objectFit: 'cover', borderRadius: 2 }} />}
        {item.description && <Typography color="text.secondary">{item.description}</Typography>}
        {item.variants.length > 0 && (
          <Box>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {t('menu.chooseSize')}
            </Typography>
            <ToggleButtonGroup exclusive value={variantId} onChange={(_, v: string | null) => changeSize(v)} sx={{ flexWrap: 'wrap', gap: 1 }}>
              {item.variants.map((v) => (
                <ToggleButton key={v.id} value={v.id} disabled={!v.available} sx={{ borderRadius: '8px !important', border: '1px solid !important', borderColor: 'divider' }}>
                  <Stack>
                    <Typography variant="body2" fontWeight={600}>
                      {v.label}
                    </Typography>
                    {v.price > 0 && <Typography variant="caption">{formatMoney(v.price)}</Typography>}
                  </Stack>
                </ToggleButton>
              ))}
            </ToggleButtonGroup>
          </Box>
        )}
        {flavors && !needsSize && (
          <Box>
            <PizzaBuilder group={flavors} selection={selection} />
            <ModifierGroups groups={[flavors]} selection={selection} onChange={setSelection} />
          </Box>
        )}
        {!needsSize && others.length > 0 && <ModifierGroups groups={others} selection={selection} onChange={setSelection} />}
        <TextField label={t('menu.notes')} placeholder={t('menu.notesPlaceholder')} value={notes} onChange={(e) => setNotes(e.target.value.slice(0, 140))} multiline minRows={2} />
        {pending.length > 0 && !needsSize && <Alert severity="info">{t('menu.pendingChoices', { groups: pending.map((g) => g.name).join(', ') })}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
