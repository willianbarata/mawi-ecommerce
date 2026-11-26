'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import CardContent from '@mui/material/CardContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import PrintIcon from '@mui/icons-material/Print';
import { ApiError, getCatalogItem, okData, openBlob, printCatalogLabels, useGetCatalogItem } from '@orbe/api-client';
import { PageContainer, PageHeader, QuantityField, StickyActionBar } from '@orbe/ui';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense, useEffect, useState } from 'react';
import { LABEL_LAYOUTS, MAX_COPIES, totalLabels, type LabelLine } from '@/features/catalog/labelsPrint';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';

/** Etiquetas (F2-BE-12): código de barras, preço e gôndola, em PDF para térmica ou folha A4. */
export default function EtiquetasPage() {
  return (
    <Suspense>
      <Etiquetas />
    </Suspense>
  );
}

function Etiquetas() {
  const router = useRouter();
  const params = useSearchParams();
  const [layout, setLayout] = useState<string>('Thermal40x25');
  const [showPrice, setShowPrice] = useState(true);
  const [lines, setLines] = useState<LabelLine[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // Vindo da ficha do item (?item=<id>): já entra na lista.
  useEffect(() => {
    const id = params.get('item');
    if (!id) return;
    getCatalogItem(id).then((r) => {
      const item = okData(r);
      if (item) setLines((current) => (current.some((l) => l.itemId === item.id) ? current : [...current, { itemId: item.id, name: item.name, variantId: null, copies: 1 }]));
    }).catch(() => undefined);
  }, [params]);

  const total = totalLabels(lines);

  const print = async () => {
    setError(null);
    setBusy(true);
    try {
      const response = await printCatalogLabels({ layout, showPrice, lines: lines.map((l) => ({ itemId: l.itemId, variantId: l.variantId, copies: l.copies })) });
      const pdf = okData(response);
      if (pdf) openBlob(pdf, `etiquetas-${layout.toLowerCase()}.pdf`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível gerar as etiquetas.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <PageContainer maxWidth="md">
      <PageHeader title="Etiquetas" subtitle="Gere um PDF para a impressora de etiquetas ou para folhas A4 adesivas." onBack={() => router.push('/catalogo')} />
      <Stack spacing={3}>
        <Grid container spacing={1.5}>
          {Object.entries(LABEL_LAYOUTS).map(([value, l]) => (
            <Grid key={value} size={{ xs: 12, sm: 4 }}>
              <Card variant="outlined" sx={{ height: '100%', borderColor: layout === value ? 'primary.main' : undefined, borderWidth: layout === value ? 2 : 1 }}>
                <CardActionArea onClick={() => setLayout(value)} aria-pressed={layout === value} sx={{ height: '100%' }}>
                  <CardContent>
                    <Typography variant="subtitle2">{l.label}</Typography>
                    <Typography variant="body2" color="text.secondary">{l.help}</Typography>
                  </CardContent>
                </CardActionArea>
              </Card>
            </Grid>
          ))}
        </Grid>

        <FormControlLabel control={<Switch checked={showPrice} onChange={(e) => setShowPrice(e.target.checked)} />} label="Mostrar preço" />

        <AddLine onAdd={(line) => setLines((current) => [...current, line])} />

        {lines.length > 0 && (
          <Card variant="outlined">
            <List dense disablePadding>
              {lines.map((line, i) => (
                <ListItem
                  key={`${line.itemId}-${line.variantId ?? ''}-${i}`}
                  sx={{ pr: 7, flexWrap: 'wrap', gap: 1 }}
                  secondaryAction={<IconButton edge="end" aria-label={`Remover ${line.name}`} onClick={() => setLines(lines.filter((_, j) => j !== i))}><DeleteOutlineIcon /></IconButton>}
                >
                  <ListItemText primary={line.name} secondary={line.variantLabel} sx={{ flex: '1 1 180px' }} />
                  <QuantityField
                    size="small"
                    label="Etiquetas"
                    value={line.copies}
                    onChange={(v) => setLines(lines.map((x, j) => (j === i ? { ...x, copies: Math.min(MAX_COPIES, Math.max(1, v ?? 1)) } : x)))}
                    sx={{ width: 120 }}
                  />
                </ListItem>
              ))}
            </List>
          </Card>
        )}

        {error && <Alert severity="error">{error}</Alert>}
      </Stack>

      <StickyActionBar>
        <Typography variant="body2" color="text.secondary" sx={{ mr: 'auto' }}>
          {total === 0 ? 'Nenhuma etiqueta' : `${total} etiqueta${total > 1 ? 's' : ''}${layout === 'A4Sheet' ? ` · ${Math.ceil(total / 30)} folha${total > 30 ? 's' : ''}` : ''}`}
        </Typography>
        <Button variant="contained" startIcon={<PrintIcon />} onClick={print} disabled={lines.length === 0 || busy}>Gerar PDF</Button>
      </StickyActionBar>
    </PageContainer>
  );
}

/** Escolha do item (busca ou câmera), variação e quantidade de etiquetas. */
function AddLine({ onAdd }: { onAdd: (line: LabelLine) => void }) {
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [variantId, setVariantId] = useState('');
  const [copies, setCopies] = useState<number | null>(1);
  const item = okData(useGetCatalogItem(picked?.id ?? '', { query: { enabled: !!picked } }).data);
  const variants = item?.variants.filter((v) => v.isActive) ?? [];

  const add = () => {
    if (!picked || !copies) return;
    const variant = variants.find((v) => v.id === variantId);
    onAdd({ itemId: picked.id, name: picked.name, variantId: variant?.id ?? null, variantLabel: variant?.label, copies: Math.min(MAX_COPIES, copies) });
    setPicked(null);
    setVariantId('');
    setCopies(1);
  };

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">Itens</Typography>
      <ItemPicker value={picked} onChange={(v) => { setPicked(v); setVariantId(''); }} label="Buscar item ou ler o código" />
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
        {variants.length > 0 && (
          <TextField select size="small" label="Variação" value={variantId} onChange={(e) => setVariantId(e.target.value)} sx={{ minWidth: 200 }}>
            <MenuItem value="">Item (sem variação)</MenuItem>
            {variants.map((v) => <MenuItem key={v.id} value={v.id}>{v.label}</MenuItem>)}
          </TextField>
        )}
        <QuantityField size="small" label="Etiquetas" value={copies} onChange={setCopies} sx={{ width: { sm: 120 } }} />
        <Button startIcon={<AddIcon />} onClick={add} disabled={!picked || !copies}>Adicionar</Button>
      </Stack>
    </Stack>
  );
}
