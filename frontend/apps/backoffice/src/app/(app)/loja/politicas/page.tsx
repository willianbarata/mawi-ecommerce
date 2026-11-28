'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import AutoFixHighOutlinedIcon from '@mui/icons-material/AutoFixHighOutlined';
import {
  generateStorefrontPolicies,
  getListStorefrontPoliciesQueryKey,
  okData,
  saveStorefrontPolicy,
  useListEstablishments,
  useListStorefrontPolicies,
  type SaveStorefrontPolicyRequest,
} from '@orbe/api-client';
import { CpfCnpjField, EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@orbe/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';

/** Políticas da loja (F4-FE-06/10): privacidade (LGPD), termos, trocas (CDC art. 49), entrega e pagamento. */
export default function LojaPoliticasPage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const query = useListStorefrontPolicies();
  const policies = okData(query.data) ?? [];
  const [editing, setEditing] = useState<SaveStorefrontPolicyRequest | null>(null);
  const [generating, setGenerating] = useState(false);

  const generateButton = <Button variant={policies.length ? 'outlined' : 'contained'} startIcon={<AutoFixHighOutlinedIcon />} onClick={() => setGenerating(true)}>{t('policies.generate')}</Button>;

  return (
    <PageContainer>
      <PageHeader title={t('sections.policies')} onBack={() => router.push('/loja')} actions={generateButton} />
      <ResponsiveList
        rows={policies}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => setEditing({ type: r.type, title: r.title, content: r.content, isActive: r.isActive })}
        empty={<EmptyState title={t('policies.empty')} description={t('policies.emptyHint')} action={generateButton} />}
        columns={[
          { field: 'title', headerName: t('policies.title'), flex: 2, mobile: 'title' },
          { field: 'type', headerName: '', flex: 1.2, mobile: 'subtitle', render: (r) => t(`policies.types.${r.type as 'Privacy'}`) },
          { field: 'lastUpdated', headerName: '', flex: 1, mobile: 'meta', render: (r) => new Date(r.lastUpdated).toLocaleDateString('pt-BR') },
          { field: 'isActive', headerName: '', flex: 0.8, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? t('active') : t('inactive')} tone={r.isActive ? 'success' : 'neutral'} /> },
        ]}
      />
      {editing && <PolicyDialog draft={editing} onClose={() => setEditing(null)} />}
      {generating && <GenerateDialog onClose={() => setGenerating(false)} />}
    </PageContainer>
  );
}

function PolicyDialog({ draft, onClose }: { draft: SaveStorefrontPolicyRequest; onClose: () => void }) {
  const t = useTranslations('storeAdmin');
  const queryClient = useQueryClient();
  const [d, setD] = useState(draft);
  const [failure, setFailure] = useState<string | null>(null);

  const save = async () => {
    setFailure(null);
    try {
      await saveStorefrontPolicy({ ...d, title: d.title.trim() });
      await queryClient.invalidateQueries({ queryKey: getListStorefrontPoliciesQueryKey() });
      onClose();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  return (
    <ResponsiveDialog open title={t(`policies.types.${d.type as 'Privacy'}`)} onClose={onClose} actions={<><Button onClick={onClose}>{t('cancel')}</Button><Button variant="contained" onClick={save} disabled={!d.title.trim() || !d.content.trim()}>{t('save')}</Button></>}>
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 600 } }}>
        <TextField label={t('policies.title')} value={d.title} onChange={(e) => setD({ ...d, title: e.target.value })} />
        <TextField label={t('policies.content')} value={d.content} onChange={(e) => setD({ ...d, content: e.target.value })} multiline minRows={12} />
        <FormControlLabel control={<Switch checked={d.isActive} onChange={(e) => setD({ ...d, isActive: e.target.checked })} />} label={t('active')} />
        {failure && <Alert severity="error">{failure}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

function GenerateDialog({ onClose }: { onClose: () => void }) {
  const t = useTranslations('storeAdmin');
  const queryClient = useQueryClient();
  // Dados da matriz preenchem a razão social, o CNPJ e o e-mail (o lojista confere antes de gerar).
  const units = okData(useListEstablishments().data) ?? [];
  const hq = units.find((u) => u.isHeadquarters) ?? units[0];
  const [company, setCompany] = useState<string | null>(null);
  const [cnpj, setCnpj] = useState<string | null>(null);
  const [email, setEmail] = useState<string | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const companyValue = company ?? hq?.name ?? '';
  const cnpjValue = cnpj ?? hq?.document ?? '';
  const emailValue = email ?? hq?.email ?? '';

  const generate = async () => {
    setBusy(true);
    setFailure(null);
    try {
      await generateStorefrontPolicies({ companyName: companyValue.trim(), cnpj: cnpjValue || null, email: emailValue || null });
      await queryClient.invalidateQueries({ queryKey: getListStorefrontPoliciesQueryKey() });
      onClose();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    } finally {
      setBusy(false);
    }
  };

  return (
    <ResponsiveDialog open title={t('policies.generate')} onClose={onClose} actions={<><Button onClick={onClose}>{t('cancel')}</Button><Button variant="contained" onClick={generate} disabled={busy || !companyValue.trim()}>{t('policies.generate')}</Button></>}>
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 460 } }}>
        <Alert severity="info">{t('policies.generateHint')}</Alert>
        <TextField label={t('policies.companyName')} value={companyValue} onChange={(e) => setCompany(e.target.value)} required />
        <CpfCnpjField label={t('policies.cnpj')} value={cnpjValue} onChange={(v: string) => setCnpj(v)} />
        <TextField label={t('policies.email')} type="email" value={emailValue} onChange={(e) => setEmail(e.target.value)} />
        {failure && <Alert severity="error">{failure}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
