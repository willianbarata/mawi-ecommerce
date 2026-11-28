import type { Metadata } from 'next';
import { MenuTracking } from '@/components/menu/MenuTracking';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('menu.title'), robots: { index: false } };

export default async function MenuOrderPage({ params }: { params: Params }) {
  const { token } = await params;
  return <MenuTracking token={token} />;
}
