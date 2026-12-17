'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import MenuItem from '@mui/material/MenuItem';
import Rating from '@mui/material/Rating';
import Stack from '@mui/material/Stack';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import {
  approveProductReview,
  getListProductReviewsQueryKey,
  getListShowcaseLeadsQueryKey,
  okData,
  rejectProductReview,
  updateShowcaseLeadStatus,
  useGetMeContext,
  useListAbandonedCarts,
  useListProductReviews,
  useListShowcaseLeads,
} from '@mawi/api-client';
import { EmptyState, ErrorState, LoadingSkeleton, PageContainer, PageHeader, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { can } from '@/lib/permissions';
import { apiMessage, useStore } from '@/features/storefront/store';

type TabKey = 'reviews' | 'carts' | 'leads';
type ReviewStatus = 'Pending' | 'Approved' | 'Rejected';
const LEAD_STATUS = ['New', 'Contacted', 'Converted', 'Discarded'] as const;
const when = (d: string) => new Date(d).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });

/** Avaliações, carrinhos abandonados e contatos da vitrine (F4-FE-12). Cada aba respeita a permissão própria (dados pessoais — LGPD). */
export default function LojaMarketingPage() {
  const t = useTranslations('storeMarketing');
  const router = useRouter();
  const { store, loading } = useStore();
  const permissions = okData(useGetMeContext().data)?.permissions ?? [];
  const tabs: TabKey[] = [
    ...(can(permissions, 'ecommerce.reviews.manage') ? (['reviews'] as const) : []),
    ...(can(permissions, 'ecommerce.leads.read') ? (['carts', 'leads'] as const) : []),
  ];
  const [tab, setTab] = useState<TabKey | null>(null);
  const current = tab ?? tabs[0] ?? null;

  if (loading) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (!store) return <PageContainer><ErrorState onRetry={() => router.push('/loja')} /></PageContainer>;

  return (
    <PageContainer>
      <PageHeader title={t('title')} onBack={() => router.push('/loja')} />
      <Tabs value={current} onChange={(_, v: TabKey) => setTab(v)} variant="scrollable" sx={{ mb: 2 }}>
        {tabs.map((k) => <Tab key={k} value={k} label={t(k)} />)}
      </Tabs>
      {current === 'reviews' && <Reviews storefrontId={store.id} />}
      {current === 'carts' && <Carts storefrontId={store.id} />}
      {current === 'leads' && <Leads storefrontId={store.id} />}
    </PageContainer>
  );
}

function Reviews({ storefrontId }: { storefrontId: string }) {
  const t = useTranslations('storeMarketing');
  const queryClient = useQueryClient();
  const [status, setStatus] = useState(0);
  const params = { storefrontId, status };
  const query = useListProductReviews(params);
  const reviews = okData(query.data) ?? [];
  const [failure, setFailure] = useState<string | null>(null);

  const moderate = async (id: string, approve: boolean) => {
    setFailure(null);
    try {
      await (approve ? approveProductReview(id, { notes: null }) : rejectProductReview(id, { notes: null }));
      await queryClient.invalidateQueries({ queryKey: getListProductReviewsQueryKey({ storefrontId }) });
    } catch (e) {
      setFailure(apiMessage(e, t('actionError')));
    }
  };

  return (
    <Stack spacing={2}>
      <ToggleButtonGroup size="small" exclusive value={status} onChange={(_, v: number | null) => v !== null && setStatus(v)}>
        <ToggleButton value={0}>{t('filterPending')}</ToggleButton>
        <ToggleButton value={1}>{t('filterApproved')}</ToggleButton>
        <ToggleButton value={2}>{t('filterRejected')}</ToggleButton>
      </ToggleButtonGroup>
      {failure && <Alert severity="error">{failure}</Alert>}
      {query.isLoading ? (
        <LoadingSkeleton />
      ) : query.isError ? (
        <ErrorState onRetry={() => query.refetch()} />
      ) : reviews.length === 0 ? (
        <EmptyState title={t('noReviews')} description={t('noReviewsHint')} />
      ) : (
        reviews.map((r) => (
          <Card key={r.id} variant="outlined">
            <CardContent>
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 1 }}>
                <Rating value={r.rating} readOnly size="small" aria-label={t('rating', { rating: r.rating })} />
                <Typography variant="subtitle2" sx={{ flex: 1 }}>{r.customerName}</Typography>
                <StatusChip label={t(`reviewStatus.${r.status as ReviewStatus}`)} tone={r.status === 'Approved' ? 'success' : r.status === 'Rejected' ? 'neutral' : 'warning'} />
              </Stack>
              {r.title && <Typography fontWeight={600}>{r.title}</Typography>}
              <Typography color="text.secondary" sx={{ whiteSpace: 'pre-line' }}>{r.comment}</Typography>
              <Typography variant="caption" color="text.secondary">{when(r.createdAt)}</Typography>
              {r.status === 'Pending' && (
                <Stack direction="row" spacing={1} sx={{ mt: 1.5 }}>
                  <Button variant="contained" size="small" onClick={() => moderate(r.id, true)}>{t('approve')}</Button>
                  <Button variant="outlined" size="small" color="inherit" onClick={() => moderate(r.id, false)}>{t('reject')}</Button>
                </Stack>
              )}
            </CardContent>
          </Card>
        ))
      )}
    </Stack>
  );
}

function Carts({ storefrontId }: { storefrontId: string }) {
  const t = useTranslations('storeMarketing');
  const query = useListAbandonedCarts({ storefrontId });
  const carts = okData(query.data) ?? [];
  const wa = (phone: string, name: string) => `https://wa.me/55${phone.replace(/\D/g, '').replace(/^55(?=\d{10,11}$)/, '')}?text=${encodeURIComponent(t('cartMessage', { name: name.split(' ')[0] ?? '' }))}`;

  return (
    <ResponsiveList
      rows={carts}
      getRowId={(r) => r.cartId}
      loading={query.isLoading}
      error={query.isError}
      onRetry={() => query.refetch()}
      empty={<EmptyState title={t('noCarts')} description={t('noCartsHint')} />}
      columns={[
        { field: 'customerName', headerName: '', flex: 1.6, mobile: 'title', render: (r) => r.customerName ?? r.customerEmail ?? r.customerPhone ?? '—' },
        { field: 'total', headerName: '', flex: 1.2, mobile: 'subtitle', render: (r) => `${formatMoney(r.total)} · ${t('items', { count: r.itemCount })} · ${when(r.updatedAt)}` },
        { field: 'notified1h', headerName: '', flex: 1.2, mobile: 'meta', render: (r) => <StatusChip label={r.notified24h ? t('notified', { when: '24 h' }) : r.notified1h ? t('notified', { when: '1 h' }) : t('notNotified')} tone={r.notified1h ? 'info' : 'neutral'} /> },
        {
          field: 'customerPhone',
          headerName: '',
          flex: 1,
          mobile: 'trailing',
          render: (r) =>
            r.customerPhone ? (
              <Button size="small" color="success" startIcon={<WhatsAppIcon />} href={wa(r.customerPhone, r.customerName ?? '')} target="_blank" rel="noopener" onClick={(e) => e.stopPropagation()}>
                {t('contact')}
              </Button>
            ) : null,
        },
      ]}
    />
  );
}

function Leads({ storefrontId }: { storefrontId: string }) {
  const t = useTranslations('storeMarketing');
  const queryClient = useQueryClient();
  const query = useListShowcaseLeads({ storefrontId });
  const leads = okData(query.data) ?? [];
  const [failure, setFailure] = useState<string | null>(null);

  const setStatus = async (id: string, status: string) => {
    setFailure(null);
    try {
      await updateShowcaseLeadStatus(id, { status });
      await queryClient.invalidateQueries({ queryKey: getListShowcaseLeadsQueryKey({ storefrontId }) });
    } catch (e) {
      setFailure(apiMessage(e, t('actionError')));
    }
  };

  return (
    <Stack spacing={2}>
      {failure && <Alert severity="error">{failure}</Alert>}
      <ResponsiveList
        rows={leads}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        empty={<EmptyState title={t('noLeads')} description={t('noLeadsHint')} />}
        columns={[
          { field: 'name', headerName: '', flex: 1.4, mobile: 'title' },
          { field: 'message', headerName: '', flex: 2, mobile: 'subtitle', render: (r) => [r.phone ?? r.email, r.message].filter(Boolean).join(' · ') },
          {
            field: 'status',
            headerName: t('status'),
            flex: 1.2,
            mobile: 'meta',
            render: (r) => (
              <TextField select size="small" value={r.status} onChange={(e) => setStatus(r.id, e.target.value)} onClick={(e) => e.stopPropagation()} aria-label={t('status')}>
                {LEAD_STATUS.map((s) => <MenuItem key={s} value={s}>{t(`leadStatus.${s}`)}</MenuItem>)}
              </TextField>
            ),
          },
        ]}
      />
    </Stack>
  );
}
