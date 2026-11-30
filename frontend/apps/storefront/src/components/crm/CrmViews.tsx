'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import LinearProgress from '@mui/material/LinearProgress';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { answerPublicSurvey, getPublicLoyalty, getPublicSurvey, okData, placePublicLead, type PublicLoyaltyDto, type PublicSurveyDto } from '@orbe/api-client';
import { EmptyState, PhoneField } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useEffect, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';

function Shell({ children }: { children: React.ReactNode }) {
  return (
    <Container maxWidth="sm" sx={{ py: { xs: 3, md: 6 } }}>
      <Card variant="outlined">
        <Stack spacing={1.5} sx={{ p: { xs: 2.5, md: 4 } }}>
          {children}
        </Stack>
      </Card>
    </Container>
  );
}

function Loading() {
  return (
    <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
      <CircularProgress />
    </Box>
  );
}

/** Formulário de contato do site (F11-BE-08): vira contato no CRM; o campo "website" é isca para robôs. */
export function ContactView() {
  const params = typeof window === 'undefined' ? null : new URLSearchParams(window.location.search);
  const [form, setForm] = useState({ name: '', phone: '', email: '', message: '', website: '' });
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const send = async () => {
    try {
      await placePublicLead({
        name: form.name,
        phone: form.phone || null,
        email: form.email || null,
        message: form.message || null,
        source: 'site',
        utmSource: params?.get('utm_source') ?? null,
        utmMedium: params?.get('utm_medium') ?? null,
        utmCampaign: params?.get('utm_campaign') ?? null,
        website: form.website || null,
      });
      setDone(true);
    } catch {
      setError(t('crmPublic.error'));
    }
  };
  return (
    <Shell>
      <Typography variant="h5" fontWeight={700}>
        {t('crmPublic.contactTitle')}
      </Typography>
      {done ? (
        <Alert severity="success">{t('crmPublic.sent')}</Alert>
      ) : (
        <>
          <Typography color="text.secondary">{t('crmPublic.contactIntro')}</Typography>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label={t('crmPublic.name')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          <PhoneField label={t('crmPublic.phone')} value={form.phone} onChange={(v) => setForm({ ...form, phone: v })} />
          <TextField label={t('crmPublic.email')} value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
          <TextField label={t('crmPublic.message')} value={form.message} onChange={(e) => setForm({ ...form, message: e.target.value })} multiline minRows={3} slotProps={{ htmlInput: { maxLength: 2000 } }} />
          <Box aria-hidden sx={{ position: 'absolute', left: -10000, width: 1, height: 1, overflow: 'hidden' }}>
            <input tabIndex={-1} autoComplete="off" name="website" value={form.website} onChange={(e) => setForm({ ...form, website: e.target.value })} />
          </Box>
          <Button variant="contained" size="large" disabled={!form.name.trim() || (form.phone.replace(/\D/g, '').length < 10 && !form.email.includes('@'))} onClick={() => void send()}>
            {t('crmPublic.send')}
          </Button>
        </>
      )}
    </Shell>
  );
}

/** Saldo de fidelidade pelo link do cliente (cashback, pontos e cartões de selos). */
export function LoyaltyView({ token }: { token: string }) {
  const [data, setData] = useState<PublicLoyaltyDto | null>(null);
  const [missing, setMissing] = useState(false);
  useEffect(() => {
    getPublicLoyalty(token)
      .then((r) => {
        const d = okData(r);
        if (d) setData(d);
        else setMissing(true);
      })
      .catch(() => setMissing(true));
  }, [token]);
  if (missing) return <EmptyState title={t('crmPublic.notFound')} />;
  if (!data) return <Loading />;
  return (
    <Shell>
      <Typography variant="overline" color="text.secondary">
        {t('crmPublic.loyaltyTitle')}
      </Typography>
      <Typography variant="h5" fontWeight={700}>
        {t('crmPublic.loyaltyHello', { name: data.firstName })}
      </Typography>
      <Typography variant="h6">
        {data.type === 'Points'
          ? t('crmPublic.pointsBalance', { points: data.balance.toFixed(0), value: formatMoney(data.moneyValue) })
          : t('crmPublic.cashbackBalance', { value: formatMoney(data.moneyValue) })}
      </Typography>
      {data.minimumRedeem > 0 && (
        <Typography color="text.secondary">{t('crmPublic.minimum', { value: data.type === 'Points' ? data.minimumRedeem.toFixed(0) : formatMoney(data.minimumRedeem) })}</Typography>
      )}
      {data.stamps.map((s) => (
        <Box key={s.cardId}>
          <Typography>{t('crmPublic.stamps', { name: s.name, stamps: String(s.stamps), required: String(s.required) })}</Typography>
          <LinearProgress variant="determinate" value={(s.stamps / s.required) * 100} sx={{ my: 0.5 }} />
          {s.rewardsAvailable > 0 && <Alert severity="success">{t('crmPublic.rewardReady', { reward: s.reward })}</Alert>}
        </Box>
      ))}
    </Shell>
  );
}

/** Pesquisa NPS pelo link (0 a 10 + comentário). */
export function SurveyView({ token }: { token: string }) {
  const [survey, setSurvey] = useState<PublicSurveyDto | null>(null);
  const [missing, setMissing] = useState(false);
  const [score, setScore] = useState<number | null>(null);
  const [comment, setComment] = useState('');
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    getPublicSurvey(token)
      .then((r) => {
        const d = okData(r);
        if (d) setSurvey(d);
        else setMissing(true);
      })
      .catch(() => setMissing(true));
  }, [token]);
  if (missing) return <EmptyState title={t('crmPublic.notFound')} />;
  if (!survey) return <Loading />;
  if (done) return <EmptyState title={t('crmPublic.npsThanks')} />;
  if (survey.answered) return <EmptyState title={t('crmPublic.npsAnswered')} />;
  const send = async () => {
    try {
      await answerPublicSurvey(token, { score: score!, comment: comment || null });
      setDone(true);
    } catch {
      setError(t('crmPublic.error'));
    }
  };
  return (
    <Shell>
      <Typography variant="h6" fontWeight={700}>
        {t('crmPublic.npsQuestion', { name: survey.firstName })}
      </Typography>
      {error && <Alert severity="error">{error}</Alert>}
      <ToggleButtonGroup exclusive value={score} onChange={(_, v: number | null) => v != null && setScore(v)} sx={{ flexWrap: 'wrap' }}>
        {Array.from({ length: 11 }, (_, i) => (
          <ToggleButton key={i} value={i} sx={{ minWidth: 40 }}>
            {i}
          </ToggleButton>
        ))}
      </ToggleButtonGroup>
      <Stack direction="row" sx={{ justifyContent: 'space-between' }}>
        <Typography variant="caption" color="text.secondary">
          {t('crmPublic.npsUnlikely')}
        </Typography>
        <Typography variant="caption" color="text.secondary">
          {t('crmPublic.npsLikely')}
        </Typography>
      </Stack>
      <TextField label={t('crmPublic.npsComment')} value={comment} onChange={(e) => setComment(e.target.value)} multiline minRows={2} slotProps={{ htmlInput: { maxLength: 1000 } }} />
      <Button variant="contained" size="large" disabled={score == null} onClick={() => void send()}>
        {t('crmPublic.npsSend')}
      </Button>
    </Shell>
  );
}
