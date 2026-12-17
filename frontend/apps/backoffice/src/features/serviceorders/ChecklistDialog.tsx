'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { okData, saveServiceOrderChecklist, uploadFile, type ChecklistTemplateDto, type ServiceOrderDto } from '@mawi/api-client';
import { ImageUploader, ResponsiveDialog, SignaturePad } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { DAMAGE_ZONES } from './serviceOrders';

type T = ReturnType<typeof useTranslations<'serviceOrders'>>;

const PURPOSE = 'service_order_photo';

export type ChecklistUpload = (file: Blob, name: string) => Promise<{ id: string; url: string } | null>;
export type ChecklistSubmit = (answers: Record<string, string>, signedBy: string | null) => Promise<void>;

/** Envio direto pelo painel (com internet). */
const panelUpload: ChecklistUpload = async (file, name) => {
  const r = okData(await uploadFile({ file: new File([file], name, { type: file.type || 'image/png' }) }, { purpose: PURPOSE }));
  return r ? { id: r.id, url: r.variants.find((v) => v.name === 'thumb')?.url ?? r.url ?? '' } : null;
};

/**
 * Preenche o checklist da OS (F10-FE-02): fotos e assinatura viram arquivos privados da OS. O app do técnico passa
 * upload/submit que guardam na fila offline (CA-SO-05).
 */
export function ChecklistDialog({ os, template, t, onClose, onSaved, upload = panelUpload, submit }: { os: ServiceOrderDto; template: ChecklistTemplateDto; t: T; onClose: () => void; onSaved: () => void; upload?: ChecklistUpload; submit?: ChecklistSubmit }) {
  const previous = os.checklists.find((c) => c.templateId === template.id);
  const [answers, setAnswers] = useState<Record<string, string>>({ ...(previous?.answers ?? {}) });
  const [thumbs, setThumbs] = useState<Record<string, string>>(() =>
    Object.fromEntries(Object.entries(os.files).map(([id, f]) => [id, f.thumbnail ?? f.url ?? ''])),
  );
  const [signatures, setSignatures] = useState<Record<string, Blob | null>>({});
  const [signedBy, setSignedBy] = useState(previous?.signedBy ?? os.customerName);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (key: string, value: string) => setAnswers((a) => ({ ...a, [key]: value }));
  const ids = (key: string) => (answers[key] ?? '').split(',').filter(Boolean);

  const store = async (file: Blob, name: string) => {
    const r = await upload(file, name);
    if (r) setThumbs((m) => ({ ...m, [r.id]: r.url }));
    return r?.id ?? null;
  };

  const addPhotos = async (key: string, files: File[]) => {
    setBusy(true);
    try {
      const added: string[] = [];
      for (const f of files.slice(0, 10 - ids(key).length)) {
        const id = await store(f, f.name);
        if (id) added.push(id);
      }
      set(key, [...ids(key), ...added].join(','));
    } catch (e) {
      setError(apiMessage(e, t('error')));
    } finally {
      setBusy(false);
    }
  };

  const save = async () => {
    setBusy(true);
    try {
      const final = { ...answers };
      for (const [key, blob] of Object.entries(signatures)) {
        if (blob) {
          const id = await store(blob, 'assinatura.png');
          if (id) final[key] = id;
        } else if (blob === null) {
          delete final[key];
        }
      }
      if (submit) await submit(final, signedBy || null);
      else await saveServiceOrderChecklist(os.id, template.id, { answers: final, signedBy: signedBy || null });
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    } finally {
      setBusy(false);
    }
  };

  const missing = template.fields.some((f) => f.required && (f.type === 'Signature' ? !signatures[f.key] && !answers[f.key] : !answers[f.key]));

  return (
    <ResponsiveDialog
      open
      title={`${template.name} · ${t(`stage_${template.stage as 'Entry'}`)}`}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={busy || missing} onClick={() => void save()}>
          {t('saveChecklist')}
        </Button>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 520 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        {template.fields.map((f) => (
          <Stack key={f.key} spacing={0.75}>
            {f.type !== 'Text' && f.type !== 'Number' && (
              <Typography variant="subtitle2">
                {f.label}
                {f.required ? ' *' : ''}
              </Typography>
            )}
            {f.type === 'YesNo' && (
              <ToggleButtonGroup exclusive size="small" value={answers[f.key] ?? null} onChange={(_, v: string | null) => v && set(f.key, v)}>
                <ToggleButton value="yes">{t('yes')}</ToggleButton>
                <ToggleButton value="no">{t('no')}</ToggleButton>
                <ToggleButton value="na">{t('na')}</ToggleButton>
              </ToggleButtonGroup>
            )}
            {f.type === 'Text' && <TextField label={`${f.label}${f.required ? ' *' : ''}`} value={answers[f.key] ?? ''} onChange={(e) => set(f.key, e.target.value)} multiline slotProps={{ htmlInput: { maxLength: 1000 } }} />}
            {f.type === 'Number' && (
              <TextField label={`${f.label}${f.required ? ' *' : ''}`} value={answers[f.key] ?? ''} onChange={(e) => set(f.key, e.target.value.replace(',', '.').replace(/[^0-9.]/g, ''))} slotProps={{ htmlInput: { inputMode: 'decimal' } }} />
            )}
            {f.type === 'Photo' && (
              <ImageUploader
                images={ids(f.key).map((id) => ({ id, url: thumbs[id] ?? '' }))}
                onAdd={(files) => void addPhotos(f.key, files)}
                onRemove={(id) => set(f.key, ids(f.key).filter((x) => x !== id).join(','))}
                label={t('addPhotos')}
              />
            )}
            {f.type === 'Signature' && (
              <>
                {answers[f.key] && signatures[f.key] === undefined && thumbs[answers[f.key]!] && <img src={thumbs[answers[f.key]!]} alt={f.label} style={{ maxHeight: 80, alignSelf: 'flex-start' }} />}
                <SignaturePad label={t('signHere')} clearLabel={t('clearSignature')} onChange={(blob) => setSignatures((s) => ({ ...s, [f.key]: blob }))} />
                <TextField size="small" label={t('signedBy')} value={signedBy} onChange={(e) => setSignedBy(e.target.value)} />
              </>
            )}
            {f.type === 'Damage' && (
              <>
                <Typography variant="body2" color="text.secondary">
                  {t('damageHint')}
                </Typography>
                <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap' }}>
                  {DAMAGE_ZONES.map((z) => {
                    const on = ids(f.key).includes(z);
                    return (
                      <Chip
                        key={z}
                        label={t(`zone_${z}`)}
                        color={on ? 'warning' : 'default'}
                        variant={on ? 'filled' : 'outlined'}
                        onClick={() => set(f.key, (on ? ids(f.key).filter((x) => x !== z) : [...ids(f.key), z]).join(','))}
                      />
                    );
                  })}
                </Stack>
              </>
            )}
          </Stack>
        ))}
      </Stack>
    </ResponsiveDialog>
  );
}
