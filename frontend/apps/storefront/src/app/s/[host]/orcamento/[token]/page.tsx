import type { Metadata } from 'next';
import { QuoteView } from '@/components/serviceorders/ServiceOrderViews';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('osPublic.quoteTitle', { number: '' }), robots: { index: false } };

/** Orçamento da OS pelo link secreto (F10-FE-04): aprovação item a item. */
export default async function QuotePage({ params }: { params: Params }) {
  const { token } = await params;
  return <QuoteView token={token} />;
}
