'use client';

import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';

/** Pergunta de ficha/anamnese (F9-BE-10): text, yesno, choice, scale (0 a 10) ou signature. */
export interface FormFillerQuestion {
  id: string;
  label: string;
  type: string;
  options?: string[] | null;
  required: boolean;
}

export interface FormFillerLabels {
  yes: string;
  no: string;
  signatureHint: string;
}

/** Todas as obrigatórias respondidas? (o servidor valida de novo os valores). */
export function formComplete(questions: FormFillerQuestion[], answers: Record<string, string>): boolean {
  return questions.every((q) => !q.required || (answers[q.id] ?? '').trim().length > 0);
}

/** Texto legível de uma resposta (sim/não traduzidos). */
export function answerText(question: FormFillerQuestion | undefined, value: string, labels: Pick<FormFillerLabels, 'yes' | 'no'>): string {
  if (question?.type === 'yesno') return value === 'yes' ? labels.yes : value === 'no' ? labels.no : value;
  return value;
}

/** Preenchimento de ficha: um campo por pergunta, conforme o tipo. Textos vêm do app (i18n). */
export function FormFiller({ questions, answers, onChange, labels }: { questions: FormFillerQuestion[]; answers: Record<string, string>; onChange: (answers: Record<string, string>) => void; labels: FormFillerLabels }) {
  const set = (id: string, value: string) => onChange({ ...answers, [id]: value });
  return (
    <Stack spacing={2}>
      {questions.map((q) => {
        const label = q.required ? `${q.label} *` : q.label;
        const value = answers[q.id] ?? '';
        if (q.type === 'yesno') {
          return (
            <Stack key={q.id} spacing={0.5}>
              <Typography variant="body2">{label}</Typography>
              <ToggleButtonGroup exclusive size="small" value={value || null} onChange={(_, v: string | null) => set(q.id, v ?? '')}>
                <ToggleButton value="yes">{labels.yes}</ToggleButton>
                <ToggleButton value="no">{labels.no}</ToggleButton>
              </ToggleButtonGroup>
            </Stack>
          );
        }
        if (q.type === 'choice' || q.type === 'scale') {
          const options = q.type === 'scale' ? Array.from({ length: 11 }, (_, i) => String(i)) : (q.options ?? []);
          return (
            <TextField key={q.id} select label={label} value={value} onChange={(e) => set(q.id, e.target.value)}>
              {options.map((o) => (
                <MenuItem key={o} value={o}>
                  {o}
                </MenuItem>
              ))}
            </TextField>
          );
        }
        return (
          <TextField
            key={q.id}
            label={label}
            value={value}
            onChange={(e) => set(q.id, e.target.value)}
            multiline={q.type === 'text'}
            minRows={q.type === 'text' ? 2 : undefined}
            helperText={q.type === 'signature' ? labels.signatureHint : undefined}
            slotProps={{ htmlInput: { maxLength: q.type === 'signature' ? 120 : 2000 } }}
          />
        );
      })}
    </Stack>
  );
}
