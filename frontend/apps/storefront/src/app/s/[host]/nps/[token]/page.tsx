import type { Metadata } from 'next';
import { SurveyView } from '@/components/crm/CrmViews';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('crmPublic.npsSend'), robots: { index: false } };

/** Pesquisa NPS pelo link (F11-BE-07). */
export default async function SurveyPage({ params }: { params: Params }) {
  const { token } = await params;
  return <SurveyView token={token} />;
}
