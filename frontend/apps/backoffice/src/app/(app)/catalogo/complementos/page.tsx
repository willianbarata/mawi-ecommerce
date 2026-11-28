'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useTheme } from '@mui/material/styles';
import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import {
  ApiError,
  createModifierGroup,
  getListModifierGroupsQueryKey,
  okData,
  updateModifierGroup,
  useListModifierGroups,
  type ModifierDto,
  type ModifierGroupDto,
} from '@orbe/api-client';
import { EmptyState, MoneyField, PageContainer, PageHeader, QuantityField, ResponsiveList } from '@orbe/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { EMPTY_ID, MODIFIER_PRICING, describeChoice, priceRange, validateGroup } from '@/features/catalog/modifiers';

type Draft = { id: string | null; name: string; min: number; max: number; allowRepeat: boolean; pricing: string; options: ModifierDto[]; kind: string; variantLimits: ModifierGroupDto['variantLimits'] };

const newOption = (): ModifierDto => ({ id: EMPTY_ID, name: '', price: 0, linkedItemId: null, available: true });
const NEW_GROUP: Draft = { id: null, name: '', min: 0, max: 1, allowRepeat: false, pricing: 'Sum', options: [newOption()], kind: 'Standard', variantLimits: null };

/** Grupos de complementos (F2-FE-04): borda, adicionais, ponto da carne, sabores da pizza. */
export default function ComplementosPage() {
  const router = useRouter();
  const query = useListModifierGroups();
  const groups = okData(query.data) ?? [];
  const [editing, setEditing] = useState<Draft | null>(null);

  const open = (g?: ModifierGroupDto) =>
    // Tipo (sabores de pizza), limites e preços por tamanho seguem no rascunho para não se perderem ao salvar.
    setEditing(g ? { id: g.id, name: g.name, min: g.min, max: g.max, allowRepeat: g.allowRepeat, pricing: g.pricing, options: g.options, kind: g.kind ?? 'Standard', variantLimits: g.variantLimits ?? null } : { ...NEW_GROUP, options: [newOption()] });

  return (
    <PageContainer>
      <PageHeader
        title="Complementos"
        subtitle="Opções que o cliente escolhe junto com o item. Vincule o grupo na aba Complementos do item."
        onBack={() => router.push('/catalogo')}
        actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => open()}>Novo grupo</Button>}
      />
      <ResponsiveList
        rows={groups}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => open(r)}
        empty={<EmptyState title="Nenhum grupo de complementos" description="Ex.: Borda recheada, Adicionais do lanche, Ponto da carne, Sabores (pizza meio a meio)." action={<Button variant="contained" onClick={() => open()}>Novo grupo</Button>} />}
        columns={[
          { field: 'name', headerName: 'Grupo', flex: 2, mobile: 'title' },
          { field: 'min', headerName: 'Escolha', flex: 2, mobile: 'subtitle', render: (r) => describeChoice(r) },
          { field: 'options', headerName: 'Opções', flex: 1, mobile: 'meta', render: (r) => `${r.options.length} · ${priceRange(r.options)}` },
          { field: 'pricing', headerName: 'Preço', flex: 1, mobile: 'hidden', render: (r) => MODIFIER_PRICING[r.pricing]?.label ?? r.pricing },
        ]}
      />
      {editing && <GroupDialog draft={editing} onClose={() => setEditing(null)} />}
    </PageContainer>
  );
}

function GroupDialog({ draft, onClose }: { draft: Draft; onClose: () => void }) {
  const tFood = useTranslations('food');
  const theme = useTheme();
  const fullScreen = useMediaQuery(theme.breakpoints.down('sm'));
  const queryClient = useQueryClient();
  const [g, setG] = useState<Draft>(draft);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const set = (patch: Partial<Draft>) => setG((x) => ({ ...x, ...patch }));
  const setOption = (i: number, patch: Partial<ModifierDto>) => set({ options: g.options.map((o, j) => (j === i ? { ...o, ...patch } : o)) });

  const save = async () => {
    const invalid = validateGroup(g);
    if (invalid) {
      setError(invalid);
      return;
    }
    setError(null);
    setSaving(true);
    const body = { ...g, name: g.name.trim(), options: g.options.filter((o) => o.name.trim()) };
    try {
      if (g.id) await updateModifierGroup(g.id, body);
      else await createModifierGroup(body);
      await queryClient.invalidateQueries({ queryKey: getListModifierGroupsQueryKey() });
      onClose();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar o grupo.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open onClose={onClose} fullScreen={fullScreen} fullWidth maxWidth="sm">
      <DialogTitle>{g.id ? 'Editar grupo' : 'Novo grupo de complementos'}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField label="Nome do grupo" value={g.name} onChange={(e) => set({ name: e.target.value })} placeholder="Ex.: Borda recheada" autoFocus />
          <Grid container spacing={2}>
            <Grid size={6}><QuantityField label="Mínimo" value={g.min} onChange={(v) => set({ min: v ?? 0 })} helperText={g.min > 0 ? 'Obrigatório' : 'Opcional'} /></Grid>
            <Grid size={6}><QuantityField label="Máximo" value={g.max} onChange={(v) => set({ max: v ?? 1 })} /></Grid>
          </Grid>
          <TextField select label="Como cobrar" value={g.pricing} onChange={(e) => set({ pricing: e.target.value })} helperText={MODIFIER_PRICING[g.pricing]?.help}>
            {Object.entries(MODIFIER_PRICING).map(([v, p]) => <MenuItem key={v} value={v}>{p.label}</MenuItem>)}
          </TextField>
          <FormControlLabel control={<Switch checked={g.allowRepeat} onChange={(e) => set({ allowRepeat: e.target.checked })} />} label="Pode repetir a mesma opção (ex.: 2× bacon)" />
          <FormControlLabel
            control={<Switch checked={g.kind === 'PizzaFlavors'} onChange={(e) => set({ kind: e.target.checked ? 'PizzaFlavors' : 'Standard', max: e.target.checked ? Math.min(g.max, 4) : g.max })} />}
            label={tFood('pizzaFlavorsKind')}
          />
          {g.kind === 'PizzaFlavors' && <Typography variant="caption" color="text.secondary">{tFood('pizzaFlavorsHint')}</Typography>}

          <Typography variant="subtitle2">Opções</Typography>
          {g.options.map((o, i) => (
            <Stack key={i} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
              <TextField size="small" label="Opção" value={o.name} onChange={(e) => setOption(i, { name: e.target.value })} sx={{ flex: 2 }} />
              <MoneyField size="small" label="Acréscimo" value={o.price} onChange={(v) => setOption(i, { price: v })} sx={{ flex: 1, minWidth: 110 }} />
              <Switch checked={o.available} onChange={(e) => setOption(i, { available: e.target.checked })} slotProps={{ input: { 'aria-label': `Disponível: ${o.name || 'opção'}` } }} />
              <IconButton aria-label="Remover opção" onClick={() => set({ options: g.options.filter((_, j) => j !== i) })} disabled={g.options.length === 1}>
                <DeleteOutlineIcon />
              </IconButton>
            </Stack>
          ))}
          <Button startIcon={<AddIcon />} onClick={() => set({ options: [...g.options, newOption()] })} sx={{ alignSelf: 'flex-start' }}>Adicionar opção</Button>
          <Typography variant="caption" color="text.secondary">Desligue a chave para marcar uma opção como esgotada sem apagá-la.</Typography>
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancelar</Button>
        <Button variant="contained" onClick={save} disabled={saving}>Salvar</Button>
      </DialogActions>
    </Dialog>
  );
}
