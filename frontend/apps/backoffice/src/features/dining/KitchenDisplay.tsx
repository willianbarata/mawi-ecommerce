'use client';

import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ThemeProvider, createTheme, useTheme } from '@mui/material/styles';
import { advanceKitchenTicket, okData, useGetDiningSettings, useListKitchenStations, useListKitchenTickets, type KitchenTicketDto } from '@mawi/api-client';
import { EmptyState } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useEffect, useMemo, useRef, useState } from 'react';
import { arrivals, minutesSince, nextTicketStatus, ticketTone } from './dining';

const TONE_COLOR = { ok: 'success.main', warn: 'warning.main', late: 'error.main' } as const;

/** Bipe curto gerado no navegador (sem arquivo de áudio) quando chega pedido novo. */
function beep(ctx: { current: AudioContext | null }) {
  try {
    ctx.current ??= new AudioContext();
    const audio = ctx.current;
    const osc = audio.createOscillator();
    const gain = audio.createGain();
    osc.frequency.value = 660;
    gain.gain.setValueAtTime(0.3, audio.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.001, audio.currentTime + 0.35);
    osc.connect(gain).connect(audio.destination);
    osc.start();
    osc.stop(audio.currentTime + 0.35);
  } catch {
    // Sem áudio: fica o destaque visual.
  }
}

/**
 * KDS (F8-FE-03): cards por praça com cores pelo tempo, complementos e observações destacados, toque para iniciar/pronto,
 * expedição com todas as praças (pronto → entregue), som de pedido novo e modo escuro.
 */
export function KitchenDisplay() {
  const t = useTranslations('dining');
  const base = useTheme();
  const [dark, setDark] = useState(true);
  const [sound, setSound] = useState(true);
  const [stationId, setStationId] = useState<string>('');
  const stations = okData(useListKitchenStations().data) ?? [];
  const settings = okData(useGetDiningSettings().data);
  const query = useListKitchenTickets(stationId ? { stationId } : undefined, { query: { refetchInterval: 4000 } });
  const tickets = useMemo(() => okData(query.data) ?? [], [query.data]);
  const [now, setNow] = useState(() => new Date());
  const seen = useRef<Set<string> | null>(null);
  const audio = useRef<AudioContext | null>(null);

  useEffect(() => {
    const id = setInterval(() => setNow(new Date()), 15000);
    return () => clearInterval(id);
  }, []);

  useEffect(() => {
    const ids = tickets.map((x) => x.id);
    if (seen.current && sound && arrivals(seen.current, ids).length > 0) beep(audio);
    seen.current = new Set(ids);
  }, [tickets, sound]);

  const theme = useMemo(() => (dark ? createTheme({ palette: { mode: 'dark', primary: base.palette.primary, secondary: base.palette.secondary } }) : base), [dark, base]);
  const expedition = !stationId;

  const advance = async (ticket: KitchenTicketDto) => {
    const next = nextTicketStatus(ticket.status);
    if (!next || (next === 'Done' && !expedition && ticket.status !== 'Ready')) return;
    await advanceKitchenTicket(ticket.id, { status: next });
    void query.refetch();
  };

  return (
    <ThemeProvider theme={theme}>
      <Box sx={{ bgcolor: 'background.default', color: 'text.primary', minHeight: '100dvh', p: { xs: 1.5, md: 2 } }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} alignItems={{ sm: 'center' }} sx={{ mb: 2 }}>
          <Typography variant="h5" fontWeight={800} sx={{ flex: 1 }}>
            {t('kdsTitle')}
          </Typography>
          <TextField select size="small" label={t('station')} value={stationId} onChange={(e) => setStationId(e.target.value)} sx={{ minWidth: 220 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
            <MenuItem value="">{t('expedition')}</MenuItem>
            {stations.map((s) => (
              <MenuItem key={s.id} value={s.id}>
                {s.name}
              </MenuItem>
            ))}
          </TextField>
          <FormControlLabel control={<Switch checked={sound} onChange={(e) => setSound(e.target.checked)} />} label={t('sound')} />
          <FormControlLabel control={<Switch checked={dark} onChange={(e) => setDark(e.target.checked)} />} label={t('darkMode')} />
        </Stack>

        {tickets.length === 0 ? (
          <EmptyState title={t('noTickets')} />
        ) : (
          <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, 1fr)', md: 'repeat(3, 1fr)', xl: 'repeat(5, 1fr)' } }}>
            {tickets.map((ticket) => {
              const toneKey = ticketTone(ticket.createdAt, now, settings?.kdsWarnMinutes ?? 10, settings?.kdsLateMinutes ?? 20);
              const next = nextTicketStatus(ticket.status);
              return (
                <Card key={ticket.id} variant="outlined" sx={{ borderTop: 6, borderTopColor: TONE_COLOR[toneKey], display: 'flex', flexDirection: 'column' }} data-testid="kds-ticket">
                  <CardContent sx={{ flex: 1 }}>
                    <Stack direction="row" justifyContent="space-between" alignItems="baseline">
                      <Typography variant="h6" fontWeight={800}>
                        {ticket.label}
                      </Typography>
                      <Typography fontWeight={700} color={TONE_COLOR[toneKey]}>
                        {t('minutes', { count: minutesSince(ticket.createdAt, now) })}
                      </Typography>
                    </Stack>
                    <Typography variant="caption" color="text.secondary">
                      {expedition ? `${ticket.stationName} · ` : ''}
                      {t(`ticket${ticket.status as 'New'}`)}
                    </Typography>
                    <Stack spacing={1} sx={{ mt: 1 }}>
                      {ticket.items.map((i, index) => (
                        <Box key={`${i.sourceItemId ?? index}`} sx={{ opacity: i.canceled ? 0.5 : 1 }}>
                          <Typography fontWeight={700} fontSize={18} sx={{ textDecoration: i.canceled ? 'line-through' : 'none' }}>
                            {i.quantity} × {i.name}
                          </Typography>
                          {i.modifiers.map((m) => (
                            <Typography key={m} variant="body2" fontWeight={600}>
                              + {m}
                            </Typography>
                          ))}
                          {i.notes && (
                            <Typography variant="body2" color="error.main" fontWeight={700}>
                              {i.notes}
                            </Typography>
                          )}
                        </Box>
                      ))}
                    </Stack>
                  </CardContent>
                  {next && (next !== 'Done' || expedition) && (
                    <Button variant="contained" size="large" color={next === 'Ready' ? 'success' : next === 'Done' ? 'secondary' : 'primary'} sx={{ borderRadius: 0, py: 1.5 }} onClick={() => void advance(ticket)}>
                      {next === 'Preparing' ? t('start') : next === 'Ready' ? t('ready') : t('delivered')}
                    </Button>
                  )}
                </Card>
              );
            })}
          </Box>
        )}
      </Box>
    </ThemeProvider>
  );
}
