import type { Metadata } from 'next';
import { LoyaltyView } from '@/components/crm/CrmViews';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('crmPublic.loyaltyTitle'), robots: { index: false } };

/** Saldo de fidelidade pelo link do cliente (F11-FE-05). */
export default async function LoyaltyPage({ params }: { params: Params }) {
  const { token } = await params;
  return <LoyaltyView token={token} />;
}
