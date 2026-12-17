'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext, useGetStorefrontAdmin } from '@mawi/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { ReportsPanel, VisitsPanel } from '@/features/serviceorders/FieldPanels';
import { ChecklistTemplatesPanel, ContractsPanel, ServiceOrdersSettingsPanel } from '@/features/serviceorders/ServiceOrdersAdmin';
import { ServiceOrdersBoard, ServiceOrderTypesPanel } from '@/features/serviceorders/ServiceOrdersScreens';
import { publicLink } from '@/features/serviceorders/serviceOrders';
import { can } from '@/lib/permissions';

/** Ordens de serviço (F10-FE-01/05): quadro por etapa, lista e tipos de OS. */
function ServiceOrders() {
  const t = useTranslations('serviceOrders');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  const store = okData(useGetStorefrontAdmin().data);
  if (!context) return <LoadingSkeleton />;
  const p = context.permissions;
  if (!can(p, 'serviceorders.orders.read')) return <ForbiddenState />;
  const tabs = [
    { key: 'quadro', label: t('tabBoard'), show: true },
    { key: 'lista', label: t('tabList'), show: true },
    { key: 'visitas', label: t('tabVisits'), show: true },
    { key: 'contratos', label: t('tabContracts'), show: true },
    { key: 'relatorios', label: t('tabReports'), show: true },
    { key: 'tipos', label: t('tabTypes'), show: can(p, 'serviceorders.settings.manage') },
    { key: 'checklists', label: t('tabChecklists'), show: can(p, 'serviceorders.settings.manage') },
    { key: 'configuracoes', label: t('tabSettings'), show: can(p, 'serviceorders.settings.manage') },
  ].filter((x) => x.show);
  const current = tabs.find((x) => x.key === params.get('aba'))?.key ?? 'quadro';
  return (
    <>
      <PageHeader title={t('title')} subtitle={t('subtitle')} />
      <Tabs value={current} onChange={(_, v: string) => router.replace(`/ordens-servico?aba=${v}`)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2 }}>
        {tabs.map((x) => (
          <Tab key={x.key} value={x.key} label={x.label} />
        ))}
      </Tabs>
      {current === 'quadro' && <ServiceOrdersBoard view="board" />}
      {current === 'lista' && <ServiceOrdersBoard view="list" />}
      {current === 'visitas' && <VisitsPanel />}
      {current === 'contratos' && <ContractsPanel />}
      {current === 'relatorios' && <ReportsPanel />}
      {current === 'tipos' && <ServiceOrderTypesPanel />}
      {current === 'checklists' && <ChecklistTemplatesPanel />}
      {current === 'configuracoes' && <ServiceOrdersSettingsPanel requestUrl={publicLink(store?.primaryDomain, '/chamado')} />}
    </>
  );
}

export default function ServiceOrdersPage() {
  return (
    <PageContainer maxWidth="xl">
      <Suspense>
        <ServiceOrders />
      </Suspense>
    </PageContainer>
  );
}
