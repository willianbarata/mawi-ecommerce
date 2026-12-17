'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiError, bookPublicClass, getPublicClasses, okData, type PublicClassDto } from '@mawi/api-client';
import { EmptyState, PhoneField } from '@mawi/ui';
import { formatDate, formatTime } from '@mawi/utils';
import { useEffect, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';

const localDate = (iso: string) => {
  const d = new Date(iso);
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
};

/** Aulas coletivas (F9-BE-11): próximas aulas com vagas; lotada → lista de espera da aula. */
export function ClassesView() {
  const [classes, setClasses] = useState<PublicClassDto[] | null>(null);
  const [selected, setSelected] = useState<PublicClassDto | null>(null);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [sending, setSending] = useState(false);
  const [result, setResult] = useState<{ ok: boolean; text: string } | null>(null);

  const load = () => getPublicClasses().then((r) => setClasses(okData(r) ?? [])).catch(() => setClasses([]));
  useEffect(() => {
    void load();
  }, []);

  const book = async () => {
    if (!selected) return;
    setSending(true);
    setResult(null);
    try {
      const r = okData(await bookPublicClass(selected.id, { customerName: name, customerPhone: phone }));
      setResult({ ok: true, text: r?.status === 'Waitlisted' ? t('booking.classWaitlisted') : t('booking.classBooked') });
      setSelected(null);
      void load();
    } catch (e) {
      setResult({ ok: false, text: e instanceof ApiError && e.code === 'scheduling.already_booked' ? t('booking.alreadyBooked') : t('booking.error') });
    } finally {
      setSending(false);
    }
  };

  if (!classes) {
    return (
      <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
        <CircularProgress />
      </Box>
    );
  }

  const days = [...new Set(classes.map((c) => localDate(c.startAt)))];
  return (
    <Container maxWidth="sm" sx={{ py: { xs: 2, md: 4 } }}>
      <Typography variant="h4" component="h1" fontWeight={700}>
        {t('booking.classesTitle')}
      </Typography>
      <Typography color="text.secondary" sx={{ mb: 3 }}>
        {t('booking.classesSubtitle')}
      </Typography>
      {result && (
        <Alert severity={result.ok ? 'success' : 'error'} sx={{ mb: 2 }} onClose={() => setResult(null)}>
          {result.text}
        </Alert>
      )}
      {classes.length === 0 && <EmptyState title={t('booking.noClasses')} />}
      {days.map((d) => (
        <Box key={d} sx={{ mb: 3 }}>
          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {formatDate(`${d}T12:00:00`)}
          </Typography>
          <Stack spacing={1}>
            {classes
              .filter((c) => localDate(c.startAt) === d)
              .map((c) => (
                <Card key={c.id} variant="outlined" sx={{ p: 1.5, borderColor: selected?.id === c.id ? 'primary.main' : 'divider', borderWidth: selected?.id === c.id ? 2 : 1 }}>
                  <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Typography fontWeight={700} sx={{ width: 104 }}>
                      {formatTime(c.startAt)}–{formatTime(c.endAt)}
                    </Typography>
                    <Box sx={{ flex: 1, minWidth: 160 }}>
                      <Typography fontWeight={600}>{c.name}</Typography>
                      <Typography variant="body2" color="text.secondary">
                        {t('booking.with', { name: c.professionalName })}
                      </Typography>
                    </Box>
                    <Chip size="small" color={c.spotsLeft > 0 ? 'success' : 'warning'} label={c.spotsLeft > 0 ? t('booking.spotsLeft', { count: c.spotsLeft }) : t('booking.full')} />
                    <Button variant={selected?.id === c.id ? 'contained' : 'outlined'} onClick={() => setSelected(c)}>
                      {c.spotsLeft > 0 ? t('booking.reserve') : t('booking.joinClassWaitlist')}
                    </Button>
                  </Stack>
                  {selected?.id === c.id && (
                    <Stack spacing={1.5} sx={{ mt: 1.5 }}>
                      <TextField label={t('booking.name')} value={name} onChange={(e) => setName(e.target.value)} autoComplete="name" />
                      <PhoneField label={t('booking.phone')} value={phone} onChange={setPhone} />
                      <Button variant="contained" disabled={sending || !name.trim() || phone.replace(/\D/g, '').length < 10} onClick={() => void book()}>
                        {c.spotsLeft > 0 ? t('booking.reserve') : t('booking.joinClassWaitlist')}
                      </Button>
                    </Stack>
                  )}
                </Card>
              ))}
          </Stack>
        </Box>
      ))}
    </Container>
  );
}
