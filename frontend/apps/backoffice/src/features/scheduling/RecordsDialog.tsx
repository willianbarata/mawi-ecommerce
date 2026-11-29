'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  addMyServiceRecord,
  addServiceRecord,
  okData,
  submitAppointmentForm,
  useGetAppointmentForms,
  useGetMyAppointmentForms,
  useListFormTemplates,
  useListMyServiceRecords,
  useListServiceRecords,
  type AppointmentDto,
  type FormTemplateDto,
} from '@orbe/api-client';
import { answerText, FormFiller, formComplete, ResponsiveDialog } from '@orbe/ui';
import { formatDate, formatTime } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';

/** "Pergunta:" — sem dobrar a pontuação quando a pergunta já termina em "?" ou ":". */
const label = (text: string) => (/[?:]$/.test(text.trim()) ? text.trim() : `${text.trim()}:`);

/**
 * Ficha e evolução do atendimento (F9-BE-10/FE-06). Dados sensíveis: só abre com scheduling.records.read e cada
 * abertura fica registrada na auditoria (no servidor).
 */
export function RecordsDialog({ appointment, canWrite, onClose, mode = 'admin' }: { appointment: AppointmentDto; canWrite: boolean; onClose: () => void; mode?: 'admin' | 'own' }) {
  const t = useTranslations('agenda');
  // Profissional (mode "own") usa as rotas /me, que só respondem para os próprios atendimentos.
  const own = mode === 'own';
  const adminForms = useGetAppointmentForms(appointment.id, { query: { enabled: !own } });
  const myForms = useGetMyAppointmentForms(appointment.id, { query: { enabled: own } });
  const adminRecords = useListServiceRecords(appointment.id, { query: { enabled: !own } });
  const myRecords = useListMyServiceRecords(appointment.id, { query: { enabled: own } });
  const formsQuery = own ? myForms : adminForms;
  const recordsQuery = own ? myRecords : adminRecords;
  const templates = okData(useListFormTemplates({ query: { enabled: !own } }).data) ?? [];
  const forms = okData(formsQuery.data);
  const records = okData(recordsQuery.data) ?? [];
  const [filling, setFilling] = useState<FormTemplateDto | null>(null);
  const [answers, setAnswers] = useState<Record<string, string>>({});
  const [consent, setConsent] = useState(false);
  const [notes, setNotes] = useState('');
  const [error, setError] = useState<string | null>(null);
  const labels = { yes: t('yes'), no: t('no'), signatureHint: t('signatureHint') };

  const run = async (fn: () => Promise<unknown>, after: () => void) => {
    try {
      await fn();
      setError(null);
      after();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog open title={`${t('recordsButton')} · ${appointment.customerName}`} onClose={onClose}>
      <Stack spacing={2} sx={{ minWidth: { sm: 520 } }}>
        <Alert severity="info">{t('recordsAudited')}</Alert>
        {error && <Alert severity="error">{error}</Alert>}

        {filling ? (
          <Paper variant="outlined" sx={{ p: 2 }}>
            <Stack spacing={2}>
              <Typography fontWeight={700}>{filling.name}</Typography>
              <FormFiller questions={filling.questions} answers={answers} onChange={setAnswers} labels={labels} />
              {filling.sensitive && <FormControlLabel control={<Checkbox checked={consent} onChange={(e) => setConsent(e.target.checked)} />} label={t('consentAccept', { text: filling.consentText ?? '' })} />}
              <Stack direction="row" spacing={1}>
                <Button
                  variant="contained"
                  disabled={!formComplete(filling.questions, answers) || (filling.sensitive && !consent)}
                  onClick={() => void run(() => submitAppointmentForm(appointment.id, filling.id, { answers, consentAccepted: consent }), () => { setFilling(null); void formsQuery.refetch(); })}
                >
                  {t('sendForm')}
                </Button>
                <Button onClick={() => setFilling(null)}>{t('cancel')}</Button>
              </Stack>
            </Stack>
          </Paper>
        ) : (
          (forms?.pending.length ?? 0) > 0 && (
            <Box>
              <Typography variant="subtitle2" gutterBottom>
                {t('pendingForms')}
              </Typography>
              <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                {forms!.pending.map((f) => (
                  <Button key={f.id} variant="outlined" disabled={!canWrite || own} onClick={() => { setFilling(f); setAnswers({}); setConsent(false); }}>
                    {t('fillForm')}: {f.name}
                  </Button>
                ))}
              </Stack>
            </Box>
          )
        )}

        {(forms?.responses ?? []).map((r) => {
          const questions = templates.find((x) => x.id === r.templateId)?.questions ?? [];
          return (
            <Paper key={r.id} variant="outlined" sx={{ p: 1.5 }}>
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 1 }}>
                <Typography fontWeight={700}>{r.templateName}</Typography>
                <Chip size="small" label={r.source === 'online' ? t('answeredOnline') : t('answeredPanel')} />
                <Typography variant="caption" color="text.secondary">
                  {formatDate(r.submittedAt)} {formatTime(r.submittedAt)}
                </Typography>
              </Stack>
              {Object.entries(r.answers).map(([id, value]) => {
                const question = questions.find((q) => q.id === id);
                return (
                  <Typography key={id} variant="body2">
                    <strong>{label(question?.label ?? id)}</strong> {answerText(question, value, labels)}
                  </Typography>
                );
              })}
            </Paper>
          );
        })}

        <Divider />
        <Typography variant="subtitle2">{t('evolution')}</Typography>
        {records.length === 0 && <Typography color="text.secondary">{t('noEvolution')}</Typography>}
        {records.map((r) => (
          <Paper key={r.id} variant="outlined" sx={{ p: 1.5 }}>
            <Typography variant="caption" color="text.secondary">
              {formatDate(r.recordedAt)} {formatTime(r.recordedAt)}
            </Typography>
            <Typography sx={{ whiteSpace: 'pre-wrap' }}>{r.notes}</Typography>
          </Paper>
        ))}
        {canWrite && (
          <Stack spacing={1}>
            <TextField multiline minRows={3} placeholder={t('evolutionPlaceholder')} value={notes} onChange={(e) => setNotes(e.target.value)} slotProps={{ htmlInput: { maxLength: 5000 } }} />
            <Box>
              <Button variant="contained" disabled={!notes.trim()} onClick={() => void run(() => (own ? addMyServiceRecord(appointment.id, { notes }) : addServiceRecord(appointment.id, { notes })), () => { setNotes(''); void recordsQuery.refetch(); })}>
                {t('addEvolution')}
              </Button>
            </Box>
          </Stack>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}
