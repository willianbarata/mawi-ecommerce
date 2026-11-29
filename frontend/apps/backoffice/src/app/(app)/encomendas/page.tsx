'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { PreorderProductsPanel, PreordersScreen } from '@/features/dining/PreordersScreen';
import { can } from '@/lib/permissions';

/** Encomendas (F8-FE-05): lista, sinal, produção do dia e itens com antecedência. */
function Encomendas() {
  const t = useTranslations('preorders');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  if (!context) return <LoadingSkeleton />;
  if (!can(context.permissions, 'foodservice.orders.read')) return <ForbiddenState />;
  const canMenu = can(context.permissions, 'foodservice.menu.manage');
  const current = params.get('aba') === 'itens' && canMenu ? 'itens' : 'lista';
  return (
    <>
      <PageHeader title={t('title')} subtitle={t('subtitle')} />
      {canMenu && (
        <Tabs value={current} onChange={(_, v: string) => router.replace(`/encomendas?aba=${v}`)} sx={{ mb: 2 }}>
          <Tab value="lista" label={t('tabOrders')} />
          <Tab value="itens" label={t('tabProducts')} />
        </Tabs>
      )}
      {current === 'lista' ? <PreordersScreen canManage={can(context.permissions, 'foodservice.orders.manage')} /> : <PreorderProductsPanel />}
    </>
  );
}

export default function EncomendasPage() {
  return (
    <PageContainer>
      <Suspense>
        <Encomendas />
      </Suspense>
    </PageContainer>
  );
}
