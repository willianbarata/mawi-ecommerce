'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import { okData, useGetCatalogItem, useListModifierGroups, type KitComponentDto } from '@orbe/api-client';
import { QuantityField } from '@orbe/ui';
import Link from 'next/link';
import { useState } from 'react';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { describeChoice, priceRange } from './modifiers';

/** Vincula grupos de complementos ao item (a ordem da lista é a ordem em que o cliente escolhe). */
export function ModifierGroupsSection({ value, onChange }: { value: string[]; onChange: (ids: string[]) => void }) {
  const query = useListModifierGroups();
  const groups = okData(query.data) ?? [];
  const toggle = (id: string) => onChange(value.includes(id) ? value.filter((x) => x !== id) : [...value, id]);

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">Grupos de complementos</Typography>
      {!query.isLoading && groups.length === 0 ? (
        <Alert severity="info" action={<Button component={Link} href="/catalogo/complementos">Criar</Button>}>
          Nenhum grupo criado ainda (ex.: Borda, Adicionais, Ponto da carne).
        </Alert>
      ) : (
        <Card variant="outlined">
          <List dense disablePadding>
            {groups.map((g) => (
              <ListItemButton key={g.id} onClick={() => toggle(g.id)}>
                <ListItemIcon><Checkbox edge="start" checked={value.includes(g.id)} tabIndex={-1} disableRipple slotProps={{ input: { 'aria-label': g.name } }} /></ListItemIcon>
                <ListItemText primary={g.name} secondary={`${describeChoice(g)} · ${g.options.length} ${g.options.length === 1 ? 'opção' : 'opções'} · ${priceRange(g.options)}`} />
              </ListItemButton>
            ))}
          </List>
        </Card>
      )}
      <Button component={Link} href="/catalogo/complementos" size="small" sx={{ alignSelf: 'flex-start' }}>Gerenciar complementos</Button>
    </Stack>
  );
}

/** Componentes do kit/combo (F2-BE-05): quantidade e se o cliente pode trocar o componente. */
export function KitComponentsSection({ itemId, value, onChange }: { itemId: string | null; value: KitComponentDto[]; onChange: (components: KitComponentDto[]) => void }) {
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [quantity, setQuantity] = useState<number | null>(1);
  const sameItem = picked?.id === itemId;
  const duplicate = !!picked && value.some((c) => c.itemId === picked.id);

  const add = () => {
    if (!picked || !quantity || sameItem || duplicate) return;
    onChange([...value, { itemId: picked.id, quantity, selectable: false }]);
    setPicked(null);
    setQuantity(1);
  };

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">Componentes do kit</Typography>
      {value.length === 0 && <Typography variant="body2" color="text.secondary">Ex.: Combo = 1 lanche + 1 batata + 1 refrigerante.</Typography>}
      {value.length > 0 && (
        <Card variant="outlined">
          <List dense disablePadding>
            {value.map((c, i) => (
              <KitComponentRow
                key={c.itemId}
                component={c}
                onChange={(patch) => onChange(value.map((x, j) => (j === i ? { ...x, ...patch } : x)))}
                onRemove={() => onChange(value.filter((_, j) => j !== i))}
              />
            ))}
          </List>
        </Card>
      )}
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
        <ItemPicker value={picked} onChange={setPicked} label="Adicionar componente" />
        <QuantityField label="Qtde" value={quantity} onChange={setQuantity} decimals={3} sx={{ width: { sm: 110 } }} />
        <Button startIcon={<AddIcon />} onClick={add} disabled={!picked || !quantity || sameItem || duplicate}>Adicionar</Button>
      </Stack>
      {sameItem && <Alert severity="warning">O kit não pode conter ele mesmo.</Alert>}
      {duplicate && <Alert severity="warning">Esse item já está no kit — altere a quantidade na lista.</Alert>}
    </Stack>
  );
}

function KitComponentRow({ component, onChange, onRemove }: { component: KitComponentDto; onChange: (patch: Partial<KitComponentDto>) => void; onRemove: () => void }) {
  const item = okData(useGetCatalogItem(component.itemId).data);
  return (
    <ListItem
      secondaryAction={<IconButton edge="end" aria-label={`Remover ${item?.name ?? 'componente'}`} onClick={onRemove}><DeleteOutlineIcon /></IconButton>}
      sx={{ pr: 7, flexWrap: 'wrap', gap: 1 }}
    >
      <ListItemText primary={item?.name ?? 'Carregando…'} secondary={item?.sku ?? undefined} sx={{ flex: '1 1 160px' }} />
      <QuantityField size="small" label="Qtde" value={component.quantity} onChange={(v) => v && onChange({ quantity: v })} decimals={3} unit={item?.unit} sx={{ width: 120 }} />
      <FormControlLabel control={<Checkbox checked={component.selectable} onChange={(e) => onChange({ selectable: e.target.checked })} />} label="Cliente escolhe" />
    </ListItem>
  );
}
