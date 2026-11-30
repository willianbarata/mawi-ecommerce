'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import Radio from '@mui/material/Radio';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiError, decidePublicServiceOrderProof, decidePublicServiceOrderQuote, getPublicServiceOrderProof, getPublicServiceOrderQuote, getPublicServiceOrderTracking, okData, placePublicServiceRequest, type PublicProofDto, type PublicQuoteDto, type PublicServiceRequestResultDto, type PublicTrackingDto } from '@orbe/api-client';
import { EmptyState, PhoneField } from '@orbe/ui';
import { formatDate, formatMoney, formatTime } from '@orbe/utils';
import { useEffect, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';

function Loading() {
  return (
    <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
      <CircularProgress />
    </Box>
  );
}

function Line({ label, value }: { label: string; value: number }) {
  return (
    <Stack direction="row" spacing={1} sx={{ flex: 1, justifyContent: 'space-between', alignItems: 'center' }}>
      <Typography>{label}</Typography>
      <Typography fontWeight={600}>{formatMoney(value)}</Typography>
    </Stack>
  );
}

/** Aprovação do orçamento item a item; em cada grupo de opções o cliente escolhe no máximo uma. */
export function QuoteView({ token }: { token: string }) {
  const [quote, setQuote] = useState<PublicQuoteDto | null>(null);
  const [missing, setMissing] = useState(false);
  const [approved, setApproved] = useState<string[]>([]);
  const [name, setName] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState(false);
  const [sending, setSending] = useState(false);

  useEffect(() => {
    getPublicServiceOrderQuote(token)
      .then((r) => {
        const q = okData(r);
        if (!q) {
          setMissing(true);
          return;
        }
        setQuote(q);
        setApproved(q.items.filter((i) => !i.optionGroup).map((i) => i.id));
      })
      .catch(() => setMissing(true));
  }, [token]);

  if (done) return <EmptyState title={t('osPublic.done')} />;
  if (missing) return <EmptyState title={t('osPublic.notFound')} />;
  if (!quote) return <Loading />;

  const loose = quote.items.filter((i) => !i.optionGroup);
  const groups = [...new Set(quote.items.filter((i) => i.optionGroup).map((i) => i.optionGroup!))];
  const total = quote.items.filter((i) => approved.includes(i.id)).reduce((s, i) => s + i.total, 0);
  const toggle = (id: string) => setApproved((cur) => (cur.includes(id) ? cur.filter((x) => x !== id) : [...cur, id]));
  const pick = (group: string, id: string) => setApproved((cur) => [...cur.filter((x) => quote.items.find((i) => i.id === x)?.optionGroup !== group), id]);

  const send = async (ids: string[]) => {
    setSending(true);
    try {
      await decidePublicServiceOrderQuote(token, { version: quote.version, approvedItemIds: ids, approverName: name });
      setDone(true);
    } catch (e) {
      setError(e instanceof ApiError && e.status === 409 ? t('osPublic.outdated') : t('osPublic.error'));
    } finally {
      setSending(false);
    }
  };

  return (
    <Container maxWidth="sm" sx={{ py: { xs: 3, md: 6 } }}>
      <Card variant="outlined">
        <Stack spacing={1.5} sx={{ p: { xs: 2.5, md: 4 } }}>
          <Typography variant="h5" fontWeight={700}>
            {t('osPublic.quoteTitle', { number: String(quote.number) })}
          </Typography>
          {quote.assetLabel && <Typography color="text.secondary">{quote.assetLabel}</Typography>}
          <Typography>{t('osPublic.quoteIntro', { name: quote.customerName })}</Typography>
          {quote.complementary && <Alert severity="info">{t('osPublic.complementaryIntro', { value: formatMoney(quote.alreadyApproved) })}</Alert>}
          {error && <Alert severity="error">{error}</Alert>}
          {loose.map((i) => (
            <Stack key={i.id} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
              <Checkbox checked={approved.includes(i.id)} onChange={() => toggle(i.id)} slotProps={{ input: { 'aria-label': i.description } }} />
              <Line label={`${i.quantity > 1 ? `${i.quantity} × ` : ''}${i.description}`} value={i.total} />
            </Stack>
          ))}
          {groups.map((g) => (
            <Box key={g}>
              <Chip size="small" label={`${g} · ${t('osPublic.option')}`} sx={{ mb: 0.5 }} />
              {quote.items
                .filter((i) => i.optionGroup === g)
                .map((i) => (
                  <Stack key={i.id} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                    <Radio checked={approved.includes(i.id)} onChange={() => pick(g, i.id)} slotProps={{ input: { 'aria-label': i.description } }} />
                    <Line label={i.description} value={i.total} />
                  </Stack>
                ))}
            </Box>
          ))}
          <Stack direction="row" sx={{ justifyContent: 'space-between', pt: 1, borderTop: 1, borderColor: 'divider' }}>
            <Typography variant="h6">{t('osPublic.total')}</Typography>
            <Typography variant="h6">{formatMoney(total)}</Typography>
          </Stack>
          {quote.warrantyDays > 0 && (
            <Typography variant="body2" color="text.secondary">
              {t('osPublic.warranty', { days: String(quote.warrantyDays) })}
            </Typography>
          )}
          {quote.expiresAt && (
            <Typography variant="body2" color="text.secondary">
              {t('osPublic.validUntil', { date: formatDate(quote.expiresAt) })}
            </Typography>
          )}
          <TextField label={t('osPublic.yourName')} value={name} onChange={(e) => setName(e.target.value)} />
          <Button variant="contained" size="large" disabled={!name.trim() || approved.length === 0 || sending} onClick={() => void send(approved)}>
            {t('osPublic.approve')}
          </Button>
          <Button color="inherit" disabled={!name.trim() || sending} onClick={() => void send([])}>
            {t('osPublic.rejectAll')}
          </Button>
        </Stack>
      </Card>
    </Container>
  );
}

/** Linha do tempo pública da OS (sem notas internas). */
export function TrackingView({ token }: { token: string }) {
  const [os, setOs] = useState<PublicTrackingDto | null>(null);
  const [missing, setMissing] = useState(false);

  useEffect(() => {
    getPublicServiceOrderTracking(token)
      .then((r) => {
        const data = okData(r);
        if (data) setOs(data);
        else setMissing(true);
      })
      .catch(() => setMissing(true));
  }, [token]);

  if (missing) return <EmptyState title={t('osPublic.trackingNotFound')} />;
  if (!os) return <Loading />;
  const status = (s: string) => t(`serviceOrders.status_${s as 'Open'}`);

  return (
    <Container maxWidth="sm" sx={{ py: { xs: 3, md: 6 } }}>
      <Card variant="outlined">
        <Stack spacing={1.5} sx={{ p: { xs: 2.5, md: 4 } }}>
          <Typography variant="h5" fontWeight={700}>
            {t('osPublic.trackingTitle', { number: String(os.number) })}
          </Typography>
          {os.assetLabel && <Typography color="text.secondary">{os.assetLabel}</Typography>}
          <Chip sx={{ alignSelf: 'flex-start' }} color="primary" label={status(os.status)} />
          {os.dueAt && <Typography>{t('osPublic.dueAt', { date: formatDate(os.dueAt) })}</Typography>}
          <Stack spacing={0.75} sx={{ pt: 1 }}>
            {[...os.history].reverse().map((h, i) => (
              <Stack key={`${h.at}-${i}`} direction="row" spacing={1.5}>
                <Typography variant="body2" color="text.secondary" sx={{ width: 96, flexShrink: 0 }}>
                  {formatDate(h.at).slice(0, 5)} {formatTime(h.at)}
                </Typography>
                <Typography variant="body2">{status(h.status)}</Typography>
              </Stack>
            ))}
          </Stack>
        </Stack>
      </Card>
    </Container>
  );
}

/** Chamado público: abre a OS na loja e leva para o acompanhamento (campo "website" é isca para robôs). */
export function ServiceRequestView() {
  const [form, setForm] = useState({ name: '', phone: '', asset: '', report: '', website: '' });
  const [done, setDone] = useState<PublicServiceRequestResultDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);
  const send = async () => {
    setSending(true);
    try {
      const r = okData(await placePublicServiceRequest({ name: form.name, phone: form.phone, asset: form.asset || null, report: form.report, website: form.website || null }));
      if (r) setDone(r);
    } catch (e) {
      setError(e instanceof ApiError ? (e.problem.detail ?? t('osPublic.requestError')) : t('osPublic.requestError'));
    } finally {
      setSending(false);
    }
  };

  return (
    <Container maxWidth="sm" sx={{ py: { xs: 3, md: 6 } }}>
      <Card variant="outlined">
        <Stack spacing={1.5} sx={{ p: { xs: 2.5, md: 4 } }}>
          <Typography variant="h5" fontWeight={700}>
            {t('osPublic.requestTitle')}
          </Typography>
          {done ? (
            <>
              <Alert severity="success">{t('osPublic.requestDone', { number: String(done.number) })}</Alert>
              <Button variant="contained" href={`/os/${done.trackingToken}`}>
                {t('osPublic.requestTrack')}
              </Button>
            </>
          ) : (
            <>
              <Typography color="text.secondary">{t('osPublic.requestIntro')}</Typography>
              {error && <Alert severity="error">{error}</Alert>}
              <TextField label={t('osPublic.requestName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
              <PhoneField label={t('osPublic.requestPhone')} value={form.phone} onChange={(v) => setForm({ ...form, phone: v })} />
              <TextField label={t('osPublic.requestAsset')} value={form.asset} onChange={(e) => setForm({ ...form, asset: e.target.value })} slotProps={{ htmlInput: { maxLength: 120 } }} />
              <TextField label={t('osPublic.requestReport')} value={form.report} onChange={(e) => setForm({ ...form, report: e.target.value })} multiline minRows={4} slotProps={{ htmlInput: { maxLength: 2000 } }} />
              <Box aria-hidden sx={{ position: 'absolute', left: -10000, width: 1, height: 1, overflow: 'hidden' }}>
                <input tabIndex={-1} autoComplete="off" name="website" value={form.website} onChange={(e) => setForm({ ...form, website: e.target.value })} />
              </Box>
              <Button variant="contained" size="large" disabled={sending || !form.name.trim() || form.phone.replace(/\D/g, '').length < 10 || !form.report.trim()} onClick={() => void send()}>
                {t('osPublic.requestSend')}
              </Button>
            </>
          )}
        </Stack>
      </Card>
    </Container>
  );
}

/** Arte/prova para o cliente aprovar ou pedir ajustes (o pedido de ajuste exige comentário). */
export function ProofView({ token }: { token: string }) {
  const [proof, setProof] = useState<PublicProofDto | null>(null);
  const [missing, setMissing] = useState(false);
  const [name, setName] = useState('');
  const [comment, setComment] = useState('');
  const [changes, setChanges] = useState(false);
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    getPublicServiceOrderProof(token)
      .then((r) => {
        const p = okData(r);
        if (p && p.status === 'Pending') setProof(p);
        else setMissing(true);
      })
      .catch(() => setMissing(true));
  }, [token]);

  if (done) return <EmptyState title={t('osPublic.proofDone')} />;
  if (missing) return <EmptyState title={t('osPublic.proofNotFound')} />;
  if (!proof) return <Loading />;

  const decide = async (approve: boolean) => {
    try {
      await decidePublicServiceOrderProof(token, { approve, name, comment: comment || null });
      setDone(true);
    } catch {
      setError(t('osPublic.error'));
    }
  };

  return (
    <Container maxWidth="md" sx={{ py: { xs: 3, md: 6 } }}>
      <Card variant="outlined">
        <Stack spacing={1.5} sx={{ p: { xs: 2.5, md: 4 } }}>
          <Typography variant="h5" fontWeight={700}>
            {t('osPublic.proofTitle', { number: String(proof.number), version: String(proof.version) })}
          </Typography>
          <Typography>{t('osPublic.proofIntro', { name: proof.customerName })}</Typography>
          {proof.note && <Alert severity="info">{proof.note}</Alert>}
          {proof.fileUrl && proof.contentType.startsWith('image/') ? (
            <Box component="img" src={proof.fileUrl} alt={t('osPublic.proofOpen')} sx={{ maxWidth: '100%', borderRadius: 1, border: 1, borderColor: 'divider' }} />
          ) : (
            proof.fileUrl && (
              <Button variant="outlined" href={proof.fileUrl} target="_blank" rel="noreferrer">
                {t('osPublic.proofOpen')}
              </Button>
            )
          )}
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label={t('osPublic.yourName')} value={name} onChange={(e) => setName(e.target.value)} />
          {changes && <TextField label={t('osPublic.proofComment')} value={comment} onChange={(e) => setComment(e.target.value)} multiline minRows={3} slotProps={{ htmlInput: { maxLength: 1000 } }} />}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
            {!changes && (
              <Button variant="contained" size="large" disabled={!name.trim()} onClick={() => void decide(true)}>
                {t('osPublic.proofApprove')}
              </Button>
            )}
            <Button size="large" color="inherit" disabled={!name.trim() || (changes && !comment.trim())} onClick={() => (changes ? void decide(false) : setChanges(true))}>
              {t('osPublic.proofChanges')}
            </Button>
          </Stack>
        </Stack>
      </Card>
    </Container>
  );
}
