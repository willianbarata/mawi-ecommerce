import type { Metadata } from 'next';
import { ProofView } from '@/components/serviceorders/ServiceOrderViews';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('osPublic.proofApprove'), robots: { index: false } };

/** Aprovação de arte/prova pelo link secreto (F10-BE-11). */
export default async function ProofPage({ params }: { params: Params }) {
  const { token } = await params;
  return <ProofView token={token} />;
}
