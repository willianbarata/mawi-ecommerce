import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { TableOrderView } from '@/components/menu/TableOrderView';
import { getMenu } from '@/lib/api';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('menu.title'), robots: { index: false } };

/** Pedido na mesa pelo QR (F8-FE-06): cardápio da loja + conta da mesa; empresa pelo domínio, mesa pelo código do QR. */
export default async function TablePage({ params }: { params: Params }) {
  const { host, token } = await params;
  const menu = await getMenu(decodeURIComponent(host));
  if (!menu) notFound();
  return <TableOrderView menu={menu} token={token} />;
}
