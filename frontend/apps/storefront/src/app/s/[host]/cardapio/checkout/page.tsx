import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { MenuCheckout } from '@/components/menu/MenuCheckout';
import { getMenu } from '@/lib/api';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string }>;

export const metadata: Metadata = { title: t('menu.checkoutTitle'), robots: { index: false } };

export default async function MenuCheckoutPage({ params }: { params: Params }) {
  const host = decodeURIComponent((await params).host);
  const menu = await getMenu(host);
  if (!menu) notFound();
  return <MenuCheckout menu={menu} host={host} />;
}
