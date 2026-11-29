'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { createFormTemplate, okData, updateFormTemplate, useListBookableServices, useListFormTemplates, type FormTemplateDto } from '@orbe/api-client';
import { EmptyState, ResponsiveDialog } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { useEffect, useState } from 'react';
import { apiMessage } from '@/features/storefront/store';

type T = ReturnType<typeof useTranslations<'agenda'>>;

const TYPES = ['text', 'yesno', 'choice', 'scale', 'signature'] as const;

interface QuestionDraft {
  id: string;
  label: string;
  type: string;
  options: string;
  required: boolean;
}

interface Draft {
  id: string | null;
  name: string;
  sensitive: boolean;
  consentText: string;
  serviceItemIds: string[];
  isActive: boolean;
  questions: QuestionDraft[];
}

const newQuestion = (n: number): QuestionDraft => ({ id: `q${n}${Math.random().toString(36).slice(2, 6)}`, label: '', type: 'text', options: '', required: false });

const toDraft = (f: FormTemplateDto | null): Draft =>
  f
    ? { id: f.id, name: f.name, sensitive: f.sensitive, consentText: f.consentText ?? '', serviceItemIds: f.serviceItemIds, isActive: f.isActive, questions: f.questions.map((q) => ({ id: q.id, label: q.label, type: q.type, options: (q.options ?? []).join(', '), required: q.required })) }
    : { id: null, name: '', sensitive: true, consentText: '', serviceItemIds: [], isActive: true, questions: [newQuestion(1)] };

/** Fichas/anamnese (F9-BE-10): perguntas configuráveis, vinculadas a serviços; ficha sensível exige consentimento. */
export function FormsPanel() {
  const t = useTranslations('agenda');
  const query = useListFormTemplates();
  const forms = okData(query.data) ?? [];
  const services = okData(useListBookableServices().data) ?? [];
  const [editing, setEditing] = useState<FormTemplateDto | null | 'new'>(null);
  const serviceName = (id: string) => services.find((s) => s.itemId === id)?.name ?? '';

  return (
    <Stack spacing={1.5}>
      <Alert severity="info">{t('recordsAudited')}</Alert>
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('newForm')}
        </Button>
      </Box>
      {forms.length === 0 && <EmptyState title={t('formsEmpty')} />}
      {forms.map((f) => (
        <Paper key={f.id} variant="outlined" onClick={() => setEditing(f)} sx={{ p: 1.5, cursor: 'pointer', opacity: f.isActive ? 1 : 0.5 }}>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            <Typography fontWeight={700}>{f.name}</Typography>
            {f.sensitive && <Chip size="small" color="warning" label={t('sensitiveChip')} />}
            <Typography variant="body2" color="text.secondary">
              {t('formQuestionsCount', { count: f.questions.length })}
              {f.serviceItemIds.length > 0 ? ` · ${f.serviceItemIds.map(serviceName).join(', ')}` : ''}
            </Typography>
          </Stack>
        </Paper>
      ))}
      {editing && <FormEditor form={editing === 'new' ? null : editing} services={services.map((s) => ({ id: s.itemId, name: s.name }))} t={t} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); void query.refetch(); }} />}
    </Stack>
  );
}

function FormEditor({ form, services, t, onClose, onSaved }: { form: FormTemplateDto | null; services: { id: string; name: string }[]; t: T; onClose: () => void; onSaved: () => void }) {
  const [draft, setDraft] = useState<Draft>(toDraft(form));
  const [error, setError] = useState<string | null>(null);
  useEffect(() => setDraft(toDraft(form)), [form]);

  const setQuestion = (index: number, patch: Partial<QuestionDraft>) => setDraft({ ...draft, questions: draft.questions.map((q, i) => (i === index ? { ...q, ...patch } : q)) });
  const save = async () => {
    const body = {
      id: draft.id,
      name: draft.name,
      sensitive: draft.sensitive,
      consentText: draft.sensitive ? draft.consentText : null,
      serviceItemIds: draft.serviceItemIds,
      isActive: draft.isActive,
      questions: draft.questions.map((q) => ({
        id: q.id,
        label: q.label,
        type: q.type,
        required: q.required,
        options: q.type === 'choice' ? q.options.split(',').map((o) => o.trim()).filter(Boolean) : null,
      })),
    };
    try {
      if (draft.id) await updateFormTemplate(draft.id, body);
      else await createFormTemplate(body);
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog
      open
      title={form ? form.name : t('newForm')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!draft.name.trim() || draft.questions.length === 0} onClick={() => void save()}>
          {t('save')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 }, maxWidth: '100%' }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('formName')} value={draft.name} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
        <TextField
          select
          label={t('formServices')}
          value={draft.serviceItemIds}
          onChange={(e) => setDraft({ ...draft, serviceItemIds: e.target.value as unknown as string[] })}
          slotProps={{ select: { multiple: true, renderValue: (v) => (v as string[]).map((id) => services.find((s) => s.id === id)?.name ?? '').join(', ') } }}
        >
          {services.map((s) => (
            <MenuItem key={s.id} value={s.id}>
              {s.name}
            </MenuItem>
          ))}
        </TextField>
        <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
          <FormControlLabel control={<Switch checked={draft.sensitive} onChange={(e) => setDraft({ ...draft, sensitive: e.target.checked })} />} label={t('formSensitive')} />
          {draft.id && <FormControlLabel control={<Switch checked={draft.isActive} onChange={(e) => setDraft({ ...draft, isActive: e.target.checked })} />} label={t('resourceActive')} />}
        </Stack>
        {draft.sensitive && <TextField label={t('consentText')} value={draft.consentText} onChange={(e) => setDraft({ ...draft, consentText: e.target.value })} multiline minRows={2} />}

        <Typography variant="subtitle2">{t('questions')}</Typography>
        {draft.questions.map((q, i) => (
          <Paper key={q.id} variant="outlined" sx={{ p: 1.25 }}>
            <Stack spacing={1}>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }} flexWrap="wrap" useFlexGap>
                <TextField size="small" label={t('questionLabel')} value={q.label} onChange={(e) => setQuestion(i, { label: e.target.value })} sx={{ flex: '1 1 220px', minWidth: 0 }} />
                <TextField select size="small" label={t('questionType')} value={q.type} onChange={(e) => setQuestion(i, { type: e.target.value })} sx={{ width: { sm: 170 }, flexShrink: 0 }}>
                  {TYPES.map((type) => (
                    <MenuItem key={type} value={type}>
                      {t(`type_${type}`)}
                    </MenuItem>
                  ))}
                </TextField>
                <FormControlLabel sx={{ flexShrink: 0 }} control={<Checkbox checked={q.required} onChange={(e) => setQuestion(i, { required: e.target.checked })} />} label={t('questionRequired')} />
                <IconButton aria-label={t('removeQuestion')} onClick={() => setDraft({ ...draft, questions: draft.questions.filter((_, k) => k !== i) })}>
                  <DeleteOutlineIcon />
                </IconButton>
              </Stack>
              {q.type === 'choice' && <TextField size="small" label={t('questionOptions')} value={q.options} onChange={(e) => setQuestion(i, { options: e.target.value })} />}
            </Stack>
          </Paper>
        ))}
        <Box>
          <Button startIcon={<AddIcon />} onClick={() => setDraft({ ...draft, questions: [...draft.questions, newQuestion(draft.questions.length + 1)] })}>
            {t('addQuestion')}
          </Button>
        </Box>
      </Stack>
    </ResponsiveDialog>
  );
}
