'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import FormControlLabel from '@mui/material/FormControlLabel';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  ApiError,
  cancelPublicAppointment,
  confirmPublicAppointment,
  getPublicAppointment,
  getPublicAppointmentForms,
  getPublicBookingProfessionals,
  getPublicBookingServices,
  getPublicBookingSlots,
  joinPublicWaitlist,
  okData,
  placePublicAppointment,
  reschedulePublicAppointment,
  submitPublicAppointmentForm,
  type PublicAppointmentDto,
  type PublicFormDto,
  type PublicBookingServiceDto,
  type PublicProfessionalDto,
  type SlotDto,
} from '@mawi/api-client';
import { EmptyState, FormFiller, formComplete, PhoneField } from '@mawi/ui';
import { formatDate, formatMoney, formatTime } from '@mawi/utils';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';

const localDate = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
const days = (n: number) => Array.from({ length: n }, (_, i) => localDate(new Date(Date.now() + i * 86400000)));

/** Agendamento online (F9-FE-04): serviço → profissional → data → horário → identificação → confirmação. */
export function BookingView() {
  const router = useRouter();
  const [services, setServices] = useState<PublicBookingServiceDto[] | null>(null);
  const [service, setService] = useState<PublicBookingServiceDto | null>(null);
  const [professionals, setProfessionals] = useState<PublicProfessionalDto[]>([]);
  const [professionalId, setProfessionalId] = useState<string>('');
  const [variantId, setVariantId] = useState<string>('');
  const [date, setDate] = useState(localDate(new Date()));
  const [slots, setSlots] = useState<SlotDto[] | null>(null);
  const [start, setStart] = useState<string | null>(null);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);
  const [waitlisted, setWaitlisted] = useState(false);
  const [address, setAddress] = useState('');

  useEffect(() => {
    getPublicBookingServices().then((r) => setServices(okData(r) ?? [])).catch(() => setServices([]));
  }, []);

  useEffect(() => {
    if (!service) return;
    setProfessionalId('');
    setVariantId('');
    getPublicBookingProfessionals({ serviceId: service.itemId }).then((r) => setProfessionals(okData(r) ?? [])).catch(() => setProfessionals([]));
  }, [service]);

  const needsVariant = Boolean(service && service.variants.length > 0 && !variantId);
  const variant = service?.variants.find((v) => v.variantId === variantId);
  const price = variant?.price ?? service?.price ?? 0;

  useEffect(() => {
    if (!service || needsVariant) return;
    setSlots(null);
    setStart(null);
    setWaitlisted(false);
    getPublicBookingSlots({ serviceId: service.itemId, professionalId: professionalId || undefined, date, variantId: variantId || undefined })
      .then((r) => setSlots(okData(r) ?? []))
      .catch(() => setSlots([]));
  }, [service, professionalId, date, variantId, needsVariant]);

  const book = async () => {
    if (!service || !start) return;
    setSending(true);
    setError(null);
    try {
      const r = okData(await placePublicAppointment({ serviceItemId: service.itemId, professionalId: professionalId || null, startAt: start, customerName: name, customerPhone: phone, notes: null, address: service.atHome ? address : null, variantId: variantId || null }));
      if (r) router.push(`/reserva/${r.token}`);
    } catch (e) {
      setError(e instanceof ApiError && e.code === 'scheduling.slot_taken' ? t('booking.taken') : t('booking.error'));
      if (e instanceof ApiError && e.code === 'scheduling.slot_taken') setDate((d) => d);
    } finally {
      setSending(false);
    }
  };

  /** F9-BE-06: dia sem vaga → lista de espera, avisada quando abrir horário. */
  const joinWaitlist = async () => {
    if (!service) return;
    setSending(true);
    setError(null);
    try {
      await joinPublicWaitlist({ serviceItemId: service.itemId, professionalId: professionalId || null, date, customerName: name, customerPhone: phone });
      setWaitlisted(true);
    } catch {
      setError(t('booking.error'));
    } finally {
      setSending(false);
    }
  };
  const contactOk = name.trim().length > 0 && phone.replace(/\D/g, '').length >= 10;

  if (!services) {
    return (
      <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
        <CircularProgress />
      </Box>
    );
  }
  if (services.length === 0) return <EmptyState title={t('booking.unavailable')} />;

  return (
    <Container maxWidth="sm" sx={{ py: { xs: 2, md: 4 } }}>
      <Typography variant="h4" component="h1" fontWeight={700}>
        {t('booking.title')}
      </Typography>
      <Typography color="text.secondary" sx={{ mb: 3 }}>
        {t('booking.subtitle')}
      </Typography>

      <Typography variant="subtitle1" fontWeight={700} gutterBottom>
        {t('booking.service')}
      </Typography>
      <Stack spacing={1} sx={{ mb: 3 }}>
        {services.map((s) => (
          <Card key={s.itemId} variant="outlined" sx={{ borderColor: service?.itemId === s.itemId ? 'primary.main' : 'divider', borderWidth: service?.itemId === s.itemId ? 2 : 1 }}>
            <CardActionArea onClick={() => setService(s)} sx={{ p: 1.5, display: 'flex', justifyContent: 'space-between' }}>
              <Box>
                <Typography fontWeight={600}>{s.name}</Typography>
                <Typography variant="body2" color="text.secondary">
                  {s.durationMinutes} min{s.atHome ? ` · ${t('booking.atHome')}` : ''}
                </Typography>
              </Box>
              <Typography fontWeight={700}>{formatMoney(s.price)}</Typography>
            </CardActionArea>
          </Card>
        ))}
      </Stack>

      {service && (
        <>
          {service.variants.length > 0 && (
            <>
              <Typography variant="subtitle1" fontWeight={700} gutterBottom>
                {t('booking.variant')}
              </Typography>
              <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 3 }}>
                {service.variants.map((v) => (
                  <Chip key={v.variantId} label={`${v.label} · ${v.durationMinutes} min · ${formatMoney(v.price)}`} color={variantId === v.variantId ? 'primary' : 'default'} onClick={() => setVariantId(v.variantId)} />
                ))}
              </Stack>
            </>
          )}
          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('booking.professional')}
          </Typography>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 3 }}>
            <Chip label={t('booking.any')} color={!professionalId ? 'primary' : 'default'} onClick={() => setProfessionalId('')} />
            {professionals.map((p) => (
              <Chip key={p.id} label={p.name} color={professionalId === p.id ? 'primary' : 'default'} onClick={() => setProfessionalId(p.id)} />
            ))}
          </Stack>

          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('booking.date')}
          </Typography>
          <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', pb: 1, mb: 2 }}>
            {days(21).map((d) => (
              <Chip key={d} label={formatDate(`${d}T12:00:00`).slice(0, 5)} color={date === d ? 'primary' : 'default'} onClick={() => setDate(d)} />
            ))}
          </Stack>

          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('booking.times')}
          </Typography>
          {needsVariant ? (
            <Typography color="text.secondary" sx={{ mb: 2 }}>
              {t('booking.pickVariant')}
            </Typography>
          ) : !slots ? (
            <CircularProgress size={24} />
          ) : slots.length === 0 ? (
            <Stack spacing={1.5} sx={{ mb: 2 }}>
              <Typography color="text.secondary">{t('booking.noTimes')}</Typography>
              <Card variant="outlined">
                <Stack spacing={1.5} sx={{ p: 2 }}>
                  <Typography fontWeight={700}>{t('booking.waitlistTitle')}</Typography>
                  {waitlisted ? (
                    <Alert severity="success">{t('booking.waitlistDone')}</Alert>
                  ) : (
                    <>
                      <Typography variant="body2" color="text.secondary">
                        {t('booking.waitlistHint')}
                      </Typography>
                      {error && <Alert severity="error">{error}</Alert>}
                      <TextField label={t('booking.name')} value={name} onChange={(e) => setName(e.target.value)} autoComplete="name" />
                      <PhoneField label={t('booking.phone')} value={phone} onChange={setPhone} />
                      <Button variant="outlined" disabled={sending || !contactOk} onClick={() => void joinWaitlist()}>
                        {t('booking.waitlistJoin')}
                      </Button>
                    </>
                  )}
                </Stack>
              </Card>
            </Stack>
          ) : (
            <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(84px, 1fr))', gap: 1, mb: 3 }}>
              {slots.map((s) => (
                <Button key={s.start} variant={start === s.start ? 'contained' : 'outlined'} onClick={() => setStart(s.start)}>
                  {formatTime(s.start)}
                </Button>
              ))}
            </Box>
          )}
        </>
      )}

      {start && (
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label={t('booking.name')} value={name} onChange={(e) => setName(e.target.value)} autoComplete="name" />
          <PhoneField label={t('booking.phone')} value={phone} onChange={setPhone} />
          {service?.atHome && <TextField label={t('booking.address')} value={address} onChange={(e) => setAddress(e.target.value)} autoComplete="street-address" required />}
          {service && service.depositPercent > 0 && <Alert severity="info">{t('booking.deposit', { value: formatMoney((price * service.depositPercent) / 100), minutes: 15 })}</Alert>}
          <Button variant="contained" size="large" disabled={sending || !contactOk || (Boolean(service?.atHome) && !address.trim())} onClick={() => void book()}>
            {t('booking.confirm')}
          </Button>
        </Stack>
      )}
    </Container>
  );
}

/** Minha reserva: ver, confirmar presença (CA-SCH-05) e cancelar dentro da política. */
export function ReservationView({ token }: { token: string }) {
  const [a, setA] = useState<PublicAppointmentDto | null>(null);
  const [missing, setMissing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [rescheduling, setRescheduling] = useState(false);

  useEffect(() => {
    getPublicAppointment(token).then((r) => (okData(r) ? setA(okData(r)!) : setMissing(true))).catch(() => setMissing(true));
  }, [token]);

  const act = async (fn: () => Promise<unknown>) => {
    try {
      const r = (await fn()) as { status: number; data: PublicAppointmentDto };
      if (r.status === 200) setA(r.data);
    } catch {
      setError(t('booking.error'));
    }
  };

  if (missing) return <EmptyState title={t('booking.notFound')} />;
  if (!a) {
    return (
      <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
        <CircularProgress />
      </Box>
    );
  }

  const active = ['Pending', 'Scheduled', 'Confirmed'].includes(a.status);
  return (
    <Container maxWidth="sm" sx={{ py: { xs: 3, md: 6 } }}>
      <Card variant="outlined">
        <Stack spacing={1.5} sx={{ p: { xs: 3, md: 4 } }}>
          <Typography variant="overline" color="text.secondary">
            {t('booking.yourBooking')}
          </Typography>
          <Typography variant="h5" fontWeight={700}>
            {a.serviceName}
          </Typography>
          <Typography>
            {formatDate(a.startAt)} · {formatTime(a.startAt)}–{formatTime(a.endAt)} · {t('booking.with', { name: a.professionalName })}
          </Typography>
          {a.address && <Typography color="text.secondary">{a.address}</Typography>}
          <Chip sx={{ alignSelf: 'flex-start' }} color={a.status === 'Confirmed' ? 'success' : a.status === 'Pending' ? 'warning' : 'default'} label={t(`booking.status${a.status as 'Scheduled'}`)} />
          {a.status === 'Pending' && <Alert severity="warning">{t('booking.deposit', { value: formatMoney(a.deposit), minutes: a.expiresAt ? Math.max(0, Math.round((new Date(a.expiresAt).getTime() - Date.now()) / 60000)) : 15 })}</Alert>}
          {error && <Alert severity="error">{error}</Alert>}
          {active && (
            <Stack direction="row" spacing={1}>
              {a.status === 'Scheduled' && (
                <Button variant="contained" onClick={() => void act(() => confirmPublicAppointment(token))}>
                  {t('booking.confirmPresence')}
                </Button>
              )}
              {a.canCancel ? (
                <>
                  <Button onClick={() => setRescheduling(true)}>{t('booking.reschedule')}</Button>
                  <Button color="error" onClick={() => void act(() => cancelPublicAppointment(token))}>
                    {t('booking.cancel')}
                  </Button>
                </>
              ) : (
                <Typography variant="body2" color="text.secondary">
                  {t('booking.cancelLate')}
                </Typography>
              )}
            </Stack>
          )}
        </Stack>
      </Card>
      {active && a.canCancel && rescheduling && (
        <Reschedule appointment={a} token={token} onDone={(updated) => { setA(updated); setRescheduling(false); }} onCancel={() => setRescheduling(false)} />
      )}
      {active && <PreAppointmentForms token={token} />}
    </Container>
  );
}

/** Remarcar pelo link (F9-FE-04): mesmo profissional, horários que o agendamento online ofereceria. */
function Reschedule({ appointment, token, onDone, onCancel }: { appointment: PublicAppointmentDto; token: string; onDone: (a: PublicAppointmentDto) => void; onCancel: () => void }) {
  const [date, setDate] = useState(localDate(new Date(appointment.startAt)));
  const [slots, setSlots] = useState<SlotDto[] | null>(null);
  const [start, setStart] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    setSlots(null);
    setStart(null);
    getPublicBookingSlots({ serviceId: appointment.serviceItemId, professionalId: appointment.professionalId, date })
      .then((r) => setSlots((okData(r) ?? []).filter((s) => s.start !== appointment.startAt)))
      .catch(() => setSlots([]));
  }, [appointment, date]);

  const confirm = async () => {
    if (!start) return;
    try {
      const r = okData(await reschedulePublicAppointment(token, { startAt: start }));
      if (r) onDone(r);
    } catch (e) {
      setError(e instanceof ApiError && e.code === 'scheduling.slot_taken' ? t('booking.taken') : t('booking.error'));
    }
  };

  return (
    <Card variant="outlined" sx={{ mt: 2 }}>
      <Stack spacing={1.5} sx={{ p: { xs: 3, md: 4 } }}>
        <Typography variant="h6" fontWeight={700}>
          {t('booking.reschedule')}
        </Typography>
        {error && <Alert severity="error">{error}</Alert>}
        <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', pb: 1 }}>
          {days(21).map((d) => (
            <Chip key={d} label={formatDate(`${d}T12:00:00`).slice(0, 5)} color={date === d ? 'primary' : 'default'} onClick={() => setDate(d)} />
          ))}
        </Stack>
        {!slots ? (
          <CircularProgress size={24} />
        ) : slots.length === 0 ? (
          <Typography color="text.secondary">{t('booking.noTimes')}</Typography>
        ) : (
          <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(84px, 1fr))', gap: 1 }}>
            {slots.map((s) => (
              <Button key={s.start} variant={start === s.start ? 'contained' : 'outlined'} onClick={() => setStart(s.start)}>
                {formatTime(s.start)}
              </Button>
            ))}
          </Box>
        )}
        <Stack direction="row" spacing={1}>
          <Button variant="contained" disabled={!start} onClick={() => void confirm()}>
            {t('booking.confirmReschedule')}
          </Button>
          <Button onClick={onCancel}>{t('booking.back')}</Button>
        </Stack>
      </Stack>
    </Card>
  );
}

/** Ficha pré-atendimento pelo link da reserva (F9-FE-06). As respostas vão cifradas e nunca voltam para esta página. */
function PreAppointmentForms({ token }: { token: string }) {
  const [forms, setForms] = useState<PublicFormDto[]>([]);
  const [open, setOpen] = useState<PublicFormDto | null>(null);
  const [answers, setAnswers] = useState<Record<string, string>>({});
  const [consent, setConsent] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const load = () => getPublicAppointmentForms(token).then((r) => setForms(okData(r) ?? [])).catch(() => setForms([]));
  useEffect(() => {
    void load();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token]);

  if (forms.length === 0) return null;
  const labels = { yes: t('booking.yes'), no: t('booking.no'), signatureHint: t('booking.signatureHint') };
  const send = async () => {
    if (!open) return;
    try {
      await submitPublicAppointmentForm(token, open.templateId, { answers, consentAccepted: consent });
      setMessage({ ok: true, text: t('booking.preFormSent') });
      setOpen(null);
      void load();
    } catch {
      setMessage({ ok: false, text: t('booking.error') });
    }
  };

  return (
    <Card variant="outlined" sx={{ mt: 2 }}>
      <Stack spacing={1.5} sx={{ p: { xs: 3, md: 4 } }}>
        <Typography variant="h6" fontWeight={700}>
          {t('booking.preForms')}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {t('booking.preFormsHint')}
        </Typography>
        {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
        {open ? (
          <Stack spacing={2}>
            <Typography fontWeight={700}>{open.name}</Typography>
            <FormFiller questions={open.questions} answers={answers} onChange={setAnswers} labels={labels} />
            {open.sensitive && <FormControlLabel control={<Checkbox checked={consent} onChange={(e) => setConsent(e.target.checked)} />} label={t('booking.consentLabel', { text: open.consentText ?? '' })} />}
            <Button variant="contained" disabled={!formComplete(open.questions, answers) || (open.sensitive && !consent)} onClick={() => void send()}>
              {t('booking.sendPreForm')}
            </Button>
          </Stack>
        ) : (
          forms.map((f) => (
            <Stack key={f.templateId} direction="row" spacing={1} alignItems="center" justifyContent="space-between" flexWrap="wrap" useFlexGap>
              <Box>
                <Typography fontWeight={600}>{f.name}</Typography>
                {f.answered && (
                  <Typography variant="body2" color="success.main">
                    {t('booking.answeredForm')}
                  </Typography>
                )}
              </Box>
              <Button variant={f.answered ? 'text' : 'contained'} onClick={() => { setOpen(f); setAnswers({}); setConsent(false); setMessage(null); }}>
                {t('booking.fillPreForm')}
              </Button>
            </Stack>
          ))
        )}
      </Stack>
    </Card>
  );
}
