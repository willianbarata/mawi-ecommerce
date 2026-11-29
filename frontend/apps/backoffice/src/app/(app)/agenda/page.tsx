'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext, useGetStorefrontAdmin } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { AgendaDay, CommissionsPanel, PackagesPanel, ProfessionalsPanel, ResourcesPanel, SchedulingSettingsPanel, ServicesPanel, WaitlistPanel } from '@/features/scheduling/AgendaScreens';
import { ClassesPanel } from '@/features/scheduling/ClassesPanel';
import { FormsPanel } from '@/features/scheduling/FormsPanel';
import { can } from '@/lib/permissions';

const bookingUrl = (domain?: string | null) =>
  !domain ? null : domain.endsWith('.localhost') ? `http://${domain}:3001/agendar` : `https://${domain}/agendar`;

/** Agenda (F9-FE-01..05): dia por profissional, cadastros, pacotes, comissões e configurações. */
function Agenda() {
  const t = useTranslations('agenda');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  const store = okData(useGetStorefrontAdmin().data);
  if (!context) return <LoadingSkeleton />;
  const p = context.permissions;
  if (!can(p, 'scheduling.appointments.read')) return <ForbiddenState />;
  const manage = can(p, 'scheduling.settings.manage');
  const tabs = [
    { key: 'dia', label: t('tabDay'), show: true },
    { key: 'profissionais', label: t('tabProfessionals'), show: manage },
    { key: 'servicos', label: t('tabServices'), show: manage },
    { key: 'recursos', label: t('tabResources'), show: manage },
    { key: 'fichas', label: t('tabForms'), show: manage },
    { key: 'turmas', label: t('tabClasses'), show: true },
    { key: 'pacotes', label: t('tabPackages'), show: true },
    { key: 'espera', label: t('tabWaitlist'), show: true },
    { key: 'comissoes', label: t('tabCommissions'), show: can(p, 'scheduling.commissions.read') },
    { key: 'configuracoes', label: t('tabSettings'), show: manage },
  ].filter((x) => x.show);
  const current = tabs.find((x) => x.key === params.get('aba'))?.key ?? 'dia';
  return (
    <>
      <PageHeader title={t('title')} subtitle={t('subtitle')} />
      <Tabs value={current} onChange={(_, v: string) => router.replace(`/agenda?aba=${v}`)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2 }}>
        {tabs.map((x) => (
          <Tab key={x.key} value={x.key} label={x.label} />
        ))}
      </Tabs>
      {current === 'dia' && <AgendaDay />}
      {current === 'profissionais' && <ProfessionalsPanel />}
      {current === 'servicos' && <ServicesPanel />}
      {current === 'recursos' && <ResourcesPanel />}
      {current === 'fichas' && <FormsPanel />}
      {current === 'turmas' && <ClassesPanel />}
      {current === 'pacotes' && <PackagesPanel />}
      {current === 'espera' && <WaitlistPanel />}
      {current === 'comissoes' && <CommissionsPanel />}
      {current === 'configuracoes' && <SchedulingSettingsPanel bookingUrl={bookingUrl(store?.primaryDomain)} />}
    </>
  );
}

export default function AgendaPage() {
  return (
    <PageContainer maxWidth="xl">
      <Suspense>
        <Agenda />
      </Suspense>
    </PageContainer>
  );
}
