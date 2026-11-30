import type { Metadata } from 'next';
import { TrackingView } from '@/components/serviceorders/ServiceOrderViews';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('osPublic.trackingTitle', { number: '' }), robots: { index: false } };

/** Acompanhamento da OS pelo link secreto (F10-FE-04). */
export default async function TrackingPage({ params }: { params: Params }) {
  const { token } = await params;
  return <TrackingView token={token} />;
}
