import type { Metadata } from 'next';
import { CheckoutView } from '@/components/checkout/CheckoutView';
import { getStore } from '@/lib/api';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string }>;

export const metadata: Metadata = { title: t('checkout.title'), robots: { index: false } };

/** Checkout de uma página (F4-FE-04). "Combinar pelo WhatsApp" só aparece quando a loja tem número. */
export default async function CheckoutPage({ params }: { params: Params }) {
  const store = await getStore(decodeURIComponent((await params).host));
  return <CheckoutView allowWhatsapp={Boolean(store?.whatsAppNumber)} />;
}
