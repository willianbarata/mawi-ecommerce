'use client';

import Alert from '@mui/material/Alert';
import AlertTitle from '@mui/material/AlertTitle';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormHelperText from '@mui/material/FormHelperText';
import LinearProgress from '@mui/material/LinearProgress';
import Stack from '@mui/material/Stack';
import Step from '@mui/material/Step';
import StepLabel from '@mui/material/StepLabel';
import Stepper from '@mui/material/Stepper';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import DownloadIcon from '@mui/icons-material/Download';
import PhotoLibraryIcon from '@mui/icons-material/PhotoLibrary';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import { ApiError, importCatalogItems, okData, uploadFile, type ImportPreviewItem, type ImportResult } from '@mawi/api-client';
import { PageContainer, PageHeader, ResponsiveList, StatCard, StatusChip } from '@mawi/ui';
import { formatMoney, formatQuantity } from '@mawi/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useMemo, useRef, useState } from 'react';
import { addPhotos, decodeCsv, imageMap, isSpreadsheet, itemStock, planPhotos, templateBlob, uploadPhotos, type PhotoFiles } from '@/features/catalog/importFile';

type Phase = 'file' | 'checking' | 'check' | 'uploading' | 'photosFailed' | 'saving' | 'done';

interface Note {
  id: string;
  line: number;
  message: string;
}

const STEP: Record<Phase, number> = { file: 0, checking: 0, check: 1, uploading: 2, photosFailed: 2, saving: 2, done: 3 };

async function uploadPhoto(file: File): Promise<string> {
  const result = okData(await uploadFile({ file }, { purpose: 'catalog_image' }));
  if (!result) throw new Error('upload');
  return result.id;
}

function Notes({ severity, title, notes }: { severity: 'error' | 'warning'; title: string; notes: Note[] }) {
  const t = useTranslations('catalogImport');
  if (notes.length === 0) return null;
  return (
    <Alert severity={severity} sx={{ '& .MuiAlert-message': { minWidth: 0, width: '100%' } }}>
      <AlertTitle>{title}</AlertTitle>
      <Stack component="ul" spacing={0.5} sx={{ m: 0, pl: 2, maxHeight: 280, overflowY: 'auto', overflowWrap: 'anywhere' }}>
        {notes.map((n) => (
          <li key={n.id}>
            <strong>{t('line', { line: n.line })}</strong> · {n.message}
          </li>
        ))}
      </Stack>
    </Alert>
  );
}

const toNotes = (list: { line: number; message: string }[]): Note[] => list.map((n, i) => ({ ...n, id: `${n.line}-${i}` }));

/** Importação em três passos (SPEC-CAT-001 §7.6): arquivo, conferência sem gravar nada e resultado. */
export default function ImportarPage() {
  const t = useTranslations('catalogImport');
  const router = useRouter();
  const queryClient = useQueryClient();
  const [phase, setPhase] = useState<Phase>('file');
  const [csv, setCsv] = useState('');
  const [photos, setPhotos] = useState<PhotoFiles>(new Map());
  const [publish, setPublish] = useState(true);
  const [preview, setPreview] = useState<ImportResult | null>(null);
  const [result, setResult] = useState<ImportResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState<'ok' | 'failed' | null>(null);
  const [progress, setProgress] = useState(0);
  const [failed, setFailed] = useState<File[]>([]);
  const uploaded = useRef(new Map<File, string>());
  const plan = useMemo(() => planPhotos(preview?.items ?? [], photos), [preview, photos]);

  // Sair no meio do envio perderia tudo sem aviso: o navegador pede confirmação.
  const busy = phase === 'uploading' || phase === 'saving' || phase === 'photosFailed';
  useEffect(() => {
    if (!busy) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [busy]);

  const fail = (e: unknown) => setError(e instanceof ApiError ? e.message : t('error'));

  const readCsv = async (file: File | undefined) => {
    if (!file) return;
    setError(null);
    const bytes = new Uint8Array(await file.arrayBuffer());
    if (isSpreadsheet(bytes)) setError(t('spreadsheet'));
    else setCsv(decodeCsv(bytes));
  };

  const downloadTemplate = () => {
    const url = URL.createObjectURL(templateBlob());
    const a = document.createElement('a');
    a.href = url;
    a.download = 'modelo-produtos.csv';
    a.click();
    URL.revokeObjectURL(url);
  };

  const copyPrompt = async () => {
    try {
      await navigator.clipboard.writeText(t('prompt'));
      setCopied('ok');
    } catch {
      setCopied('failed');
    }
  };

  const check = async () => {
    setPhase('checking');
    setError(null);
    try {
      setPreview(okData(await importCatalogItems({ csv, dryRun: true, publish })) ?? null);
      setPhase('check');
    } catch (e) {
      fail(e);
      setPhase('file');
    }
  };

  const save = async () => {
    setPhase('saving');
    setFailed([]);
    try {
      setResult(okData(await importCatalogItems({ csv, publish, images: imageMap(plan.toUpload, uploaded.current) })) ?? null);
      await queryClient.invalidateQueries();
      setPhase('done');
    } catch (e) {
      fail(e);
      setPhase('check');
    }
  };

  const run = async () => {
    setError(null);
    if (plan.toUpload.length > 0) {
      setPhase('uploading');
      const notSent = await uploadPhotos(plan.toUpload, uploaded.current, uploadPhoto, setProgress);
      if (notSent.length > 0) {
        setFailed(notSent);
        setPhase('photosFailed');
        return;
      }
    }
    await save();
  };

  const restart = () => {
    setPhase('file');
    setCsv('');
    setPhotos(new Map());
    setPreview(null);
    setResult(null);
    setError(null);
    uploaded.current = new Map();
  };

  const totals = (r: ImportResult, photoCount: number) => (
    <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: 'repeat(2, 1fr)', md: 'repeat(5, 1fr)' } }}>
      <StatCard label={t('created')} value={String(r.created)} />
      <StatCard label={t('updated')} value={String(r.updated)} />
      <StatCard label={t('variants')} value={String(r.variants)} />
      <StatCard label={t('units')} value={formatQuantity(r.stockUnits)} />
      <StatCard label={t('photos')} value={String(photoCount)} />
    </Box>
  );

  const sizes = (item: ImportPreviewItem) =>
    item.variants.length > 0 ? item.variants.map((v) => `${v.label}: ${formatQuantity(v.stock ?? 0)}`).join(' · ') : `${t('noSizes')}: ${formatQuantity(itemStock(item))}`;

  const photoCount = (item: ImportPreviewItem) =>
    t('photosOf', { ready: item.photos.length - (plan.missing.find((m) => m.item === item)?.names.length ?? 0), total: item.photos.length });

  const accepted = preview ? preview.created + preview.updated : 0;
  const warnings = preview
    ? toNotes([
        ...preview.warnings,
        ...plan.missing.map((m) => ({ line: m.item.line, message: t('missingPhotos', { name: m.item.name, files: m.names.join(', ') }) })),
      ])
    : [];

  return (
    <PageContainer maxWidth="lg">
      <PageHeader title={t('title')} onBack={() => router.push('/catalogo')} />
      <Stack spacing={2.5}>
        <Stepper activeStep={STEP[phase]} alternativeLabel>
          <Step><StepLabel>{t('steps.file')}</StepLabel></Step>
          <Step><StepLabel>{t('steps.check')}</StepLabel></Step>
          <Step><StepLabel>{t('steps.result')}</StepLabel></Step>
        </Stepper>

        {error && <Alert severity="error">{error}</Alert>}

        {(phase === 'file' || phase === 'checking') && (
          <>
            <Typography variant="body2" color="text.secondary">{t('intro')}</Typography>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              <Button variant="outlined" startIcon={<DownloadIcon />} onClick={downloadTemplate}>{t('template')}</Button>
              <Button variant="outlined" startIcon={<ContentCopyIcon />} onClick={copyPrompt}>{t('copyPrompt')}</Button>
            </Stack>
            {copied === 'ok' && <Alert severity="success">{t('promptCopied')} {t('privacy')}</Alert>}
            {copied === 'failed' && (
              <Alert severity="info">
                <AlertTitle>{t('copyFailed')}</AlertTitle>
                {t('prompt')}
              </Alert>
            )}
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
              <Button component="label" variant="contained" startIcon={<UploadFileIcon />}>
                {t('chooseFile')}
                <input hidden type="file" accept=".csv,text/csv" onChange={(e) => { void readCsv(e.target.files?.[0]); e.target.value = ''; }} />
              </Button>
              <Button component="label" variant="outlined" startIcon={<PhotoLibraryIcon />}>
                {t('choosePhotos')}
                <input hidden multiple type="file" accept="image/*" onChange={(e) => { const chosen = [...(e.target.files ?? [])]; setPhotos((p) => addPhotos(p, chosen)); e.target.value = ''; }} />
              </Button>
              {photos.size > 0 && (
                <>
                  <Typography variant="body2">{t('photosChosen', { count: photos.size })}</Typography>
                  <Button size="small" onClick={() => setPhotos(new Map())}>{t('clearPhotos')}</Button>
                </>
              )}
            </Stack>
            <Typography variant="caption" color="text.secondary">{t('photosHint')}</Typography>
            <TextField
              label={t('csv')}
              helperText={t('csvHint')}
              value={csv}
              onChange={(e) => setCsv(e.target.value)}
              multiline
              minRows={6}
              maxRows={14}
              slotProps={{ htmlInput: { spellCheck: false, style: { fontFamily: 'monospace' } } }}
            />
            <Button variant="contained" size="large" onClick={check} disabled={!csv.trim() || phase === 'checking'} sx={{ alignSelf: { sm: 'flex-start' } }}>
              {phase === 'checking' ? t('checking') : t('check')}
            </Button>
          </>
        )}

        {phase === 'check' && preview && (
          <>
            <Alert severity="info">{t('nothingSaved')}</Alert>
            {totals(preview, plan.toUpload.length)}
            <Notes severity="error" title={t('errorsTitle', { count: preview.errors.length })} notes={toNotes(preview.errors)} />
            <Notes severity="warning" title={t('warningsTitle', { count: warnings.length })} notes={warnings} />
            {preview.items.length > 0 && (
              <ResponsiveList<ImportPreviewItem>
                rows={preview.items}
                getRowId={(r) => String(r.line)}
                columns={[
                  { field: 'name', headerName: t('product'), mobile: 'title', flex: 2 },
                  { field: 'variants', headerName: t('sizes'), mobile: 'subtitle', flex: 2, sortable: false, render: sizes },
                  { field: 'price', headerName: t('price'), mobile: 'meta', render: (r) => formatMoney(r.price) },
                  { field: 'photos', headerName: t('photos'), sortable: false, render: photoCount },
                  { field: 'isNew', headerName: t('situation'), mobile: 'meta', render: (r) => <StatusChip label={r.isNew ? t('isNew') : t('isUpdate')} tone={r.isNew ? 'success' : 'info'} /> },
                ]}
              />
            )}
            <Box>
              <FormControlLabel control={<Switch checked={publish} onChange={(e) => setPublish(e.target.checked)} />} label={t('publish')} />
              <FormHelperText>{t('publishHint')}</FormHelperText>
            </Box>
            <Stack direction={{ xs: 'column-reverse', sm: 'row' }} spacing={1}>
              <Button onClick={() => setPhase('file')}>{t('back')}</Button>
              <Button variant="contained" size="large" onClick={run} disabled={accepted === 0}>{t('confirm', { count: accepted })}</Button>
            </Stack>
          </>
        )}

        {(phase === 'uploading' || phase === 'saving') && (
          <Stack spacing={1} role="status">
            <Typography>{phase === 'uploading' ? t('uploading', { done: progress, total: plan.toUpload.length }) : t('saving')}</Typography>
            <LinearProgress
              aria-label={t('title')}
              variant={phase === 'uploading' ? 'determinate' : 'indeterminate'}
              value={phase === 'uploading' ? (progress / plan.toUpload.length) * 100 : undefined}
            />
            <Typography variant="body2" color="text.secondary">{t('keepOpen')}</Typography>
          </Stack>
        )}

        {phase === 'photosFailed' && (
          <>
            <Alert severity="warning" sx={{ overflowWrap: 'anywhere' }}>{t('photosFailed', { count: failed.length, files: failed.map((f) => f.name).join(', ') })}</Alert>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              <Button variant="contained" onClick={run}>{t('retry')}</Button>
              <Button onClick={save}>{t('skipPhotos')}</Button>
            </Stack>
          </>
        )}

        {phase === 'done' && result && (
          <>
            <Alert severity={result.errors.length > 0 ? 'warning' : 'success'}>{t('done', { created: result.created, updated: result.updated, errors: result.errors.length })}</Alert>
            {totals(result, result.photos)}
            <Notes severity="error" title={t('errorsTitle', { count: result.errors.length })} notes={toNotes(result.errors)} />
            <Notes severity="warning" title={t('warningsTitle', { count: result.warnings.length })} notes={toNotes(result.warnings)} />
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              <Button variant="contained" onClick={() => router.push('/catalogo')}>{t('seeCatalog')}</Button>
              <Button onClick={restart}>{t('another')}</Button>
            </Stack>
          </>
        )}
      </Stack>
    </PageContainer>
  );
}
