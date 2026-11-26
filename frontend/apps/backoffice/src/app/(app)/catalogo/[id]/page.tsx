'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import MenuItem from '@mui/material/MenuItem';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import Tab from '@mui/material/Tab';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  ApiError,
  createCatalogItem,
  generateVariantGrid,
  getGetCatalogItemQueryKey,
  okData,
  setCatalogItemStatus,
  updateCatalogItem,
  updateVariant,
  useGetCatalogItem,
  useListCategories,
  type KitComponentDto,
  type SaveItemCommand,
  type VehicleApplicationDto,
} from '@orbe/api-client';
import { LoadingSkeleton, MoneyField, PageContainer, PageHeader, StatusChip, StickyActionBar } from '@orbe/ui';
import { formatDateTime, formatMoney } from '@orbe/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useParams, useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { ImagesTab, type FormImage } from '@/features/catalog/ImagesTab';
import { KitComponentsSection, ModifierGroupsSection } from '@/features/catalog/ModifiersTab';
import { CHANNELS, ITEM_TYPES, ORIGINS, UNITS, marginPercent } from '@/features/catalog/labels';

type Form = {
  type: string;
  name: string;
  sku: string;
  unit: string;
  categoryId: string;
  shortDescription: string;
  description: string;
  price: number;
  costPrice: number | null;
  compareAtPrice: number | null;
  fractional: boolean;
  trackStock: boolean;
  channels: string[];
  barcodes: string;
  crossReferences: string;
  ncm: string;
  cest: string;
  cfop: string;
  origin: number;
  taxCode: string;
  serviceCode: string;
  duration: number;
  bufferAfter: number;
  vehicles: VehicleApplicationDto[];
  images: FormImage[];
  modifierGroupIds: string[];
  kitComponents: KitComponentDto[];
};

const EMPTY: Form = {
  type: 'Product', name: '', sku: '', unit: 'UN', categoryId: '', shortDescription: '', description: '', price: 0, costPrice: null, compareAtPrice: null,
  fractional: false, trackStock: true, channels: ['pos', 'ecommerce', 'menu'], barcodes: '', crossReferences: '', ncm: '', cest: '', cfop: '', origin: 0,
  taxCode: '', serviceCode: '', duration: 30, bufferAfter: 0, vehicles: [], images: [], modifierGroupIds: [], kitComponents: [],
};

const list = (text: string) => text.split(/[\n,;]/).map((s) => s.trim()).filter(Boolean);

/** Formulário do item em abas (docs/20 §20.4): Geral, Preços, Variações, Complementos/Kit, Fiscal, Canais, Códigos e Imagens. */
export default function ItemPage() {
  const { id } = useParams<{ id: string }>();
  const isNew = id === 'novo';
  const router = useRouter();
  const queryClient = useQueryClient();
  const query = useGetCatalogItem(id, { query: { enabled: !isNew } });
  const item = okData(query.data);
  const categories = okData(useListCategories().data) ?? [];
  const [tab, setTab] = useState(0);
  const [form, setForm] = useState<Form>(EMPTY);
  const [error, setError] = useState<string | null>(null);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [toast, setToast] = useState<string | null>(null);
  const set = (patch: Partial<Form>) => setForm((f) => ({ ...f, ...patch }));

  useEffect(() => {
    if (!item) return;
    setForm({
      type: item.type, name: item.name, sku: item.sku ?? '', unit: item.unit, categoryId: item.categoryId ?? '', shortDescription: item.shortDescription ?? '',
      description: item.description ?? '', price: item.price, costPrice: item.costPrice ?? null, compareAtPrice: item.compareAtPrice ?? null,
      fractional: item.fractional, trackStock: item.trackStock, channels: item.channels, barcodes: item.barcodes.join('\n'), crossReferences: item.crossReferences.join('\n'),
      ncm: item.fiscal.ncm ?? '', cest: item.fiscal.cest ?? '', cfop: item.fiscal.cfop ?? '', origin: item.fiscal.origin, taxCode: item.fiscal.taxCode ?? '',
      serviceCode: item.fiscal.serviceCode ?? '', duration: item.service?.durationMinutes ?? 30, bufferAfter: item.service?.bufferAfterMinutes ?? 0, vehicles: item.vehicleApplications,
      images: (item.gallery ?? []).map((g) => ({ ref: g.ref, url: g.medium ?? g.thumb ?? '' })),
      modifierGroupIds: item.modifierGroupIds, kitComponents: item.kitComponents,
    });
  }, [item]);

  const save = async () => {
    setError(null);
    setFieldErrors({});
    const body: SaveItemCommand = {
      id: null, type: form.type, name: form.name, sku: form.sku || null, unit: form.unit, price: form.price, costPrice: form.costPrice, compareAtPrice: form.compareAtPrice,
      categoryId: form.categoryId || null, shortDescription: form.shortDescription || null, description: form.description || null, fractional: form.fractional,
      trackStock: form.trackStock, channels: form.channels, images: form.images.map((i) => i.ref), barcodes: list(form.barcodes), crossReferences: list(form.crossReferences), vehicleApplications: form.vehicles,
      fiscal: { ncm: form.ncm || null, cest: form.cest || null, cfop: form.cfop || null, origin: form.origin, taxCode: form.taxCode || null, serviceCode: form.serviceCode || null, cbsIbsClass: null },
      modifierGroupIds: form.modifierGroupIds,
      kitComponents: form.type === 'Kit' ? form.kitComponents : undefined,
      service: form.type === 'Service' ? { durationMinutes: form.duration, bufferBeforeMinutes: 0, bufferAfterMinutes: form.bufferAfter, requiresDeposit: false, returnInDays: null } : undefined,
    };
    try {
      if (isNew) {
        const created = okData(await createCatalogItem(body));
        setToast('Item criado.');
        router.replace(`/catalogo/${created}`);
      } else {
        await updateCatalogItem(id, body);
        await queryClient.invalidateQueries({ queryKey: getGetCatalogItemQueryKey(id) });
        setToast('Alterações salvas.');
      }
    } catch (e) {
      if (e instanceof ApiError) {
        setFieldErrors(e.fieldErrors);
        setError(e.message);
      } else setError('Não foi possível salvar.');
    }
  };

  if (!isNew && query.isLoading) return <PageContainer><LoadingSkeleton /></PageContainer>;

  const margin = marginPercent(form.price, form.costPrice);

  return (
    <PageContainer maxWidth="md">
      <PageHeader
        title={isNew ? 'Novo item' : form.name}
        subtitle={isNew ? undefined : `${ITEM_TYPES[form.type]} · ${form.sku || 'sem SKU'}`}
        onBack={() => router.push('/catalogo')}
        actions={!isNew && item && (
          <StatusChip label={item.status === 'Active' ? 'Ativo' : 'Inativo'} tone={item.status === 'Active' ? 'success' : 'neutral'} />
        )}
      />
      <Tabs value={tab} onChange={(_, v) => setTab(v)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}>
        <Tab label="Geral" />
        <Tab label="Preços" />
        <Tab label="Variações" disabled={isNew || form.type === 'Service' || form.type === 'Kit'} />
        <Tab label="Fiscal" />
        <Tab label="Canais" />
        <Tab label="Códigos" />
        <Tab label="Imagens" />
        <Tab label={form.type === 'Kit' ? 'Kit e complementos' : 'Complementos'} disabled={form.type === 'Ingredient'} />
      </Tabs>

      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      {tab === 0 && (
        <Stack spacing={2}>
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 4 }}>
              <TextField select label="Tipo" value={form.type} disabled={!isNew} onChange={(e) => set({ type: e.target.value, trackStock: e.target.value !== 'Service' })}>
                {Object.entries(ITEM_TYPES).map(([v, l]) => <MenuItem key={v} value={v}>{l}</MenuItem>)}
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, sm: 8 }}>
              <TextField label="Nome" value={form.name} onChange={(e) => set({ name: e.target.value })} required error={!!fieldErrors.name} helperText={fieldErrors.name} />
            </Grid>
            <Grid size={{ xs: 6, sm: 4 }}><TextField label="SKU / código" value={form.sku} onChange={(e) => set({ sku: e.target.value.toUpperCase() })} /></Grid>
            <Grid size={{ xs: 6, sm: 4 }}>
              <TextField select label="Unidade" value={form.unit} onChange={(e) => set({ unit: e.target.value, fractional: ['KG', 'G', 'L', 'ML', 'M', 'M2', 'M3', 'HR'].includes(e.target.value) })}>
                {Object.entries(UNITS).map(([v, l]) => <MenuItem key={v} value={v}>{v} — {l}</MenuItem>)}
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              <TextField select label="Categoria" value={form.categoryId} onChange={(e) => set({ categoryId: e.target.value })}>
                <MenuItem value="">Sem categoria</MenuItem>
                {categories.map((c) => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}
              </TextField>
            </Grid>
          </Grid>
          <TextField label="Descrição curta" value={form.shortDescription} onChange={(e) => set({ shortDescription: e.target.value })} helperText="Aparece na vitrine e no cardápio." />
          <TextField label="Descrição completa" value={form.description} onChange={(e) => set({ description: e.target.value })} multiline minRows={3} />
          <Stack direction="row" spacing={2} sx={{ flexWrap: 'wrap' }}>
            <FormControlLabel control={<Switch checked={form.fractional} onChange={(e) => set({ fractional: e.target.checked })} />} label="Vende fracionado (peso/medida)" />
            {form.type !== 'Service' && <FormControlLabel control={<Switch checked={form.trackStock} onChange={(e) => set({ trackStock: e.target.checked })} />} label="Controla estoque" />}
          </Stack>
          {form.type === 'Service' && (
            <Grid container spacing={2}>
              <Grid size={6}><TextField type="number" label="Duração (min)" value={form.duration} onChange={(e) => set({ duration: Number(e.target.value) })} /></Grid>
              <Grid size={6}><TextField type="number" label="Intervalo depois (min)" value={form.bufferAfter} onChange={(e) => set({ bufferAfter: Number(e.target.value) })} /></Grid>
            </Grid>
          )}
        </Stack>
      )}

      {tab === 1 && (
        <Stack spacing={2}>
          <MoneyField label="Preço de venda" value={form.price} onChange={(v) => set({ price: v })} />
          <MoneyField label="Custo" value={form.costPrice ?? 0} onChange={(v) => set({ costPrice: v || null })} helperText={margin !== null ? `Margem: ${margin.toLocaleString('pt-BR')}%` : 'Informe o custo para ver a margem.'} />
          <MoneyField label="Preço &quot;de&quot; (promoção na vitrine)" value={form.compareAtPrice ?? 0} onChange={(v) => set({ compareAtPrice: v || null })} />
          {item && item.priceHistory.length > 0 && (
            <Box>
              <Typography variant="subtitle2" gutterBottom>Histórico de preços</Typography>
              {item.priceHistory.map((p, i) => (
                <Typography key={i} variant="body2" color="text.secondary">
                  {formatDateTime(p.at)} — {formatMoney(p.from)} → {formatMoney(p.to)}
                </Typography>
              ))}
            </Box>
          )}
        </Stack>
      )}

      {tab === 2 && item && <VariantsTab itemId={id} variants={item.variants} onChanged={() => queryClient.invalidateQueries({ queryKey: getGetCatalogItemQueryKey(id) })} />}

      {tab === 3 && (
        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 4 }}><TextField label="NCM" value={form.ncm} onChange={(e) => set({ ncm: e.target.value })} error={!!fieldErrors.ncm} helperText="8 dígitos" slotProps={{ htmlInput: { inputMode: 'numeric' } }} /></Grid>
          <Grid size={{ xs: 6, sm: 4 }}><TextField label="CEST" value={form.cest} onChange={(e) => set({ cest: e.target.value })} slotProps={{ htmlInput: { inputMode: 'numeric' } }} /></Grid>
          <Grid size={{ xs: 6, sm: 4 }}><TextField label="CFOP padrão" value={form.cfop} onChange={(e) => set({ cfop: e.target.value })} slotProps={{ htmlInput: { inputMode: 'numeric' } }} /></Grid>
          <Grid size={{ xs: 12, sm: 8 }}>
            <TextField select label="Origem" value={form.origin} onChange={(e) => set({ origin: Number(e.target.value) })}>
              {ORIGINS.map((o, i) => <MenuItem key={o} value={i}>{o}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 4 }}><TextField label="CST/CSOSN" value={form.taxCode} onChange={(e) => set({ taxCode: e.target.value })} /></Grid>
          {form.type === 'Service' && <Grid size={12}><TextField label="Código do serviço (LC 116)" value={form.serviceCode} onChange={(e) => set({ serviceCode: e.target.value })} /></Grid>}
          <Grid size={12}><Alert severity="info">As regras de imposto (inclusive CBS/IBS da reforma tributária) chegam com o módulo Fiscal (F6).</Alert></Grid>
        </Grid>
      )}

      {tab === 4 && (
        <Stack>
          {Object.entries(CHANNELS).map(([value, label]) => (
            <FormControlLabel
              key={value}
              label={label}
              control={<Switch checked={form.channels.includes(value)} onChange={(e) => set({ channels: e.target.checked ? [...form.channels, value] : form.channels.filter((c) => c !== value) })} />}
            />
          ))}
        </Stack>
      )}

      {tab === 7 && (
        <Stack spacing={3}>
          {form.type === 'Kit' && <KitComponentsSection itemId={isNew ? null : id} value={form.kitComponents} onChange={(kitComponents) => set({ kitComponents })} />}
          <ModifierGroupsSection value={form.modifierGroupIds} onChange={(modifierGroupIds) => set({ modifierGroupIds })} />
        </Stack>
      )}

      {tab === 6 && <ImagesTab images={form.images} onChange={(images) => set({ images })} />}
      {tab === 5 && (
        <Stack spacing={2}>
          <TextField label="Códigos de barras (um por linha)" value={form.barcodes} onChange={(e) => set({ barcodes: e.target.value })} multiline minRows={2} />
          <TextField label="Códigos OEM / fabricante / similares (um por linha)" value={form.crossReferences} onChange={(e) => set({ crossReferences: e.target.value })} multiline minRows={2} />
          <Typography variant="subtitle2">Aplicação veicular</Typography>
          {form.vehicles.map((v, i) => (
            <Chip key={i} label={`${v.make} ${v.model} ${v.yearFrom ?? ''}–${v.yearTo ?? ''} ${v.engine ?? ''}`} onDelete={() => set({ vehicles: form.vehicles.filter((_, j) => j !== i) })} sx={{ alignSelf: 'flex-start' }} />
          ))}
          <VehicleForm onAdd={(v) => set({ vehicles: [...form.vehicles, v] })} />
        </Stack>
      )}

      <StickyActionBar>
        {!isNew && item && (
          <Button color={item.status === 'Active' ? 'error' : 'primary'} sx={{ mr: 'auto' }}
            onClick={async () => { await setCatalogItemStatus(id, item.status === 'Active' ? 'deactivate' : 'activate'); await queryClient.invalidateQueries({ queryKey: getGetCatalogItemQueryKey(id) }); }}>
            {item.status === 'Active' ? 'Inativar' : 'Reativar'}
          </Button>
        )}
        {!isNew && <Button onClick={() => router.push(`/catalogo/etiquetas?item=${id}`)}>Etiquetas</Button>}
        <Button variant="contained" onClick={save} disabled={!form.name}>Salvar</Button>
      </StickyActionBar>
      <Snackbar open={!!toast} autoHideDuration={3000} onClose={() => setToast(null)} message={toast} />
    </PageContainer>
  );
}

function VehicleForm({ onAdd }: { onAdd: (v: VehicleApplicationDto) => void }) {
  const [v, setV] = useState({ make: '', model: '', yearFrom: '', yearTo: '', engine: '' });
  return (
    <Grid container spacing={1}>
      <Grid size={{ xs: 6, sm: 3 }}><TextField size="small" label="Marca" value={v.make} onChange={(e) => setV({ ...v, make: e.target.value })} /></Grid>
      <Grid size={{ xs: 6, sm: 3 }}><TextField size="small" label="Modelo" value={v.model} onChange={(e) => setV({ ...v, model: e.target.value })} /></Grid>
      <Grid size={{ xs: 4, sm: 2 }}><TextField size="small" label="Ano de" value={v.yearFrom} onChange={(e) => setV({ ...v, yearFrom: e.target.value })} slotProps={{ htmlInput: { inputMode: 'numeric' } }} /></Grid>
      <Grid size={{ xs: 4, sm: 2 }}><TextField size="small" label="Até" value={v.yearTo} onChange={(e) => setV({ ...v, yearTo: e.target.value })} slotProps={{ htmlInput: { inputMode: 'numeric' } }} /></Grid>
      <Grid size={{ xs: 4, sm: 2 }}>
        <Button fullWidth disabled={!v.make || !v.model} onClick={() => {
          onAdd({ make: v.make, model: v.model, yearFrom: v.yearFrom ? Number(v.yearFrom) : null, yearTo: v.yearTo ? Number(v.yearTo) : null, engine: v.engine || null });
          setV({ make: '', model: '', yearFrom: '', yearTo: '', engine: '' });
        }}>Adicionar</Button>
      </Grid>
    </Grid>
  );
}

function VariantsTab({ itemId, variants, onChanged }: { itemId: string; variants: { id: string; label: string; sku?: string | null; barcode?: string | null; price?: number | null; isActive: boolean }[]; onChanged: () => void }) {
  const [attributes, setAttributes] = useState([{ attribute: 'Tamanho', values: 'P, M, G' }, { attribute: 'Cor', values: '' }]);
  const [error, setError] = useState<string | null>(null);

  const generate = async () => {
    setError(null);
    try {
      await generateVariantGrid(itemId, { attributes: attributes.filter((a) => a.attribute && a.values).map((a) => ({ attribute: a.attribute, values: list(a.values) })) });
      onChanged();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível gerar a grade.');
    }
  };

  return (
    <Stack spacing={2}>
      <Typography variant="body2" color="text.secondary">Informe os atributos e valores separados por vírgula. Ex.: Tamanho = P, M, G · Cor = Azul, Preto.</Typography>
      {attributes.map((a, i) => (
        <Grid key={i} container spacing={1}>
          <Grid size={4}><TextField size="small" label="Atributo" value={a.attribute} onChange={(e) => setAttributes(attributes.map((x, j) => (j === i ? { ...x, attribute: e.target.value } : x)))} /></Grid>
          <Grid size={8}><TextField size="small" label="Valores" value={a.values} onChange={(e) => setAttributes(attributes.map((x, j) => (j === i ? { ...x, values: e.target.value } : x)))} /></Grid>
        </Grid>
      ))}
      {error && <Alert severity="error">{error}</Alert>}
      <Button variant="outlined" onClick={generate} sx={{ alignSelf: 'flex-start' }}>Gerar grade</Button>
      {variants.length > 0 && (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow><TableCell>Variação</TableCell><TableCell>SKU</TableCell><TableCell>Código de barras</TableCell><TableCell>Preço próprio</TableCell></TableRow>
            </TableHead>
            <TableBody>
              {variants.map((v) => (
                <VariantRow key={v.id} itemId={itemId} variant={v} onSaved={onChanged} />
              ))}
            </TableBody>
          </Table>
        </Box>
      )}
    </Stack>
  );
}

function VariantRow({ itemId, variant, onSaved }: { itemId: string; variant: { id: string; label: string; sku?: string | null; barcode?: string | null; price?: number | null; isActive: boolean }; onSaved: () => void }) {
  const [barcode, setBarcode] = useState(variant.barcode ?? '');
  const [price, setPrice] = useState<number | null>(variant.price ?? null);
  const save = async () => {
    await updateVariant(itemId, variant.id, { sku: variant.sku ?? null, barcode: barcode || null, price, isActive: variant.isActive });
    onSaved();
  };
  return (
    <TableRow>
      <TableCell>{variant.label}</TableCell>
      <TableCell>{variant.sku}</TableCell>
      <TableCell><TextField size="small" value={barcode} onChange={(e) => setBarcode(e.target.value)} onBlur={save} /></TableCell>
      <TableCell sx={{ minWidth: 140 }}><MoneyField size="small" value={price ?? 0} onChange={(v) => setPrice(v || null)} onBlur={save} /></TableCell>
    </TableRow>
  );
}
