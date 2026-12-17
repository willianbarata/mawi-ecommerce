'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import {
  ApiError,
  createEstablishment,
  getListEstablishmentsQueryKey,
  lookupCep,
  okData,
  setEstablishmentState,
  setOpeningHours,
  updateEstablishment,
  useListEstablishments,
  type EstablishmentDto,
} from '@mawi/api-client';
import { AddressForm, CpfCnpjField, LoadingSkeleton, PageContainer, PageHeader, PhoneField, ResponsiveDialog, StatusChip, emptyAddress, type AddressValue } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

const DAYS = ['Domingo', 'Segunda', 'Terça', 'Quarta', 'Quinta', 'Sexta', 'Sábado'];
const REGIMES = [
  { value: 'SimplesNacional', label: 'Simples Nacional' },
  { value: 'Mei', label: 'MEI' },
  { value: 'LucroPresumido', label: 'Lucro Presumido' },
  { value: 'LucroReal', label: 'Lucro Real' },
];

type DayHours = { enabled: boolean; open: string; close: string };

/** Empresa e unidades (docs/20 §20.3): dados fiscais, endereço com CEP automático, horários e pausa. */
export default function UnidadesPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const query = useListEstablishments();
  const establishments = okData(query.data) ?? [];
  const [editing, setEditing] = useState<EstablishmentDto | 'new' | null>(null);
  const [hoursFor, setHoursFor] = useState<EstablishmentDto | null>(null);

  const refresh = () => queryClient.invalidateQueries({ queryKey: getListEstablishmentsQueryKey() });

  return (
    <PageContainer>
      <PageHeader
        title="Empresa e unidades"
        onBack={() => router.push('/configuracoes')}
        actions={<Button startIcon={<AddIcon />} variant="contained" onClick={() => setEditing('new')}>Nova unidade</Button>}
      />
      {query.isLoading ? (
        <LoadingSkeleton variant="cards" />
      ) : (
        <Stack spacing={2}>
          {establishments.map((e) => (
            <Card key={e.id}>
              <CardContent>
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
                  <div>
                    <Typography variant="subtitle1">{e.name}</Typography>
                    <Typography variant="body2" color="text.secondary">
                      {e.address ? `${e.address.street}, ${e.address.number} — ${e.address.city}/${e.address.state}` : 'Endereço não informado'}
                    </Typography>
                    <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
                      {e.isHeadquarters && <StatusChip label="Matriz" tone="info" />}
                      <StatusChip label={e.isPaused ? 'Pausada' : e.isOpenNow ? 'Aberta agora' : 'Fechada agora'} tone={e.isPaused ? 'warning' : e.isOpenNow ? 'success' : 'neutral'} />
                      {!e.isActive && <StatusChip label="Inativa" tone="neutral" />}
                    </Stack>
                  </div>
                  <Stack direction="row" spacing={1}>
                    <Button onClick={() => setHoursFor(e)}>Horários</Button>
                    <Button onClick={async () => { await setEstablishmentState(e.id, e.isPaused ? 'resume' : 'pause'); await refresh(); }}>
                      {e.isPaused ? 'Retomar' : 'Pausar'}
                    </Button>
                    <Button variant="outlined" onClick={() => setEditing(e)}>Editar</Button>
                  </Stack>
                </Stack>
              </CardContent>
            </Card>
          ))}
        </Stack>
      )}

      {editing && <EstablishmentDialog value={editing === 'new' ? undefined : editing} onClose={() => setEditing(null)} onSaved={async () => { setEditing(null); await refresh(); }} />}
      {hoursFor && <HoursDialog value={hoursFor} onClose={() => setHoursFor(null)} onSaved={async () => { setHoursFor(null); await refresh(); }} />}
    </PageContainer>
  );
}

function EstablishmentDialog({ value, onClose, onSaved }: { value?: EstablishmentDto; onClose: () => void; onSaved: () => void }) {
  const [name, setName] = useState(value?.name ?? '');
  const [document, setDocument] = useState(value?.document ?? '');
  const [regime, setRegime] = useState(value?.taxRegime ?? 'SimplesNacional');
  const [phone, setPhone] = useState(value?.phone?.replace(/^55/, '') ?? '');
  const [email, setEmail] = useState(value?.email ?? '');
  const [stateRegistration, setStateRegistration] = useState(value?.stateRegistration ?? '');
  const [address, setAddress] = useState<AddressValue>(
    value?.address
      ? { ...emptyAddress, ...value.address, complement: value.address.complement ?? '', reference: '' }
      : emptyAddress,
  );
  const [error, setError] = useState<string | null>(null);

  const save = async () => {
    setError(null);
    const body = {
      name,
      document: document || null,
      taxRegime: regime,
      phone: phone || null,
      email: email || null,
      stateRegistration: stateRegistration || null,
      municipalRegistration: null,
      address: address.zipCode ? { ...address, complement: address.complement || null, cityIbgeCode: null } : null,
    };
    try {
      if (value) await updateEstablishment(value.id, body);
      else await createEstablishment(body);
      onSaved();
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar.');
    }
  };

  return (
    <ResponsiveDialog
      open
      title={value ? 'Editar unidade' : 'Nova unidade'}
      onClose={onClose}
      actions={<><Button onClick={onClose}>Cancelar</Button><Button variant="contained" onClick={save} disabled={!name}>Salvar</Button></>}
    >
      <Stack spacing={2} sx={{ pt: 1 }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label="Nome da unidade" value={name} onChange={(e) => setName(e.target.value)} required />
        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 6 }}><CpfCnpjField value={document} onChange={setDocument} /></Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select label="Regime tributário" value={regime} onChange={(e) => setRegime(e.target.value)}>
              {REGIMES.map((r) => <MenuItem key={r.value} value={r.value}>{r.label}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}><TextField label="Inscrição estadual" value={stateRegistration} onChange={(e) => setStateRegistration(e.target.value)} /></Grid>
          <Grid size={{ xs: 12, sm: 6 }}><PhoneField value={phone} onChange={setPhone} label="Telefone" /></Grid>
          <Grid size={12}><TextField label="E-mail" type="email" value={email} onChange={(e) => setEmail(e.target.value)} /></Grid>
        </Grid>
        <Typography variant="subtitle2">Endereço</Typography>
        <AddressForm
          value={address}
          onChange={setAddress}
          lookup={async (cep) => {
            try {
              const r = okData(await lookupCep(cep));
              return r ? { street: r.street, district: r.district, city: r.city, state: r.state } : null;
            } catch {
              return null;
            }
          }}
        />
      </Stack>
    </ResponsiveDialog>
  );
}

function HoursDialog({ value, onClose, onSaved }: { value: EstablishmentDto; onClose: () => void; onSaved: () => void }) {
  const [days, setDays] = useState<DayHours[]>(() =>
    DAYS.map((_, day) => {
      const range = value.openingHours.find((h) => Number(h.day) === day);
      return range ? { enabled: true, open: range.open, close: range.close } : { enabled: false, open: '08:00', close: '18:00' };
    }),
  );

  const save = async () => {
    await setOpeningHours(value.id, {
      hours: days.flatMap((d, day) => (d.enabled ? [{ day, open: d.open, close: d.close }] : [])),
      exceptions: value.exceptions,
    });
    onSaved();
  };

  const update = (index: number, patch: Partial<DayHours>) => setDays((all) => all.map((d, i) => (i === index ? { ...d, ...patch } : d)));

  return (
    <ResponsiveDialog open title={`Horários — ${value.name}`} onClose={onClose} actions={<><Button onClick={onClose}>Cancelar</Button><Button variant="contained" onClick={save}>Salvar</Button></>}>
      <Stack spacing={1.5} sx={{ pt: 1 }}>
        {days.map((d, i) => (
          <Stack key={DAYS[i]} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <FormControlLabel control={<Switch checked={d.enabled} onChange={(e) => update(i, { enabled: e.target.checked })} />} label={DAYS[i]} sx={{ width: 140, flexShrink: 0 }} />
            <TextField type="time" label="Abre" value={d.open} disabled={!d.enabled} onChange={(e) => update(i, { open: e.target.value })} size="small" />
            <TextField type="time" label="Fecha" value={d.close} disabled={!d.enabled} onChange={(e) => update(i, { close: e.target.value })} size="small" />
          </Stack>
        ))}
        <Typography variant="caption" color="text.secondary">Fechamento menor que a abertura = funciona até o dia seguinte (ex.: 18:00 às 02:00).</Typography>
      </Stack>
    </ResponsiveDialog>
  );
}
