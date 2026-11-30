'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import {
  ApiError,
  addCustomerAddress,
  addCustomerAsset,
  anonymizeCustomer,
  getGetCustomerQueryKey,
  getGetCustomerStoreCreditQueryKey,
  lookupCep,
  mergeCustomers,
  okData,
  recordCustomerConsent,
  removeCustomerAddress,
  updateCustomer,
  useFindCustomerDuplicates,
  useGetCustomer,
  useGetMeContext,
  useGetCustomerStoreCredit,
  useListAssetTypes,
  type CustomerDto,
} from '@orbe/api-client';
import { AddressForm, ConfirmLikeButton, CpfCnpjField, LoadingSkeleton, PageContainer, PageHeader, PhoneField, StatusChip, StickyActionBar, emptyAddress, type AddressValue } from '@/features/customers/ui';
import { formatCep, formatCpfCnpj, formatDateTime, formatMoney, formatPhone, whatsappLink } from '@orbe/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useParams, useRouter } from 'next/navigation';
import { useEffect, useMemo, useState } from 'react';
import { Customer360 } from '@/features/crm/Customer360';
import { can } from '@/lib/permissions';

/** Espelha Organization.CustomFieldType (serializado como número). */
const FieldType = { Text: 0, Number: 1, Date: 2, Select: 3 } as const;

const CONSENTS: Record<string, string> = {
  marketing_whatsapp: 'Ofertas por WhatsApp',
  marketing_email: 'Ofertas por e-mail',
  marketing_sms: 'Ofertas por SMS',
  health_data: 'Uso de dados de saúde (ficha/anamnese)',
};

/** Ficha do cliente (docs/20 §20.6): dados, endereços, itens do cliente (ativos), consentimentos e LGPD. */
export default function ClientePage() {
  const { id } = useParams<{ id: string }>();
  const t = useTranslations();
  const router = useRouter();
  const queryClient = useQueryClient();
  const query = useGetCustomer(id);
  const customer = okData(query.data);
  const creditQuery = useGetCustomerStoreCredit(id);
  const credit = okData(creditQuery.data);
  const [tab, setTab] = useState(0);
  const canCrm = can(okData(useGetMeContext().data)?.permissions ?? [], 'crm.crm.read');
  const [toast, setToast] = useState<string | null>(null);
  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: getGetCustomerQueryKey(id) });
    queryClient.invalidateQueries({ queryKey: getGetCustomerStoreCreditQueryKey(id) });
  };

  if (query.isLoading || !customer) return <PageContainer><LoadingSkeleton /></PageContainer>;

  const readOnly = customer.status === 'Merged' || customer.status === 'Anonymized';

  return (
    <PageContainer maxWidth="md">
      <PageHeader
        title={customer.name}
        subtitle={[customer.phone && formatPhone(customer.phone), customer.document && formatCpfCnpj(customer.document)].filter(Boolean).join(' · ') || undefined}
        onBack={() => router.push('/clientes')}
        actions={
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            {credit && credit.balance > 0 && (
              <Chip color="success" size="small" label={`Crédito: ${formatMoney(credit.balance)}`} />
            )}
            {customer.phone && (
              <IconButton aria-label="Conversar no WhatsApp" href={whatsappLink(customer.phone.slice(2))} target="_blank" rel="noopener" color="success">
                <WhatsAppIcon />
              </IconButton>
            )}
          </Stack>
        }
      />
      {customer.status === 'Merged' && <Alert severity="info" sx={{ mb: 2 }} action={<Button onClick={() => router.push(`/clientes/${customer.mergedIntoId}`)}>Abrir</Button>}>Este cadastro foi mesclado em outro.</Alert>}
      {customer.status === 'Anonymized' && <Alert severity="warning" sx={{ mb: 2 }}>Dados anonimizados a pedido do titular (LGPD).</Alert>}
      <Tabs value={tab} onChange={(_, v) => setTab(v)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}>
        <Tab label="Dados" />
        <Tab label="Endereços" />
        <Tab label={t('nav.customers') === 'Pacientes' ? 'Dependentes' : 'Itens do cliente'} />
        <Tab label="Privacidade" />
        <Tab label="Crédito da loja" />
        {canCrm && <Tab label={t('crm.tab360')} />}
      </Tabs>
      {tab === 0 && <ProfileTab customer={customer} readOnly={readOnly} onSaved={async () => { await refresh(); setToast('Dados salvos.'); }} />}
      {tab === 1 && <AddressesTab customer={customer} readOnly={readOnly} onChanged={refresh} />}
      {tab === 2 && <AssetsTab customer={customer} readOnly={readOnly} onChanged={refresh} />}
      {tab === 3 && <PrivacyTab customer={customer} readOnly={readOnly} onChanged={refresh} onMerged={() => setToast('Cadastros mesclados.')} />}
      {tab === 4 && <StoreCreditTab customerId={customer.id} />}
      {tab === 5 && canCrm && <Customer360 customerId={customer.id} />}
      <Snackbar open={!!toast} autoHideDuration={3000} onClose={() => setToast(null)} message={toast} />
    </PageContainer>
  );
}

function ProfileTab({ customer, readOnly, onSaved }: { customer: CustomerDto; readOnly: boolean; onSaved: () => void }) {
  const [form, setForm] = useState({ name: '', nickname: '', document: '', phone: '', email: '', birthDate: '', notes: '', tags: '', creditLimit: '' });
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    setForm({
      name: customer.name, nickname: customer.nickname ?? '', document: customer.document ?? '', phone: customer.phone?.replace(/^55/, '') ?? '', email: customer.email ?? '',
      birthDate: customer.birthDate ?? '', notes: customer.notes ?? '', tags: customer.tags.join(', '), creditLimit: customer.creditLimit?.toString() ?? '',
    });
  }, [customer]);
  const set = (patch: Partial<typeof form>) => setForm((f) => ({ ...f, ...patch }));

  const save = async () => {
    setError(null);
    try {
      await updateCustomer(customer.id, {
        id: customer.id, type: customer.type, name: form.name, nickname: form.nickname || null, document: form.document || null, phone: form.phone || null, email: form.email || null,
        birthDate: form.birthDate || null, notes: form.notes || null, tags: form.tags.split(',').map((x) => x.trim()).filter(Boolean),
        creditLimit: form.creditLimit ? Number(form.creditLimit.replace(',', '.')) : null, allowDuplicate: true,
      });
      onSaved();
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar.');
    }
  };

  return (
    <Stack spacing={2}>
      {error && <Alert severity="error">{error}</Alert>}
      <Grid container spacing={2}>
        <Grid size={{ xs: 12, sm: 8 }}><TextField label="Nome" value={form.name} onChange={(e) => set({ name: e.target.value })} disabled={readOnly} /></Grid>
        <Grid size={{ xs: 12, sm: 4 }}><TextField label="Apelido" value={form.nickname} onChange={(e) => set({ nickname: e.target.value })} disabled={readOnly} /></Grid>
        <Grid size={{ xs: 12, sm: 6 }}><PhoneField value={form.phone} onChange={(v) => set({ phone: v })} disabled={readOnly} /></Grid>
        <Grid size={{ xs: 12, sm: 6 }}><CpfCnpjField value={form.document} onChange={(v) => set({ document: v })} disabled={readOnly} /></Grid>
        <Grid size={{ xs: 12, sm: 6 }}><TextField label="E-mail" value={form.email} onChange={(e) => set({ email: e.target.value })} disabled={readOnly} /></Grid>
        <Grid size={{ xs: 12, sm: 6 }}><TextField label="Nascimento" type="date" value={form.birthDate} onChange={(e) => set({ birthDate: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} disabled={readOnly} /></Grid>
        <Grid size={{ xs: 12, sm: 6 }}><TextField label="Etiquetas (separe por vírgula)" value={form.tags} onChange={(e) => set({ tags: e.target.value })} disabled={readOnly} /></Grid>
        <Grid size={{ xs: 12, sm: 6 }}><TextField label="Limite de crédito (fiado)" value={form.creditLimit} onChange={(e) => set({ creditLimit: e.target.value })} slotProps={{ htmlInput: { inputMode: 'decimal' } }} disabled={readOnly} /></Grid>
        <Grid size={12}><TextField label="Observações" value={form.notes} onChange={(e) => set({ notes: e.target.value })} multiline minRows={2} disabled={readOnly} /></Grid>
      </Grid>
      {!readOnly && <StickyActionBar><Button variant="contained" onClick={save}>Salvar</Button></StickyActionBar>}
    </Stack>
  );
}

function AddressesTab({ customer, readOnly, onChanged }: { customer: CustomerDto; readOnly: boolean; onChanged: () => void }) {
  const [address, setAddress] = useState<AddressValue>(emptyAddress);
  const [label, setLabel] = useState('Casa');
  const [error, setError] = useState<string | null>(null);

  const add = async () => {
    setError(null);
    try {
      await addCustomerAddress(customer.id, { label, isDefault: customer.addresses.length === 0, address: { ...address, complement: address.complement || null, reference: address.reference || null } });
      setAddress(emptyAddress);
      onChanged();
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Endereço inválido.');
    }
  };

  return (
    <Stack spacing={2}>
      {customer.addresses.map((a) => (
        <Card key={a.id}>
          <CardContent sx={{ display: 'flex', gap: 1, alignItems: 'center' }}>
            <Stack sx={{ flex: 1 }}>
              <Typography variant="subtitle2">{a.label} {a.isDefault && <Chip size="small" label="Padrão" sx={{ ml: 1 }} />}</Typography>
              <Typography variant="body2" color="text.secondary">
                {a.address.street}, {a.address.number}{a.address.complement ? ` — ${a.address.complement}` : ''} · {a.address.district}, {a.address.city}/{a.address.state} · {formatCep(a.address.zipCode)}
              </Typography>
            </Stack>
            {!readOnly && <IconButton aria-label="Remover endereço" onClick={async () => { await removeCustomerAddress(customer.id, a.id); onChanged(); }}><DeleteOutlineIcon /></IconButton>}
          </CardContent>
        </Card>
      ))}
      {!readOnly && (
        <Card>
          <CardContent>
            <Stack spacing={2}>
              <Typography variant="subtitle2">Novo endereço</Typography>
              <TextField select label="Tipo" value={label} onChange={(e) => setLabel(e.target.value)}>
                {['Casa', 'Trabalho', 'Entrega', 'Cobrança', 'Outro'].map((l) => <MenuItem key={l} value={l}>{l}</MenuItem>)}
              </TextField>
              <AddressForm value={address} onChange={setAddress} lookup={async (cep) => { try { const r = okData(await lookupCep(cep)); return r ? { street: r.street, district: r.district, city: r.city, state: r.state } : null; } catch { return null; } }} />
              {error && <Alert severity="error">{error}</Alert>}
              <Button variant="outlined" onClick={add} disabled={!address.zipCode || !address.number} sx={{ alignSelf: 'flex-start' }}>Adicionar endereço</Button>
            </Stack>
          </CardContent>
        </Card>
      )}
    </Stack>
  );
}

function AssetsTab({ customer, readOnly, onChanged }: { customer: CustomerDto; readOnly: boolean; onChanged: () => void }) {
  const typesData = okData(useListAssetTypes().data);
  const types = useMemo(() => typesData ?? [], [typesData]);
  const [typeCode, setTypeCode] = useState('');
  const [values, setValues] = useState<Record<string, string>>({});
  const type = types.find((t) => t.code === typeCode) ?? types[0];
  useEffect(() => { if (!typeCode && types[0]) setTypeCode(types[0].code); }, [types, typeCode]);

  const add = async () => {
    if (!type) return;
    const name = values.name || values.plate || values.model || values.kind || type.name;
    await addCustomerAsset(customer.id, { assetType: type.code, name, fields: values, isActive: true });
    setValues({});
    onChanged();
  };

  return (
    <Stack spacing={2}>
      {customer.assets.length === 0 && <Typography color="text.secondary">Nenhum item cadastrado (veículo, aparelho, pet, equipamento...).</Typography>}
      {customer.assets.map((a) => (
        <Card key={a.id}>
          <CardContent>
            <Typography variant="subtitle2">{a.name} <Chip size="small" label={types.find((t) => t.code === a.assetType)?.name ?? a.assetType} sx={{ ml: 1 }} /></Typography>
            <Typography variant="body2" color="text.secondary">
              {Object.entries(a.fields).filter(([k]) => k !== 'unlock').map(([k, v]) => `${type?.fields.find((f) => f.key === k)?.label ?? k}: ${v}`).join(' · ')}
            </Typography>
          </CardContent>
        </Card>
      ))}
      {!readOnly && types.length > 0 && type && (
        <Card>
          <CardContent>
            <Stack spacing={2}>
              <TextField select label="Tipo" value={type.code} onChange={(e) => { setTypeCode(e.target.value); setValues({}); }}>
                {types.map((t) => <MenuItem key={t.code} value={t.code}>{t.name}</MenuItem>)}
              </TextField>
              <Grid container spacing={2}>
                {type.fields.map((f) => (
                  <Grid key={f.key} size={{ xs: 12, sm: 6 }}>
                    {f.type === FieldType.Select && f.options ? (
                      <TextField select label={f.label} value={values[f.key] ?? ''} onChange={(e) => setValues({ ...values, [f.key]: e.target.value })} required={f.required}>
                        {f.options.map((o) => <MenuItem key={o} value={o}>{o}</MenuItem>)}
                      </TextField>
                    ) : (
                      <TextField
                        label={f.label}
                        value={values[f.key] ?? ''}
                        onChange={(e) => setValues({ ...values, [f.key]: e.target.value })}
                        required={f.required}
                        type={f.sensitive ? 'password' : f.type === FieldType.Date ? 'date' : 'text'}
                        slotProps={f.type === FieldType.Date ? { inputLabel: { shrink: true } } : f.type === FieldType.Number ? { htmlInput: { inputMode: 'decimal' } } : undefined}
                      />
                    )}
                  </Grid>
                ))}
              </Grid>
              <Button variant="outlined" onClick={add} sx={{ alignSelf: 'flex-start' }} disabled={type.fields.some((f) => f.required && !values[f.key])}>Adicionar {type.name.toLowerCase()}</Button>
            </Stack>
          </CardContent>
        </Card>
      )}
      {types.length === 0 && <Alert severity="info">Ative tipos de item em Configurações (veículo, aparelho, pet...).</Alert>}
    </Stack>
  );
}

function PrivacyTab({ customer, readOnly, onChanged, onMerged }: { customer: CustomerDto; readOnly: boolean; onChanged: () => void; onMerged: () => void }) {
  const duplicates = okData(useFindCustomerDuplicates(customer.id, { query: { enabled: !readOnly } }).data) ?? [];

  const toggle = async (purpose: string, granted: boolean) => {
    await recordCustomerConsent(customer.id, { purpose, granted, channel: 'painel', text: CONSENTS[purpose] ?? null });
    onChanged();
  };

  const exportData = () => window.open(`/api/bff/api/v1/customers/${customer.id}/export`, '_blank');

  return (
    <Stack spacing={2}>
      <Card>
        <CardContent>
          <Typography variant="subtitle1" gutterBottom>Consentimentos (LGPD)</Typography>
          {Object.entries(CONSENTS).map(([purpose, label]) => (
            <FormControlLabel key={purpose} label={label} disabled={readOnly}
              control={<Switch checked={customer.activeConsents[purpose] ?? false} onChange={(e) => toggle(purpose, e.target.checked)} />} />
          ))}
          {customer.consents.length > 0 && (
            <Stack sx={{ mt: 1 }}>
              <Typography variant="caption" color="text.secondary">Histórico</Typography>
              {customer.consents.slice(0, 10).map((c, i) => (
                <Typography key={i} variant="caption" color="text.secondary">
                  {formatDateTime(c.at)} — {CONSENTS[c.purpose] ?? c.purpose}: {c.granted ? 'aceitou' : 'recusou'} ({c.channel})
                </Typography>
              ))}
            </Stack>
          )}
        </CardContent>
      </Card>

      {duplicates.length > 0 && (
        <Card>
          <CardContent>
            <Typography variant="subtitle1" gutterBottom>Possíveis cadastros duplicados</Typography>
            {duplicates.map((d) => (
              <Stack key={d.id} direction="row" spacing={1} sx={{ alignItems: 'center', py: 0.5 }}>
                <Typography sx={{ flex: 1 }}>{d.name} {d.phone && `· ${formatPhone(d.phone)}`}</Typography>
                <ConfirmLikeButton label="Trazer para este" confirmLabel="Confirmar mesclagem"
                  onConfirm={async () => { await mergeCustomers({ keepId: customer.id, removeId: d.id }); onChanged(); onMerged(); }} />
              </Stack>
            ))}
          </CardContent>
        </Card>
      )}

      <Card>
        <CardContent>
          <Typography variant="subtitle1" gutterBottom>Direitos do titular</Typography>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
            <Button onClick={exportData}>Exportar dados</Button>
            {!readOnly && (
              <ConfirmLikeButton color="error" label="Anonimizar dados" confirmLabel="Confirmar: não pode ser desfeito"
                onConfirm={async () => { await anonymizeCustomer(customer.id); onChanged(); }} />
            )}
          </Stack>
          <Typography variant="caption" color="text.secondary">A anonimização remove dados pessoais, mas mantém o histórico de vendas e notas exigido por lei.</Typography>
        </CardContent>
      </Card>
      {readOnly && <StatusChip label={customer.status === 'Merged' ? 'Mesclado' : 'Anonimizado'} tone="neutral" />}
    </Stack>
  );
}

function StoreCreditTab({ customerId }: { customerId: string }) {
  const query = useGetCustomerStoreCredit(customerId);
  const data = okData(query.data);

  if (query.isLoading) return <LoadingSkeleton />;

  const balance = data?.balance ?? 0;
  const transactions = data?.transactions ?? [];

  return (
    <Stack spacing={2}>
      <Card variant="outlined">
        <CardContent>
          <Typography variant="overline" color="text.secondary">Saldo em crédito da loja (vale-troca)</Typography>
          <Typography variant="h4" sx={{ fontWeight: 700, color: balance > 0 ? 'success.main' : 'text.primary', mt: 0.5 }}>
            {formatMoney(balance)}
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
            O saldo de crédito é atualizado automaticamente ao realizar trocas ou devoluções e pode ser utilizado como forma de pagamento em novas vendas.
          </Typography>
        </CardContent>
      </Card>

      <Card variant="outlined">
        <CardContent>
          <Typography variant="subtitle2" gutterBottom>Histórico de movimentações</Typography>
          {transactions.length === 0 ? (
            <Typography variant="body2" color="text.secondary" sx={{ py: 2 }}>
              Nenhuma movimentação de crédito registrada para este cliente.
            </Typography>
          ) : (
            <Stack spacing={1.5} sx={{ mt: 1 }}>
              {transactions.map((tx) => {
                const isCredit = tx.kind === 'Credit';
                return (
                  <Box key={tx.id} sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', py: 0.5, borderBottom: 1, borderColor: 'divider' }}>
                    <Box>
                      <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                        <Chip size="small" label={isCredit ? 'Entrada' : 'Saída'} color={isCredit ? 'success' : 'default'} variant="outlined" />
                        <Typography variant="body2" sx={{ fontWeight: 600 }}>{tx.description ?? (isCredit ? 'Crédito gerado' : 'Uso em pedido')}</Typography>
                      </Stack>
                      <Typography variant="caption" color="text.secondary">
                        {formatDateTime(tx.createdAt)}{tx.referenceId ? ` · Ref: ${tx.referenceId}` : ''}
                      </Typography>
                    </Box>
                    <Box sx={{ textAlign: 'right' }}>
                      <Typography variant="body2" sx={{ fontWeight: 700, color: isCredit ? 'success.main' : 'text.primary' }}>
                        {isCredit ? `+${formatMoney(tx.amount)}` : `-${formatMoney(tx.amount)}`}
                      </Typography>
                      <Typography variant="caption" color="text.secondary">
                        Saldo: {formatMoney(tx.balanceAfter)}
                      </Typography>
                    </Box>
                  </Box>
                );
              })}
            </Stack>
          )}
        </CardContent>
      </Card>
    </Stack>
  );
}
