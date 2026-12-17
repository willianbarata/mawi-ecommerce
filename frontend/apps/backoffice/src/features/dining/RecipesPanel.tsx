'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { deleteRecipe, okData, saveRecipe, useGetCmvReport, useListRecipes, useSearchCatalogItems, type RecipeDto } from '@mawi/api-client';
import { DateField, EmptyState, LoadingSkeleton, ResponsiveDialog, StatCard } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';

interface Row {
  itemId: string;
  quantity: number;
  lossPercent: number;
}

const iso = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);

/** Ficha técnica e CMV (F8-FE-05): custo da porção, CMV % e margem por prato; CMV do período pelas baixas reais. */
export function RecipesPanel() {
  const t = useTranslations('recipes');
  const query = useListRecipes();
  const recipes = okData(query.data);
  const [from, setFrom] = useState(iso(new Date(Date.now() - 6 * 86400000)));
  const [to, setTo] = useState(iso(new Date()));
  const report = okData(useGetCmvReport({ from, to }).data);
  const [editing, setEditing] = useState<RecipeDto | 'new' | null>(null);

  return (
    <Stack spacing={2}>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }} sx={{ mb: 1.5 }}>
          <Typography variant="h6" sx={{ flex: 1 }}>
            {t('period')}
          </Typography>
          <DateField label={t('from')} value={from} onChange={setFrom} size="small" />
          <DateField label={t('to')} value={to} onChange={setTo} size="small" />
        </Stack>
        <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr 1fr', md: 'repeat(4, 1fr)' } }}>
          <StatCard label={t('orders')} value={String(report?.orders ?? 0)} />
          <StatCard label={t('revenue')} value={formatMoney(report?.revenue ?? 0)} />
          <StatCard label={t('cost')} value={formatMoney(report?.cost ?? 0)} />
          <StatCard label={t('cmv')} value={`${report?.cmvPercent ?? 0}%`} />
        </Box>
      </Paper>

      <Stack direction="row" alignItems="center">
        <Typography variant="h6" sx={{ flex: 1 }}>
          {t('title')}
        </Typography>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('new')}
        </Button>
      </Stack>
      {!recipes ? (
        <LoadingSkeleton />
      ) : recipes.length === 0 ? (
        <EmptyState title={t('empty')} description={t('emptyHint')} />
      ) : (
        recipes.map((r) => (
          <Paper key={r.id} variant="outlined" sx={{ p: 2, cursor: 'pointer' }} onClick={() => setEditing(r)}>
            <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" spacing={1}>
              <Box>
                <Typography fontWeight={700}>{r.itemName}</Typography>
                <Typography variant="body2" color="text.secondary">
                  {r.ingredients.map((i) => `${i.quantity} ${i.unit} ${i.name}`).join(' · ')}
                </Typography>
              </Box>
              <Stack alignItems={{ sm: 'flex-end' }}>
                <Typography>
                  {t('portionCost')}: <strong>{formatMoney(r.portionCost)}</strong> · {t('price')}: {formatMoney(r.price)}
                </Typography>
                <Typography color={r.cmvPercent > 35 ? 'error.main' : 'success.main'} fontWeight={700}>
                  {t('cmvLine', { cmv: r.cmvPercent, margin: r.marginPercent })}
                </Typography>
              </Stack>
            </Stack>
          </Paper>
        ))
      )}

      <RecipeDialog value={editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); void query.refetch(); }} />
    </Stack>
  );
}

function RecipeDialog({ value, onClose, onSaved }: { value: RecipeDto | 'new' | null; onClose: () => void; onSaved: () => void }) {
  const t = useTranslations('recipes');
  const items = okData(useSearchCatalogItems({ pageSize: 300 }, { query: { enabled: Boolean(value) } }).data)?.items ?? [];
  const existing = value && value !== 'new' ? value : null;
  const [itemId, setItemId] = useState('');
  const [yieldValue, setYield] = useState(1);
  const [deduct, setDeduct] = useState(true);
  const [rows, setRows] = useState<Row[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [loadedFor, setLoadedFor] = useState<unknown>(null);

  if (value !== loadedFor) {
    setLoadedFor(value);
    setItemId(existing?.itemId ?? '');
    setYield(existing?.yield ?? 1);
    setDeduct(existing?.deductStock ?? true);
    setRows(existing?.ingredients.map((i) => ({ itemId: i.itemId, quantity: i.quantity, lossPercent: i.lossPercent })) ?? [{ itemId: '', quantity: 0, lossPercent: 0 }]);
    setError(null);
  }

  const dishes = items.filter((i) => i.type !== 'Ingredient');
  const ingredients = items.filter((i) => i.type === 'Ingredient' || i.type === 'Product');

  const save = async () => {
    try {
      await saveRecipe({ itemId, variantId: existing?.variantId ?? null, yield: yieldValue, notes: null, deductStock: deduct, ingredients: rows.filter((r) => r.itemId && r.quantity > 0) });
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog
      open={Boolean(value)}
      title={existing ? existing.itemName : t('new')}
      onClose={onClose}
      actions={
        <>
          {existing && (
            <Button color="error" onClick={() => void deleteRecipe(existing.id).then(onSaved)}>
              {t('remove')}
            </Button>
          )}
          <Button variant="contained" disabled={!itemId} onClick={() => void save()}>
            {t('save')}
          </Button>
        </>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField select label={t('dish')} value={itemId} onChange={(e) => setItemId(e.target.value)} disabled={Boolean(existing)}>
          {dishes.map((i) => (
            <MenuItem key={i.id} value={i.id}>
              {i.name}
            </MenuItem>
          ))}
        </TextField>
        <Stack direction="row" spacing={1}>
          <TextField type="number" label={t('yield')} value={yieldValue} onChange={(e) => setYield(Number(e.target.value) || 1)} sx={{ width: 140 }} />
          <FormControlLabel control={<Switch checked={deduct} onChange={(e) => setDeduct(e.target.checked)} />} label={t('deduct')} />
        </Stack>
        <Typography variant="subtitle2">{t('ingredients')}</Typography>
        {rows.map((row, index) => (
          <Stack key={index} direction="row" spacing={1} alignItems="center">
            <TextField select size="small" label={t('ingredient')} value={row.itemId} onChange={(e) => setRows(rows.map((r, i) => (i === index ? { ...r, itemId: e.target.value } : r)))} sx={{ flex: 1 }}>
              {ingredients.map((i) => (
                <MenuItem key={i.id} value={i.id}>
                  {i.name} ({i.unit})
                </MenuItem>
              ))}
            </TextField>
            <TextField size="small" type="number" label={t('quantity')} value={row.quantity} onChange={(e) => setRows(rows.map((r, i) => (i === index ? { ...r, quantity: Number(e.target.value) } : r)))} sx={{ width: 110 }} slotProps={{ htmlInput: { step: 0.001 } }} />
            <TextField size="small" type="number" label={t('loss')} value={row.lossPercent} onChange={(e) => setRows(rows.map((r, i) => (i === index ? { ...r, lossPercent: Number(e.target.value) } : r)))} sx={{ width: 90 }} />
            <IconButton aria-label={t('remove')} onClick={() => setRows(rows.filter((_, i) => i !== index))}>
              <DeleteOutlineIcon />
            </IconButton>
          </Stack>
        ))}
        <Box>
          <Button startIcon={<AddIcon />} onClick={() => setRows([...rows, { itemId: '', quantity: 0, lossPercent: 0 }])}>
            {t('addIngredient')}
          </Button>
        </Box>
      </Stack>
    </ResponsiveDialog>
  );
}
