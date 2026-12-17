'use client';

import AddIcon from '@mui/icons-material/Add';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActions from '@mui/material/CardActions';
import CardContent from '@mui/material/CardContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  createPosPrintAgent,
  createPosTerminal,
  newPosPairingCode,
  okData,
  posPrintTest,
  updatePosTerminal,
  useGetPosSessionReport,
  useListPosPrintAgents,
  useListPosSessions,
  useListPosTerminals,
  type CashSessionDto,
  type PairingCodeDto,
  type TerminalDto,
  type TerminalSettings,
} from '@mawi/api-client';
import { EmptyState, LoadingSkeleton, MoneyField, ResponsiveDialog, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatDateTime, formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useEffect, useState } from 'react';
import { apiMessage } from '@/features/storefront/store';

const DEFAULT_SETTINGS: TerminalSettings = { paperWidth: 80, openDrawer: true, quickMode: false, issueNfce: true, cashLimit: 1000, discountLimitPercent: 10 };

/** PDV → Caixas (F7-FE-01/09): terminais, código de pareamento, agente de impressão e configurações. */
export function TerminalsPanel({ canManage }: { canManage: boolean }) {
  const t = useTranslations('posAdmin');
  const query = useListPosTerminals();
  const terminals = okData(query.data) ?? [];
  const [editing, setEditing] = useState<TerminalDto | 'new' | null>(null);
  const [pairing, setPairing] = useState<{ terminal: TerminalDto; code: PairingCodeDto } | null>(null);
  const [agentsOf, setAgentsOf] = useState<TerminalDto | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const pair = async (terminal: TerminalDto) => {
    const code = okData(await newPosPairingCode(terminal.id));
    if (code) setPairing({ terminal, code });
  };

  if (query.isLoading) return <LoadingSkeleton variant="cards" />;

  return (
    <Stack spacing={2}>
      <Alert severity="info">{t('posHint')}</Alert>
      {message && (
        <Alert severity="success" onClose={() => setMessage(null)}>
          {message}
        </Alert>
      )}
      {canManage && (
        <Box>
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
            {t('newTerminal')}
          </Button>
        </Box>
      )}
      {terminals.length === 0 ? (
        <EmptyState title={t('noTerminals')} description={t('noTerminalsHint')} />
      ) : (
        <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', md: 'repeat(2, 1fr)', lg: 'repeat(3, 1fr)' } }}>
          {terminals.map((terminal) => (
            <Card key={terminal.id} variant="outlined">
              <CardContent>
                <Stack direction="row" justifyContent="space-between" alignItems="center" spacing={1}>
                  <Typography variant="h6">{terminal.name}</Typography>
                  <StatusChip label={terminal.hasOpenSession ? t('open') : t('closed')} tone={terminal.hasOpenSession ? 'success' : 'neutral'} />
                </Stack>
                <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
                  {terminal.paired ? t('pairedWith', { device: terminal.deviceName ?? '—' }) : t('notPaired')}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {t('settingsSummary', { paper: terminal.settings.paperWidth ?? 80, limit: formatMoney(terminal.settings.cashLimit ?? 0), discount: terminal.settings.discountLimitPercent ?? 0 })}
                </Typography>
              </CardContent>
              {canManage && (
                <CardActions sx={{ flexWrap: 'wrap', gap: 0.5 }}>
                  <Button size="small" variant="outlined" onClick={() => void pair(terminal)}>
                    {terminal.paired ? t('repair') : t('pair')}
                  </Button>
                  <Button size="small" onClick={() => setEditing(terminal)}>
                    {t('settings')}
                  </Button>
                  <Button size="small" onClick={() => setAgentsOf(terminal)}>
                    {t('printAgent')}
                  </Button>
                  <Button size="small" onClick={() => void posPrintTest(terminal.id).then(() => setMessage(t('printQueued')))}>
                    {t('printTest')}
                  </Button>
                </CardActions>
              )}
            </Card>
          ))}
        </Box>
      )}

      <TerminalDialog
        value={editing}
        onClose={() => setEditing(null)}
        onSaved={() => {
          setEditing(null);
          void query.refetch();
        }}
      />

      <ResponsiveDialog open={Boolean(pairing)} onClose={() => (setPairing(null), void query.refetch())} title={t('pairingTitle', { name: pairing?.terminal.name ?? '' })}>
        <Stack spacing={2} alignItems="center" sx={{ py: 2, minWidth: { sm: 360 } }}>
          <Typography variant="h3" fontWeight={800} letterSpacing={6} data-testid="pairing-code">
            {pairing?.code.code}
          </Typography>
          <Typography color="text.secondary" textAlign="center">
            {t('pairingHint', { time: pairing ? formatDateTime(pairing.code.expiresAt) : '' })}
          </Typography>
        </Stack>
      </ResponsiveDialog>

      <AgentsDialog terminal={agentsOf} onClose={() => setAgentsOf(null)} />
    </Stack>
  );
}

function TerminalDialog({ value, onClose, onSaved }: { value: TerminalDto | 'new' | null; onClose: () => void; onSaved: () => void }) {
  const t = useTranslations('posAdmin');
  const [name, setName] = useState('');
  const [settings, setSettings] = useState<TerminalSettings>(DEFAULT_SETTINGS);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!value) return;
    setError(null);
    setName(value === 'new' ? t('defaultName') : value.name);
    setSettings(value === 'new' ? DEFAULT_SETTINGS : { ...DEFAULT_SETTINGS, ...value.settings });
  }, [value, t]);

  const save = async () => {
    try {
      const body = { id: null, name: name.trim(), establishmentId: value === 'new' || !value ? null : value.establishmentId, settings, isActive: true };
      if (value === 'new') await createPosTerminal(body);
      else if (value) await updatePosTerminal(value.id, body);
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('saveError')));
    }
  };

  const set = (patch: Partial<TerminalSettings>) => setSettings((s) => ({ ...s, ...patch }));

  return (
    <ResponsiveDialog
      open={Boolean(value)}
      onClose={onClose}
      title={value === 'new' ? t('newTerminal') : t('settings')}
      actions={
        <Button variant="contained" onClick={save} disabled={!name.trim()}>
          {t('save')}
        </Button>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 400 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('name')} value={name} onChange={(e) => setName(e.target.value)} required />
        <TextField select label={t('paperWidth')} value={settings.paperWidth ?? 80} onChange={(e) => set({ paperWidth: Number(e.target.value) })}>
          <MenuItem value={58}>58 mm</MenuItem>
          <MenuItem value={80}>80 mm</MenuItem>
        </TextField>
        <MoneyField label={t('cashLimit')} value={settings.cashLimit ?? 0} onChange={(v) => set({ cashLimit: v ?? 0 })} helperText={t('cashLimitHint')} />
        <TextField
          type="number"
          label={t('discountLimit')}
          value={settings.discountLimitPercent ?? 0}
          onChange={(e) => set({ discountLimitPercent: Math.max(0, Math.min(100, Number(e.target.value) || 0)) })}
          helperText={t('discountLimitHint')}
        />
        <FormControlLabel control={<Switch checked={settings.openDrawer ?? true} onChange={(e) => set({ openDrawer: e.target.checked })} />} label={t('openDrawer')} />
        <FormControlLabel control={<Switch checked={settings.issueNfce ?? true} onChange={(e) => set({ issueNfce: e.target.checked })} />} label={t('issueNfce')} />
        <FormControlLabel control={<Switch checked={settings.quickMode ?? false} onChange={(e) => set({ quickMode: e.target.checked })} />} label={t('quickMode')} />
      </Stack>
    </ResponsiveDialog>
  );
}

function AgentsDialog({ terminal, onClose }: { terminal: TerminalDto | null; onClose: () => void }) {
  const t = useTranslations('posAdmin');
  const agents = useListPosPrintAgents(terminal?.id ?? '', { query: { enabled: Boolean(terminal) } });
  const [key, setKey] = useState<string | null>(null);

  useEffect(() => setKey(null), [terminal]);

  const create = async () => {
    if (!terminal) return;
    const created = okData(await createPosPrintAgent(terminal.id, { name: t('agentDefaultName') }));
    if (created) setKey(created.key);
    void agents.refetch();
  };

  return (
    <ResponsiveDialog open={Boolean(terminal)} onClose={onClose} title={t('printAgent')}>
      <Stack spacing={2} sx={{ minWidth: { sm: 420 } }}>
        <Typography variant="body2" color="text.secondary">
          {t('agentHint')}
        </Typography>
        {key && (
          <Alert severity="warning">
            <Typography fontWeight={600}>{t('agentKeyOnce')}</Typography>
            <Box component="code" sx={{ wordBreak: 'break-all' }}>
              {key}
            </Box>
          </Alert>
        )}
        {(okData(agents.data) ?? []).map((a) => (
          <Stack key={a.id} direction="row" justifyContent="space-between">
            <Typography>{a.name}</Typography>
            <Typography variant="body2" color="text.secondary">
              {a.lastSeenAt ? t('lastSeen', { time: formatDateTime(a.lastSeenAt) }) : t('neverSeen')}
            </Typography>
          </Stack>
        ))}
        <Button variant="outlined" onClick={create}>
          {t('newAgent')}
        </Button>
      </Stack>
    </ResponsiveDialog>
  );
}

/** PDV → Sessões de caixa (F7-FE-06): aberturas, fechamentos e diferença (quebra de caixa). */
export function SessionsPanel() {
  const t = useTranslations('posAdmin');
  const query = useListPosSessions(undefined, { query: { refetchInterval: 15000 } });
  const rows = okData(query.data) ?? [];
  const [open, setOpen] = useState<string | null>(null);

  return (
    <>
      <ResponsiveList<CashSessionDto>
        rows={rows}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        empty={<EmptyState title={t('noSessions')} />}
        onRowClick={(r) => setOpen(r.id)}
        columns={[
          { field: 'openedAt', headerName: t('openedAt'), flex: 1, mobile: 'title', render: (r) => formatDateTime(r.openedAt) },
          { field: 'operatorName', headerName: t('operator'), flex: 1, mobile: 'subtitle' },
          { field: 'status', headerName: t('status'), width: 120, mobile: 'meta', render: (r) => <StatusChip label={r.status === 'Open' ? t('open') : t('closed')} tone={r.status === 'Open' ? 'success' : 'neutral'} /> },
          { field: 'sales', headerName: t('sales'), width: 90, mobile: 'hidden' },
          {
            field: 'difference',
            headerName: t('difference'),
            width: 130,
            mobile: 'trailing',
            render: (r) => (r.difference == null ? '—' : <Typography color={r.difference < 0 ? 'error.main' : r.difference > 0 ? 'warning.main' : 'success.main'}>{formatMoney(r.difference)}</Typography>),
          },
        ]}
      />
      <SessionReport id={open} onClose={() => setOpen(null)} />
    </>
  );
}

function SessionReport({ id, onClose }: { id: string | null; onClose: () => void }) {
  const t = useTranslations('posAdmin');
  const report = okData(useGetPosSessionReport(id ?? '', { query: { enabled: Boolean(id) } }).data);
  return (
    <ResponsiveDialog open={Boolean(id)} onClose={onClose} title={t('report')}>
      {!report ? (
        <LoadingSkeleton rows={4} />
      ) : (
        <Stack spacing={1} sx={{ minWidth: { sm: 380 } }}>
          <Line label={t('operator')} value={report.operatorName} />
          <Line label={t('openingAmount')} value={formatMoney(report.openingAmount)} />
          {report.totals.map((m) => (
            <Line key={m.method} label={m.method} value={formatMoney(m.amount)} />
          ))}
          {report.movements
            .filter((m) => m.kind !== 'Sale')
            .map((m) => (
              <Line key={m.id} label={`${m.kind}${m.reason ? ` · ${m.reason}` : ''}`} value={formatMoney(m.amount)} />
            ))}
          <Line label={t('expected')} value={report.expectedCash == null ? '—' : formatMoney(report.expectedCash)} />
          <Line label={t('counted')} value={report.countedCash == null ? '—' : formatMoney(report.countedCash)} />
          <Line label={t('difference')} value={report.difference == null ? '—' : formatMoney(report.difference)} />
        </Stack>
      )}
    </ResponsiveDialog>
  );
}

function Line({ label, value }: { label: string; value: string }) {
  return (
    <Stack direction="row" justifyContent="space-between" spacing={2}>
      <Typography color="text.secondary">{label}</Typography>
      <Typography fontWeight={600}>{value}</Typography>
    </Stack>
  );
}
