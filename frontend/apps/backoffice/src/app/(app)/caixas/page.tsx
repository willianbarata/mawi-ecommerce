'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { SessionsPanel, TerminalsPanel } from '@/features/pos/PosAdmin';
import { can } from '@/lib/permissions';

/** PDV (F7-FE-01/06/09): caixas, pareamento, agente de impressão e sessões de caixa. */
function Caixas() {
  const t = useTranslations('posAdmin');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  if (!context) return <LoadingSkeleton />;
  const canTerminals = can(context.permissions, 'pos.sales.write') || can(context.permissions, 'pos.terminals.manage');
  const canReports = can(context.permissions, 'pos.reports.read');
  if (!canTerminals && !canReports) return <ForbiddenState />;
  const current = params.get('aba') === 'sessoes' && canReports ? 'sessoes' : canTerminals ? 'caixas' : 'sessoes';
  return (
    <>
      <PageHeader title={t('title')} subtitle={t('subtitle')} />
      <Tabs value={current} onChange={(_, v: string) => router.replace(`/caixas?aba=${v}`)} sx={{ mb: 2 }}>
        {canTerminals && <Tab value="caixas" label={t('tabTerminals')} />}
        {canReports && <Tab value="sessoes" label={t('tabSessions')} />}
      </Tabs>
      {current === 'caixas' && <TerminalsPanel canManage={can(context.permissions, 'pos.terminals.manage')} />}
      {current === 'sessoes' && <SessionsPanel />}
    </>
  );
}

export default function CaixasPage() {
  return (
    <PageContainer>
      <Suspense>
        <Caixas />
      </Suspense>
    </PageContainer>
  );
}
