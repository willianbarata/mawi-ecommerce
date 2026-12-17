'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext } from '@mawi/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { AccountantPanel, ConfigWizard, DocumentsPanel, HomologationBanner, RulesPanel } from '@/features/fiscal/FiscalScreens';
import { can } from '@/lib/permissions';

const TABS = [
  { key: 'notas', label: 'tabDocuments', permission: 'fiscal.documents.read' },
  { key: 'configuracao', label: 'tabConfig', permission: 'fiscal.config.manage' },
  { key: 'regras', label: 'tabRules', permission: 'fiscal.rules.manage' },
  { key: 'contador', label: 'tabAccountant', permission: 'fiscal.exports.read' },
] as const;

/** Fiscal (F6-FE-01..04): notas, assistente de configuração, regras tributárias e área do contador. */
function Fiscal() {
  const t = useTranslations('fiscal');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  if (!context) return <LoadingSkeleton />;
  const tabs = TABS.filter((tab) => can(context.permissions, tab.permission));
  if (tabs.length === 0) return <ForbiddenState />;
  const current = tabs.find((tab) => tab.key === params.get('aba'))?.key ?? tabs[0]!.key;
  return (
    <>
      <PageHeader title={t('title')} />
      <HomologationBanner />
      <Tabs value={current} onChange={(_, v: string) => router.replace(`/fiscal?aba=${v}`)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2 }}>
        {tabs.map((tab) => (
          <Tab key={tab.key} value={tab.key} label={t(tab.label)} />
        ))}
      </Tabs>
      {current === 'notas' && <DocumentsPanel canIssue={can(context.permissions, 'fiscal.documents.issue')} canCancel={can(context.permissions, 'fiscal.documents.cancel')} />}
      {current === 'configuracao' && <ConfigWizard />}
      {current === 'regras' && <RulesPanel />}
      {current === 'contador' && <AccountantPanel canSend={can(context.permissions, 'fiscal.config.manage')} />}
    </>
  );
}

export default function FiscalPage() {
  return (
    <PageContainer>
      <Suspense>
        <Fiscal />
      </Suspense>
    </PageContainer>
  );
}
