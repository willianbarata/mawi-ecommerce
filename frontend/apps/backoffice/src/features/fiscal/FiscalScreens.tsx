'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import DownloadIcon from '@mui/icons-material/Download';
import ReceiptIcon from '@mui/icons-material/Receipt';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Step from '@mui/material/Step';
import StepContent from '@mui/material/StepContent';
import StepLabel from '@mui/material/StepLabel';
import Stepper from '@mui/material/Stepper';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  applyTaxPresets,
  cancelFiscalDocument,
  correctFiscalDocument,
  createTaxRule,
  deleteTaxRule,
  disableFiscalNumbers,
  exportFiscalMonth,
  getFiscalDocument,
  getFiscalDocumentDanfe,
  getFiscalDocumentXml,
  getFiscalMonthSummary,
  issueFiscalDocument,
  okData,
  openBlob,
  retryFiscalDocument,
  saveFiscalConfig,
  sendFiscalMonthToAccountant,
  simulateTaxes,
  switchFiscalEnvironment,
  transmitFiscalContingency,
  updateTaxRule,
  useGetFiscalConfig,
  useListFiscalDisablements,
  useListFiscalDocuments,
  useListOrderFiscalDocuments,
  useListTaxRules,
  type FiscalConfigDto,
  type FiscalDocumentDto,
  type FiscalMonthSummaryDto,
  type TaxRuleDto,
  type TaxSimulationDto,
} from '@mawi/api-client';
import { EmptyState, LoadingSkeleton, MoneyField, ResponsiveDialog, ResponsiveList, StatusChip, type StatusTone } from '@mawi/ui';
import { formatDateTime, formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useEffect, useState } from 'react';
import { apiMessage } from '@/features/storefront/store';

type T = ReturnType<typeof useTranslations<'fiscal'>>;

const STATUS_TONE: Record<string, StatusTone> = { Authorized: 'success', Rejected: 'danger', Canceled: 'neutral', Processing: 'info', Contingency: 'warning', Denied: 'danger', Draft: 'neutral' };
const UFS = ['AC', 'AL', 'AM', 'AP', 'BA', 'CE', 'DF', 'ES', 'GO', 'MA', 'MG', 'MS', 'MT', 'PA', 'PB', 'PE', 'PI', 'PR', 'RJ', 'RN', 'RO', 'RR', 'RS', 'SC', 'SE', 'SP', 'TO'];
const CHANNELS = ['Pos', 'Menu', 'Ecommerce', 'Phone', 'Whatsapp', 'Table', 'Delivery', 'ServiceOrder', 'Appointment'] as const;

const typeLabel = (t: T, type: string) => t(`types.${type as 'Nfe'}`);
const statusLabel = (t: T, status: string) => t(`statuses.${status as 'Authorized'}`);

/** Arquivo da API (XML/HTML vêm como texto; ZIP como Blob) → aba nova ou download. */
function openFile(data: unknown, type: string, name: string) {
  const blob = data instanceof Blob ? data : new Blob([typeof data === 'string' ? data : JSON.stringify(data)], { type });
  openBlob(blob, name);
}

export function HomologationBanner() {
  const t = useTranslations('fiscal');
  return <Alert severity="info" sx={{ mb: 2 }}>{t('homologBanner')}</Alert>;
}

// ---------------------------------------------------------------- Notas (F6-FE-02)

export function DocumentsPanel({ canIssue, canCancel }: { canIssue: boolean; canCancel: boolean }) {
  const t = useTranslations('fiscal');
  const [type, setType] = useState('');
  const [status, setStatus] = useState('');
  const [q, setQ] = useState('');
  const query = useListFiscalDocuments({ type: type || undefined, status: status || undefined, q: q || undefined, pageSize: 50 }, { query: { refetchInterval: 5000 } });
  const rows = okData(query.data)?.items ?? [];
  const [open, setOpen] = useState<string | null>(null);
  const [disabling, setDisabling] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  const transmit = async () => {
    const sent = okData(await transmitFiscalContingency());
    setMessage(t('transmitted', { count: sent ?? 0 }));
    void query.refetch();
  };

  return (
    <Stack spacing={2}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
        <TextField size="small" label={t('search')} value={q} onChange={(e) => setQ(e.target.value)} sx={{ flex: 1 }} />
        <TextField select size="small" label={t('type')} value={type} onChange={(e) => setType(e.target.value)} sx={{ minWidth: 140 }}>
          <MenuItem value="">{t('all')}</MenuItem>
          {['Nfce', 'Nfe', 'Nfse'].map((x) => (
            <MenuItem key={x} value={x}>
              {typeLabel(t, x)}
            </MenuItem>
          ))}
        </TextField>
        <TextField select size="small" label={t('status')} value={status} onChange={(e) => setStatus(e.target.value)} sx={{ minWidth: 160 }}>
          <MenuItem value="">{t('all')}</MenuItem>
          {Object.keys(STATUS_TONE).map((x) => (
            <MenuItem key={x} value={x}>
              {statusLabel(t, x)}
            </MenuItem>
          ))}
        </TextField>
      </Stack>
      {canIssue && (
        <Stack direction="row" spacing={1}>
          <Button size="small" onClick={transmit}>
            {t('transmitContingency')}
          </Button>
          {canCancel && (
            <Button size="small" onClick={() => setDisabling(true)}>
              {t('disable')}
            </Button>
          )}
        </Stack>
      )}
      {message && <Alert severity="success" onClose={() => setMessage(null)}>{message}</Alert>}
      <ResponsiveList
        rows={rows}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => setOpen(r.id)}
        empty={<EmptyState title={t('empty')} />}
        columns={[
          { field: 'number', headerName: t('number'), flex: 1, mobile: 'title', render: (r) => `${typeLabel(t, r.type)} ${r.number} · ${t('series')} ${r.series}` },
          { field: 'recipientName', headerName: t('recipient'), flex: 1.4, mobile: 'subtitle', render: (r) => `${r.orderNumber ? `#${r.orderNumber} · ` : ''}${r.recipientName ?? '—'} · ${formatDateTime(r.issuedAt)}` },
          { field: 'total', headerName: t('total'), flex: 0.8, render: (r) => formatMoney(r.total) },
          { field: 'status', headerName: t('status'), flex: 0.9, mobile: 'meta', render: (r) => <StatusChip label={statusLabel(t, r.status)} tone={STATUS_TONE[r.status] ?? 'neutral'} /> },
        ]}
      />
      {open && <DocumentDialog id={open} canIssue={canIssue} canCancel={canCancel} onClose={() => { setOpen(null); void query.refetch(); }} />}
      {disabling && <DisableDialog onClose={() => setDisabling(false)} />}
    </Stack>
  );
}

export function DocumentDialog({ id, canIssue, canCancel, onClose }: { id: string; canIssue: boolean; canCancel: boolean; onClose: () => void }) {
  const t = useTranslations('fiscal');
  const [doc, setDoc] = useState<FiscalDocumentDto | null>(null);
  const [mode, setMode] = useState<'view' | 'cancel' | 'correct'>('view');
  const [text, setText] = useState('');
  const [document, setDocument] = useState('');
  const [error, setError] = useState<string | null>(null);
  const load = async () => setDoc(okData(await getFiscalDocument(id)) ?? null);
  useEffect(() => {
    void load();
  }, [id]); // eslint-disable-line react-hooks/exhaustive-deps

  if (!doc) return null;
  const run = async (call: () => Promise<unknown>) => {
    setError(null);
    try {
      await call();
      setMode('view');
      setText('');
      await load();
    } catch (e) {
      setError(apiMessage(e, t('rejected')));
    }
  };

  return (
    <ResponsiveDialog
      open
      title={`${typeLabel(t, doc.type)} ${doc.number}`}
      onClose={onClose}
      actions={
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ width: '100%' }}>
          {doc.status !== 'Processing' && doc.status !== 'Rejected' && (
            <Button startIcon={<ReceiptIcon />} onClick={async () => openFile(okData(await getFiscalDocumentDanfe(doc.id)), 'text/html', `danfe-${doc.number}.html`)}>
              {t('danfe')}
            </Button>
          )}
          {doc.status !== 'Processing' && (
            <Button startIcon={<DownloadIcon />} onClick={async () => openFile(okData(await getFiscalDocumentXml(doc.id)), 'application/xml', `${doc.accessKey || doc.number}.xml`)}>
              {t('xml')}
            </Button>
          )}
          {canIssue && doc.status === 'Rejected' && (
            <Button variant="contained" onClick={() => run(() => retryFiscalDocument(doc.id, { recipientDocument: document || null }))}>
              {t('retry')}
            </Button>
          )}
          {canIssue && doc.canCorrect && mode === 'view' && <Button onClick={() => setMode('correct')}>{t('correction')}</Button>}
          {canCancel && doc.canCancel && mode === 'view' && (
            <Button color="error" onClick={() => setMode('cancel')}>
              {t('cancel')}
            </Button>
          )}
        </Stack>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 } }}>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <StatusChip label={statusLabel(t, doc.status)} tone={STATUS_TONE[doc.status] ?? 'neutral'} />
          <Chip size="small" label={t(`environments.${doc.environment as 'Homologation'}`)} />
          {doc.contingency && <Chip size="small" color="warning" label={t('contingency')} />}
          {doc.orderNumber && <Chip size="small" variant="outlined" label={`${t('order')} #${doc.orderNumber}`} />}
        </Stack>
        {doc.status === 'Rejected' && (
          <Alert severity="error">
            <Typography fontWeight={700}>
              {t('rejected')}: {doc.rejectionMessage} ({doc.rejectionCode})
            </Typography>
            {doc.suggestedAction && (
              <Typography variant="body2">
                {t('suggestedAction')}: {doc.suggestedAction}
              </Typography>
            )}
            <Typography variant="caption">{t('retryHint')}</Typography>
          </Alert>
        )}
        {doc.status === 'Rejected' && canIssue && <TextField size="small" label={t('recipientDocument')} value={document} onChange={(e) => setDocument(e.target.value)} />}
        <Typography variant="body2">
          {t('accessKey')}: <b style={{ wordBreak: 'break-all' }}>{doc.accessKey}</b>
        </Typography>
        {doc.protocol && (
          <Typography variant="body2">
            {t('protocol')}: {doc.protocol}
          </Typography>
        )}
        <Typography variant="body2">
          {t('recipient')}: {doc.recipientName ?? '—'} {doc.recipientDocument ? `· ${doc.recipientDocument}` : ''}
        </Typography>
        <Divider />
        <Typography variant="subtitle2">{t('items')}</Typography>
        {doc.items.map((i) => (
          <Stack key={i.index} direction="row" spacing={1}>
            <Typography variant="body2" sx={{ flex: 1 }}>
              {i.quantity}x {i.name} {doc.type !== 'Nfse' && <small>· NCM {i.ncm || '—'} · CFOP {i.cfop}</small>}
            </Typography>
            <Typography variant="body2">{formatMoney(i.total)}</Typography>
          </Stack>
        ))}
        <Divider />
        <Typography fontWeight={700}>
          {t('total')}: {formatMoney(doc.total)} · {t('taxes')}: {formatMoney(doc.taxesTotal)}
        </Typography>
        {doc.corrections.length > 0 && (
          <Box>
            <Typography variant="subtitle2">{t('corrections')}</Typography>
            {doc.corrections.map((c) => (
              <Typography key={c.sequence} variant="body2">
                {c.sequence}. {c.text}
              </Typography>
            ))}
          </Box>
        )}
        {mode === 'cancel' && (
          <Stack spacing={1}>
            <TextField multiline minRows={2} label={t('cancelReason')} value={text} onChange={(e) => setText(e.target.value)} />
            <Button color="error" variant="contained" disabled={text.trim().length < 15} onClick={() => run(() => cancelFiscalDocument(doc.id, { reason: text }))}>
              {t('cancel')}
            </Button>
          </Stack>
        )}
        {mode === 'correct' && (
          <Stack spacing={1}>
            <Alert severity="info">{t('correctionHint')}</Alert>
            <TextField multiline minRows={3} label={t('correctionText')} value={text} onChange={(e) => setText(e.target.value)} />
            <Button variant="contained" disabled={text.trim().length < 15} onClick={() => run(() => correctFiscalDocument(doc.id, { text }))}>
              {t('correction')}
            </Button>
          </Stack>
        )}
        {!doc.canCancel && doc.status === 'Authorized' && <Typography variant="caption" color="text.secondary">{t('cancelExpired')}</Typography>}
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

function DisableDialog({ onClose }: { onClose: () => void }) {
  const t = useTranslations('fiscal');
  const list = useListFiscalDisablements();
  const [d, setD] = useState({ type: 'Nfce', series: 1, fromNumber: 1, toNumber: 1, reason: '' });
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    setError(null);
    try {
      await disableFiscalNumbers({ establishmentId: null, ...d });
      setD({ ...d, reason: '' });
      void list.refetch();
    } catch (e) {
      setError(apiMessage(e, t('disable')));
    }
  };
  return (
    <ResponsiveDialog open title={t('disableTitle')} onClose={onClose} actions={<Button variant="contained" disabled={d.reason.trim().length < 15} onClick={save}>{t('disable')}</Button>}>
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 420 } }}>
        <TextField select label={t('type')} value={d.type} onChange={(e) => setD({ ...d, type: e.target.value })}>
          <MenuItem value="Nfce">{typeLabel(t, 'Nfce')}</MenuItem>
          <MenuItem value="Nfe">{typeLabel(t, 'Nfe')}</MenuItem>
        </TextField>
        <Stack direction="row" spacing={1}>
          <TextField type="number" label={t('series')} value={d.series} onChange={(e) => setD({ ...d, series: Number(e.target.value) })} />
          <TextField type="number" label={t('fromNumber')} value={d.fromNumber} onChange={(e) => setD({ ...d, fromNumber: Number(e.target.value) })} />
          <TextField type="number" label={t('toNumber')} value={d.toNumber} onChange={(e) => setD({ ...d, toNumber: Number(e.target.value) })} />
        </Stack>
        <TextField multiline minRows={2} label={t('reason')} value={d.reason} onChange={(e) => setD({ ...d, reason: e.target.value })} />
        {error && <Alert severity="error">{error}</Alert>}
        <Typography variant="subtitle2">{t('disablements')}</Typography>
        {(okData(list.data) ?? []).map((x) => (
          <Typography key={x.id} variant="body2">
            {typeLabel(t, x.type)} · {t('series')} {x.series} · {x.fromNumber}–{x.toNumber} · {formatDateTime(x.at)}
          </Typography>
        ))}
      </Stack>
    </ResponsiveDialog>
  );
}

// ---------------------------------------------------------------- Notas do pedido (tela do pedido)

export function OrderInvoices({ orderId, canIssue }: { orderId: string; canIssue: boolean }) {
  const t = useTranslations('fiscal');
  const query = useListOrderFiscalDocuments(orderId, { query: { refetchInterval: (q) => ((okData(q.state.data) ?? []).some((d) => d.status === 'Processing') ? 2000 : false) } });
  const docs = okData(query.data) ?? [];
  const [issuing, setIssuing] = useState(false);
  const [open, setOpen] = useState<string | null>(null);
  const [type, setType] = useState('');
  const [doc, setDoc] = useState('');
  const [error, setError] = useState<string | null>(null);
  const issue = async () => {
    setError(null);
    try {
      await issueFiscalDocument(orderId, { type: type || null, recipientDocument: doc || null, recipientName: null, recipientEmail: null });
      setIssuing(false);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('issue')));
    }
  };
  return (
    <Card variant="outlined">
      <CardContent>
        <Stack direction="row" alignItems="center" sx={{ mb: 1 }}>
          <Typography variant="subtitle1" fontWeight={700} sx={{ flex: 1 }}>
            {t('orderInvoices')}
          </Typography>
          {canIssue && (
            <Button size="small" startIcon={<ReceiptIcon />} onClick={() => setIssuing(true)}>
              {t('issue')}
            </Button>
          )}
        </Stack>
        {docs.length === 0 && <Typography variant="body2" color="text.secondary">{t('noOrderInvoices')}</Typography>}
        <Stack spacing={1}>
          {docs.map((d) => (
            <Stack key={d.id} direction="row" spacing={1} alignItems="center" sx={{ cursor: 'pointer' }} onClick={() => setOpen(d.id)}>
              <Typography sx={{ flex: 1 }}>
                {typeLabel(t, d.type)} {d.number} · {formatMoney(d.total)}
              </Typography>
              <StatusChip label={statusLabel(t, d.status)} tone={STATUS_TONE[d.status] ?? 'neutral'} />
            </Stack>
          ))}
        </Stack>
        {issuing && (
          <ResponsiveDialog open title={t('issueTitle')} onClose={() => setIssuing(false)} actions={<Button variant="contained" onClick={issue}>{t('issue')}</Button>}>
            <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 400 } }}>
              <TextField select label={t('issueType')} value={type} onChange={(e) => setType(e.target.value)}>
                <MenuItem value="">{t('issueAuto')}</MenuItem>
                <MenuItem value="Nfce">{typeLabel(t, 'Nfce')}</MenuItem>
                <MenuItem value="Nfe">{typeLabel(t, 'Nfe')}</MenuItem>
                <MenuItem value="Nfse">{typeLabel(t, 'Nfse')}</MenuItem>
              </TextField>
              <TextField label={t('recipientDocument')} value={doc} onChange={(e) => setDoc(e.target.value)} />
              {error && <Alert severity="error">{error}</Alert>}
            </Stack>
          </ResponsiveDialog>
        )}
        {open && <DocumentDialog id={open} canIssue={canIssue} canCancel={canIssue} onClose={() => { setOpen(null); void query.refetch(); }} />}
      </CardContent>
    </Card>
  );
}

// ---------------------------------------------------------------- Assistente de configuração (F6-FE-01)

export function ConfigWizard() {
  const t = useTranslations('fiscal');
  const query = useGetFiscalConfig();
  const loaded = okData(query.data);
  const [c, setC] = useState<FiscalConfigDto | null>(null);
  const [token, setToken] = useState('');
  const [step, setStep] = useState(0);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  useEffect(() => {
    if (loaded) setC(loaded);
  }, [loaded]);
  if (!c) return <LoadingSkeleton />;
  const set = (patch: Partial<FiscalConfigDto>) => setC({ ...c, ...patch });

  const save = async (next?: number) => {
    setMessage(null);
    try {
      const res = okData(
        await saveFiscalConfig({
          establishmentId: null,
          regime: c.regime,
          stateCode: c.stateCode,
          stateRegistration: c.stateRegistration,
          municipalRegistration: c.municipalRegistration,
          municipalServiceCode: c.municipalServiceCode,
          certificateExpiresAt: c.certificateExpiresAt,
          certificateSubject: c.certificateSubject,
          cscId: c.cscId,
          cscToken: token || null,
          accountantEmail: c.accountantEmail,
          simulateSefazOutage: c.simulateSefazOutage,
          series: c.series,
          autoIssue: c.autoIssue,
        }),
      );
      if (res) setC(res);
      setToken('');
      setMessage({ ok: true, text: t('saved') });
      if (next !== undefined) setStep(next);
    } catch (e) {
      setMessage({ ok: false, text: apiMessage(e, t('saved')) });
    }
  };

  const production = async () => {
    try {
      await switchFiscalEnvironment({ establishmentId: null, environment: 'Production' });
    } catch (e) {
      setMessage({ ok: false, text: apiMessage(e, t('productionBlocked')) });
    }
  };

  const autoFor = (channel: string) => c.autoIssue.find((a) => a.channel === channel)?.type ?? '';
  const setAuto = (channel: string, type: string) =>
    set({ autoIssue: type ? [...c.autoIssue.filter((a) => a.channel !== channel), { channel, type }] : c.autoIssue.filter((a) => a.channel !== channel) });

  return (
    <Stack spacing={2}>
      <Chip label={`${t('environment')}: ${t(`environments.${c.environment as 'Homologation'}`)} · ${t('providerSimulated')}`} color="info" sx={{ alignSelf: 'start' }} />
      {c.certificateAlert && <Alert severity="warning">{(c.certificateDaysLeft ?? 0) < 0 ? t('certificateExpired') : t('certificateAlert', { days: c.certificateDaysLeft ?? 0 })}</Alert>}
      <Stepper activeStep={step} orientation="vertical" nonLinear>
        <Step>
          <StepLabel onClick={() => setStep(0)} sx={{ cursor: 'pointer' }}>{t('wizardRegime')}</StepLabel>
          <StepContent>
            <Grid container spacing={2} sx={{ pt: 1 }}>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField select fullWidth label={t('regime')} value={c.regime} onChange={(e) => set({ regime: e.target.value })}>
                  {['SimplesNacional', 'Mei', 'LucroPresumido', 'LucroReal'].map((r) => (
                    <MenuItem key={r} value={r}>
                      {t(`regimes.${r as 'Mei'}`)}
                    </MenuItem>
                  ))}
                </TextField>
              </Grid>
              <Grid size={{ xs: 4, md: 2 }}>
                <TextField select fullWidth label={t('state')} value={c.stateCode} onChange={(e) => set({ stateCode: e.target.value })}>
                  {UFS.map((u) => (
                    <MenuItem key={u} value={u}>
                      {u}
                    </MenuItem>
                  ))}
                </TextField>
              </Grid>
              <Grid size={{ xs: 8, md: 4 }}>
                <TextField fullWidth label={t('stateRegistration')} value={c.stateRegistration ?? ''} onChange={(e) => set({ stateRegistration: e.target.value || null })} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField fullWidth label={t('municipalRegistration')} value={c.municipalRegistration ?? ''} onChange={(e) => set({ municipalRegistration: e.target.value || null })} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField fullWidth label={t('municipalServiceCode')} value={c.municipalServiceCode ?? ''} onChange={(e) => set({ municipalServiceCode: e.target.value || null })} />
              </Grid>
              <Grid size={12}>
                <TextField fullWidth type="email" label={t('accountantEmail')} value={c.accountantEmail ?? ''} onChange={(e) => set({ accountantEmail: e.target.value || null })} />
              </Grid>
            </Grid>
            <Button variant="contained" sx={{ mt: 2 }} onClick={() => save(1)}>
              {t('save')}
            </Button>
          </StepContent>
        </Step>
        <Step>
          <StepLabel onClick={() => setStep(1)} sx={{ cursor: 'pointer' }}>{t('wizardCertificate')}</StepLabel>
          <StepContent>
            <Alert severity="info" sx={{ my: 1 }}>{t('certificateHint')}</Alert>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField fullWidth type="date" label={t('certificateExpires')} value={c.certificateExpiresAt?.slice(0, 10) ?? ''} onChange={(e) => set({ certificateExpiresAt: e.target.value ? `${e.target.value}T23:59:00-03:00` : null })} slotProps={{ inputLabel: { shrink: true } }} />
              </Grid>
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField fullWidth label={t('certificateSubject')} value={c.certificateSubject ?? ''} onChange={(e) => set({ certificateSubject: e.target.value || null })} />
              </Grid>
              <Grid size={{ xs: 4 }}>
                <TextField fullWidth label={t('cscId')} value={c.cscId ?? ''} onChange={(e) => set({ cscId: e.target.value || null })} />
              </Grid>
              <Grid size={{ xs: 8 }}>
                <TextField fullWidth type="password" autoComplete="off" label={t('cscToken')} value={token} onChange={(e) => setToken(e.target.value)} helperText={c.cscTokenLast4 ? t('cscTokenHint', { last4: c.cscTokenLast4 }) : undefined} />
              </Grid>
            </Grid>
            <Button variant="contained" sx={{ mt: 2 }} onClick={() => save(2)}>
              {t('save')}
            </Button>
          </StepContent>
        </Step>
        <Step>
          <StepLabel onClick={() => setStep(2)} sx={{ cursor: 'pointer' }}>{t('wizardSeries')}</StepLabel>
          <StepContent>
            <Stack spacing={2} sx={{ pt: 1 }}>
              {c.series.map((s, i) => (
                <Stack key={s.type} direction="row" spacing={1} alignItems="center">
                  <Typography sx={{ minWidth: 70 }}>{typeLabel(t, s.type)}</Typography>
                  <TextField size="small" type="number" label={t('series')} value={s.series} onChange={(e) => set({ series: c.series.map((x, j) => (j === i ? { ...x, series: Number(e.target.value) } : x)) })} />
                  <TextField size="small" type="number" label={t('nextNumber')} value={s.nextNumber} onChange={(e) => set({ series: c.series.map((x, j) => (j === i ? { ...x, nextNumber: Number(e.target.value) } : x)) })} />
                </Stack>
              ))}
              <Typography variant="subtitle2">{t('autoIssue')}</Typography>
              <Grid container spacing={1}>
                {CHANNELS.map((ch) => (
                  <Grid key={ch} size={{ xs: 12, sm: 6, md: 4 }}>
                    <TextField select fullWidth size="small" label={t(`channels.${ch}`)} value={autoFor(ch)} onChange={(e) => setAuto(ch, e.target.value)}>
                      <MenuItem value="">{t('noAuto')}</MenuItem>
                      <MenuItem value="Nfce">{typeLabel(t, 'Nfce')}</MenuItem>
                      <MenuItem value="Nfe">{typeLabel(t, 'Nfe')}</MenuItem>
                    </TextField>
                  </Grid>
                ))}
              </Grid>
              <FormControlLabel control={<Switch checked={c.simulateSefazOutage} onChange={(e) => set({ simulateSefazOutage: e.target.checked })} />} label={t('simulateOutage')} />
              <Box>
                <Button variant="contained" onClick={() => save(3)}>
                  {t('save')}
                </Button>
              </Box>
            </Stack>
          </StepContent>
        </Step>
        <Step>
          <StepLabel onClick={() => setStep(3)} sx={{ cursor: 'pointer' }}>{t('wizardChecklist')}</StepLabel>
          <StepContent>
            <Typography sx={{ mt: 1 }}>{t('checklist')}</Typography>
            <Stack sx={{ my: 1 }}>
              {(['certificate', 'csc', 'state_registration', 'homologation_test'] as const).map((k) => (
                <Typography key={k} color={c.productionChecklistMissing.includes(k) ? 'error' : 'success.main'}>
                  {c.productionChecklistMissing.includes(k) ? '✗' : '✓'} {t(`checklistItems.${k}`)}
                </Typography>
              ))}
            </Stack>
            {c.productionChecklistMissing.length === 0 && <Alert severity="success">{t('checklistDone')}</Alert>}
            {!c.providerSupportsProduction && <Alert severity="warning" sx={{ my: 1 }}>{t('productionBlocked')}</Alert>}
            <Button variant="outlined" disabled={!c.providerSupportsProduction || c.productionChecklistMissing.length > 0} onClick={production}>
              {t('goProduction')}
            </Button>
          </StepContent>
        </Step>
      </Stepper>
      {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
    </Stack>
  );
}

// ---------------------------------------------------------------- Regras tributárias e simulador de NCM (F6-FE-03)

const EMPTY_RULE: TaxRuleDto = {
  id: '',
  name: '',
  operation: 'SaleInState',
  ncmPrefix: null,
  regime: 'SimplesNacional',
  validFrom: '2026-01-01',
  validUntil: null,
  cfop: '5102',
  taxCode: '102',
  pisCofinsCst: '49',
  icmsRate: 0,
  pisRate: 0,
  cofinsRate: 0,
  issRate: 0,
  cbsRate: 0.9,
  ibsRate: 0.1,
  isRate: 0,
  isPreset: false,
};

export function TaxSimulator() {
  const t = useTranslations('fiscal');
  const [ncm, setNcm] = useState('');
  const [operation, setOperation] = useState('SaleInState');
  const [amount, setAmount] = useState(100);
  const [result, setResult] = useState<TaxSimulationDto | null>(null);
  const run = async () => setResult(okData(await simulateTaxes({ ncm, operation, amount })) ?? null);
  return (
    <Card variant="outlined">
      <CardContent>
        <Typography variant="subtitle1" fontWeight={700}>
          {t('simulator')}
        </Typography>
        <Typography variant="caption" color="text.secondary">
          {t('simulatorHint')}
        </Typography>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mt: 1 }}>
          <TextField size="small" label={t('ncm')} value={ncm} onChange={(e) => setNcm(e.target.value.replace(/\D/g, '').slice(0, 8))} />
          <TextField select size="small" label={t('operation')} value={operation} onChange={(e) => setOperation(e.target.value)} sx={{ minWidth: 200 }}>
            {['SaleInState', 'SaleOutOfState', 'Service'].map((o) => (
              <MenuItem key={o} value={o}>
                {t(`operations.${o as 'Service'}`)}
              </MenuItem>
            ))}
          </TextField>
          <MoneyField size="small" label={t('amount')} value={amount} onChange={setAmount} />
          <Button variant="outlined" onClick={run}>
            {t('simulate')}
          </Button>
        </Stack>
        {result &&
          (result.ruleName ? (
            <Box sx={{ mt: 1 }}>
              <Typography variant="body2">{t('ruleApplied', { name: result.ruleName, cfop: result.cfop ?? '', code: result.taxCode ?? '' })}</Typography>
              <Typography variant="body2">
                ICMS {formatMoney(result.icms)} · PIS {formatMoney(result.pis)} · COFINS {formatMoney(result.cofins)} · ISS {formatMoney(result.iss)} · CBS {formatMoney(result.cbs)} · IBS {formatMoney(result.ibs)} · IS {formatMoney(result.is)}
              </Typography>
              <Typography fontWeight={700}>
                {t('taxes')}: {formatMoney(result.totalTaxes)}
              </Typography>
            </Box>
          ) : (
            <Alert severity="warning" sx={{ mt: 1 }}>{t('noRule')}</Alert>
          ))}
      </CardContent>
    </Card>
  );
}

export function RulesPanel() {
  const t = useTranslations('fiscal');
  const query = useListTaxRules();
  const rules = okData(query.data) ?? [];
  const [editing, setEditing] = useState<TaxRuleDto | null>(null);
  return (
    <Stack spacing={2}>
      <Alert severity="info">{t('rulesHint')}</Alert>
      <Stack direction="row" spacing={1}>
        <Button variant="contained" onClick={async () => { await applyTaxPresets(); void query.refetch(); }}>
          {t('applyPresets')}
        </Button>
        <Button startIcon={<AddIcon />} onClick={() => setEditing(EMPTY_RULE)}>
          {t('ruleNew')}
        </Button>
      </Stack>
      <ResponsiveList
        rows={rules}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => setEditing(r)}
        empty={<EmptyState title={t('applyPresets')} />}
        columns={[
          { field: 'name', headerName: t('ruleName'), flex: 1.5, mobile: 'title' },
          { field: 'operation', headerName: t('operation'), flex: 1.5, mobile: 'subtitle', render: (r) => `${t(`operations.${r.operation as 'Service'}`)} · CFOP ${r.cfop} · ${r.ncmPrefix ? `NCM ${r.ncmPrefix}*` : '*'}` },
          { field: 'cbsRate', headerName: t('rates'), flex: 1.5, render: (r) => `ICMS ${r.icmsRate} · ISS ${r.issRate} · CBS ${r.cbsRate} · IBS ${r.ibsRate}` },
          { field: 'isPreset', headerName: '', flex: 0.6, mobile: 'meta', render: (r) => (r.isPreset ? <Chip size="small" label={t('preset')} /> : null) },
        ]}
      />
      <TaxSimulator />
      {editing && <RuleDialog rule={editing} onClose={() => { setEditing(null); void query.refetch(); }} />}
    </Stack>
  );
}

function RuleDialog({ rule, onClose }: { rule: TaxRuleDto; onClose: () => void }) {
  const t = useTranslations('fiscal');
  const [r, setR] = useState(rule);
  const [error, setError] = useState<string | null>(null);
  const set = (patch: Partial<TaxRuleDto>) => setR({ ...r, ...patch });
  const save = async () => {
    setError(null);
    const body = { ...r, id: null, regime: r.regime || null, ncmPrefix: r.ncmPrefix || null, validUntil: r.validUntil || null };
    try {
      if (r.id) await updateTaxRule(r.id, body);
      else await createTaxRule(body);
      onClose();
    } catch (e) {
      setError(apiMessage(e, t('save')));
    }
  };
  const rate = (key: 'icmsRate' | 'pisRate' | 'cofinsRate' | 'issRate' | 'cbsRate' | 'ibsRate' | 'isRate', label: string) => (
    <Grid size={{ xs: 6, sm: 3 }}>
      <TextField fullWidth size="small" type="number" label={label} value={r[key]} onChange={(e) => set({ [key]: Number(e.target.value) } as Partial<TaxRuleDto>)} />
    </Grid>
  );
  return (
    <ResponsiveDialog
      open
      title={r.id ? r.name : t('ruleNew')}
      onClose={onClose}
      actions={
        <>
          {r.id && (
            <Button color="error" sx={{ mr: 'auto' }} onClick={async () => { await deleteTaxRule(r.id); onClose(); }}>
              <DeleteOutlineIcon />
            </Button>
          )}
          <Button variant="contained" onClick={save}>
            {t('save')}
          </Button>
        </>
      }
    >
      <Grid container spacing={2} sx={{ pt: 1, maxWidth: 640 }}>
        <Grid size={12}>
          <TextField fullWidth label={t('ruleName')} value={r.name} onChange={(e) => set({ name: e.target.value })} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <TextField select fullWidth label={t('operation')} value={r.operation} onChange={(e) => set({ operation: e.target.value })}>
            {['SaleInState', 'SaleOutOfState', 'Service'].map((o) => (
              <MenuItem key={o} value={o}>
                {t(`operations.${o as 'Service'}`)}
              </MenuItem>
            ))}
          </TextField>
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <TextField select fullWidth label={t('regime')} value={r.regime ?? ''} onChange={(e) => set({ regime: e.target.value || null })}>
            <MenuItem value="">{t('anyRegime')}</MenuItem>
            {['SimplesNacional', 'Mei', 'LucroPresumido', 'LucroReal'].map((g) => (
              <MenuItem key={g} value={g}>
                {t(`regimes.${g as 'Mei'}`)}
              </MenuItem>
            ))}
          </TextField>
        </Grid>
        <Grid size={{ xs: 12, sm: 4 }}>
          <TextField fullWidth label={t('ncmPrefix')} value={r.ncmPrefix ?? ''} onChange={(e) => set({ ncmPrefix: e.target.value.replace(/\D/g, '').slice(0, 8) || null })} />
        </Grid>
        <Grid size={{ xs: 6, sm: 4 }}>
          <TextField fullWidth type="date" label={t('validFrom')} value={r.validFrom} onChange={(e) => set({ validFrom: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} />
        </Grid>
        <Grid size={{ xs: 6, sm: 4 }}>
          <TextField fullWidth type="date" label={t('validUntil')} value={r.validUntil ?? ''} onChange={(e) => set({ validUntil: e.target.value || null })} slotProps={{ inputLabel: { shrink: true } }} />
        </Grid>
        <Grid size={{ xs: 4 }}>
          <TextField fullWidth label={t('cfop')} value={r.cfop} onChange={(e) => set({ cfop: e.target.value })} />
        </Grid>
        <Grid size={{ xs: 4 }}>
          <TextField fullWidth label={t('taxCode')} value={r.taxCode} onChange={(e) => set({ taxCode: e.target.value })} />
        </Grid>
        <Grid size={{ xs: 4 }}>
          <TextField fullWidth label={t('pisCofinsCst')} value={r.pisCofinsCst} onChange={(e) => set({ pisCofinsCst: e.target.value })} />
        </Grid>
        <Grid size={12}>
          <Typography variant="subtitle2">{t('rates')}</Typography>
        </Grid>
        {rate('icmsRate', 'ICMS')}
        {rate('pisRate', 'PIS')}
        {rate('cofinsRate', 'COFINS')}
        {rate('issRate', 'ISS')}
        {rate('cbsRate', 'CBS')}
        {rate('ibsRate', 'IBS')}
        {rate('isRate', 'IS')}
        {error && (
          <Grid size={12}>
            <Alert severity="error">{error}</Alert>
          </Grid>
        )}
      </Grid>
    </ResponsiveDialog>
  );
}

// ---------------------------------------------------------------- Área do contador (F6-FE-04)

export function AccountantPanel({ canSend }: { canSend: boolean }) {
  const t = useTranslations('fiscal');
  const now = new Date();
  const [month, setMonth] = useState(`${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`);
  const [summary, setSummary] = useState<FiscalMonthSummaryDto | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  useEffect(() => {
    void getFiscalMonthSummary(month).then((r) => setSummary(okData(r) ?? null)).catch(() => setSummary(null));
  }, [month]);
  const send = async () => {
    try {
      await sendFiscalMonthToAccountant(month);
      setMessage({ ok: true, text: t('sentAccountant') });
    } catch (e) {
      setMessage({ ok: false, text: apiMessage(e, t('sendAccountant')) });
    }
  };
  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <Typography color="text.secondary">{t('accountantHint')}</Typography>
          <TextField type="month" label={t('month')} value={month} onChange={(e) => setMonth(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} sx={{ maxWidth: 220 }} />
          {summary && (
            <Box>
              <Typography>{t('monthSummary', { authorized: summary.authorized, canceled: summary.canceled, rejected: summary.rejected })}</Typography>
              <Typography fontWeight={700}>{t('monthTotal', { total: formatMoney(summary.total), taxes: formatMoney(summary.taxes) })}</Typography>
            </Box>
          )}
          <Stack direction="row" spacing={1}>
            <Button variant="contained" startIcon={<DownloadIcon />} onClick={async () => openFile(okData(await exportFiscalMonth(month)), 'application/zip', `fiscal-${month}.zip`)}>
              {t('downloadZip')}
            </Button>
            {canSend && <Button onClick={send}>{t('sendAccountant')}</Button>}
          </Stack>
          {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
        </Stack>
      </CardContent>
    </Card>
  );
}
