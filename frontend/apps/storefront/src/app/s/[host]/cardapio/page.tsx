import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { MenuView } from '@/components/menu/MenuView';
import { getMenu } from '@/lib/api';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string }>;

export const metadata: Metadata = { title: t('menu.title') };

/** Cardápio digital (F5-FE-01): servido pelo domínio da loja, com estado de aberto/pausado. */
export default async function MenuPage({ params }: { params: Params }) {
  const host = decodeURIComponent((await params).host);
  const menu = await getMenu(host);
  if (!menu) notFound();
  return <MenuView menu={menu} host={host} />;
}
