'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext, useGetStorefrontAdmin } from '@mawi/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { CampaignsPanel, CrmSettingsPanel, LoyaltyPanel, SegmentsPanel } from '@/features/crm/CrmMarketing';
import { LeadsPanel, NpsPanel, PipelinePanel, TodayPanel } from '@/features/crm/CrmScreens';
import { publicLink } from '@/features/serviceorders/serviceOrders';
import { can } from '@/lib/permissions';

/** CRM (F11-FE-01..06): hoje, funil, contatos, segmentos, campanhas, fidelidade, NPS e configurações. */
function Crm() {
  const t = useTranslations('crm');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  const store = okData(useGetStorefrontAdmin().data);
  if (!context) return <LoadingSkeleton />;
  const p = context.permissions;
  if (!can(p, 'crm.crm.read')) return <ForbiddenState />;
  const tabs = [
    { key: 'hoje', label: t('tabToday'), show: true },
    { key: 'funil', label: t('tabPipeline'), show: true },
    { key: 'contatos', label: t('tabLeads'), show: true },
    { key: 'segmentos', label: t('tabSegments'), show: can(p, 'crm.campaigns.manage') },
    { key: 'campanhas', label: t('tabCampaigns'), show: can(p, 'crm.campaigns.manage') },
    { key: 'fidelidade', label: t('tabLoyalty'), show: can(p, 'crm.settings.manage') },
    { key: 'nps', label: t('tabNps'), show: true },
    { key: 'configuracoes', label: t('tabSettings'), show: can(p, 'crm.settings.manage') },
  ].filter((x) => x.show);
  const current = tabs.find((x) => x.key === params.get('aba'))?.key ?? 'hoje';
  return (
    <>
      <PageHeader title={t('title')} subtitle={t('subtitle')} />
      <Tabs value={current} onChange={(_, v: string) => router.replace(`/crm?aba=${v}`)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2 }}>
        {tabs.map((x) => (
          <Tab key={x.key} value={x.key} label={x.label} />
        ))}
      </Tabs>
      {current === 'hoje' && <TodayPanel />}
      {current === 'funil' && <PipelinePanel />}
      {current === 'contatos' && <LeadsPanel formUrl={publicLink(store?.primaryDomain, '/contato')} />}
      {current === 'segmentos' && <SegmentsPanel />}
      {current === 'campanhas' && <CampaignsPanel />}
      {current === 'fidelidade' && <LoyaltyPanel />}
      {current === 'nps' && <NpsPanel />}
      {current === 'configuracoes' && <CrmSettingsPanel />}
    </>
  );
}

export default function CrmPage() {
  return (
    <PageContainer maxWidth="xl">
      <Suspense>
        <Crm />
      </Suspense>
    </PageContainer>
  );
}
