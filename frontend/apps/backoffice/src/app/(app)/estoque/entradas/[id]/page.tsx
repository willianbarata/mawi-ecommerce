'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { ApiError, changePurchaseEntryStatus, linkPurchaseEntryLine, okData, useGetPurchaseEntry, type EntryLineDto } from '@mawi/api-client';
import { LoadingSkeleton, PageContainer, PageHeader, QuantityField, StatusChip, StickyActionBar } from '@mawi/ui';
import { formatDate, formatMoney, formatQuantity } from '@mawi/utils';
import { useParams, useRouter } from 'next/navigation';
import { useState } from 'react';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { ENTRY_STATUS } from '@/features/inventory/labels';

/** Conferência da entrada: vincular itens da nota ao catálogo (memorizado por fornecedor) e lançar no estoque. */
export default function EntradaPage() {
  const { id } = useParams<{ id: string }>();
  const router = useRouter();
  const query = useGetPurchaseEntry(id);
  const entry = okData(query.data);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (!entry) return <PageContainer><LoadingSkeleton /></PageContainer>;
  const draft = entry.status === 'Draft';

  const change = async (action: 'post' | 'cancel') => {
    setBusy(true);
    setError(null);
    try {
      await changePurchaseEntryStatus(id, action);
      await query.refetch();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível concluir.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <PageContainer maxWidth="md">
      <PageHeader
        title={entry.supplierName ?? 'Entrada de mercadoria'}
        subtitle={[entry.invoiceNumber && `NF ${entry.invoiceNumber}${entry.invoiceSeries ? `/${entry.invoiceSeries}` : ''}`, entry.issuedAt && formatDate(entry.issuedAt)].filter(Boolean).join(' · ') || undefined}
        onBack={() => router.push('/estoque/entradas')}
        actions={<StatusChip label={ENTRY_STATUS[entry.status]?.label ?? entry.status} tone={ENTRY_STATUS[entry.status]?.tone ?? 'neutral'} />}
      />
      <Stack spacing={2} sx={{ pb: 10 }}>
        {draft && entry.unlinkedLines > 0 && (
          <Alert severity="info">{entry.unlinkedLines} {entry.unlinkedLines === 1 ? 'item precisa' : 'itens precisam'} de vínculo com o catálogo. Na próxima nota deste fornecedor o vínculo é automático.</Alert>
        )}
        {draft && entry.unlinkedLines === 0 && <Alert severity="success">Todos os itens vinculados. Confira e lance no estoque.</Alert>}
        {error && <Alert severity="error">{error}</Alert>}
        {entry.lines.map((line) => <LineCard key={line.id} entryId={entry.id} line={line} editable={draft} onLinked={() => query.refetch()} />)}
        <Card>
          <CardContent>
            <Stack spacing={0.5}>
              <Row label="Produtos" value={formatMoney(entry.productsTotal)} />
              <Row label="Frete e seguro" value={formatMoney(entry.freight)} />
              <Row label="Outras despesas (IPI, ST...)" value={formatMoney(entry.otherCosts)} />
              <Row label="Total da nota" value={formatMoney(entry.total)} strong />
            </Stack>
            <Typography variant="caption" color="text.secondary">Frete e despesas são rateados no custo dos itens pelo valor de cada um.</Typography>
          </CardContent>
        </Card>
      </Stack>
      {draft && (
        <StickyActionBar>
          <Button color="error" onClick={() => change('cancel')} disabled={busy}>Cancelar entrada</Button>
          <Button variant="contained" onClick={() => change('post')} disabled={busy || entry.unlinkedLines > 0}>Lançar no estoque</Button>
        </StickyActionBar>
      )}
    </PageContainer>
  );
}

function Row({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <Stack direction="row">
      <Typography sx={{ flex: 1, fontWeight: strong ? 600 : undefined }}>{label}</Typography>
      <Typography sx={{ fontWeight: strong ? 600 : undefined }}>{value}</Typography>
    </Stack>
  );
}

function LineCard({ entryId, line, editable, onLinked }: { entryId: string; line: EntryLineDto; editable: boolean; onLinked: () => void }) {
  const [item, setItem] = useState<PickedItem | null>(null);
  const [factor, setFactor] = useState<number | null>(line.factor);
  const [editing, setEditing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const linked = !!line.itemId;

  const link = async () => {
    if (!item) return;
    setError(null);
    try {
      await linkPurchaseEntryLine(entryId, line.id, { itemId: item.id, variantId: null, factor: factor ?? 1, remember: true });
      setEditing(false);
      onLinked();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível vincular.');
    }
  };

  return (
    <Card variant="outlined" sx={{ borderColor: linked ? undefined : 'warning.main' }}>
      <CardContent>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start' }}>
          <Stack sx={{ flex: 1 }}>
            <Typography variant="subtitle2">{line.description}</Typography>
            <Typography variant="body2" color="text.secondary">
              {[line.supplierCode && `cód. ${line.supplierCode}`, line.barcode, line.ncm && `NCM ${line.ncm}`, line.lotNumber && `lote ${line.lotNumber}`, line.lotExpiresOn && `vence ${formatDate(line.lotExpiresOn)}`].filter(Boolean).join(' · ')}
            </Typography>
            <Typography variant="body2">
              {formatQuantity(line.quantity, line.unit ?? undefined)} × {formatMoney(line.unitCost)} = {formatMoney(line.total)}
              {linked && ` · custo de entrada ${formatMoney(line.landedUnitCost)}${line.factor !== 1 ? ` (×${line.factor} por ${line.unit ?? 'un.'})` : ''}`}
            </Typography>
          </Stack>
          {linked ? <Chip size="small" color="success" label={line.autoLinked ? 'Vinculado automaticamente' : 'Vinculado'} /> : <Chip size="small" color="warning" label="Sem vínculo" />}
        </Stack>
        {editable && (!linked || editing) && (
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mt: 1.5 }}>
            <Stack sx={{ flex: 2 }}><ItemPicker value={item} onChange={setItem} label="Item do catálogo" /></Stack>
            <Stack sx={{ flex: 1 }}><QuantityField label={`Unidades por ${line.unit ?? 'item'}`} value={factor} onChange={setFactor} decimals={3} /></Stack>
            <Button variant="contained" onClick={link} disabled={!item}>Vincular</Button>
          </Stack>
        )}
        {editable && linked && !editing && <Button size="small" sx={{ mt: 1 }} onClick={() => setEditing(true)}>Trocar item</Button>}
        {error && <Alert severity="error" sx={{ mt: 1 }}>{error}</Alert>}
      </CardContent>
    </Card>
  );
}
