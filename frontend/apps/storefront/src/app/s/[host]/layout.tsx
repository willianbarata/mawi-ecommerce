import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { Suspense, type ReactNode } from 'react';
import { StoreShell } from '@/components/StoreShell';
import { StoreMessage } from '@/components/StoreMessage';
import { getCategories, getMenu, getPolicies, getStore } from '@/lib/api';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string }>;

export async function generateMetadata({ params }: { params: Params }): Promise<Metadata> {
  const store = await getStore(decodeURIComponent((await params).host));
  if (!store) return { title: t('store.notFoundTitle') };
  return {
    title: { default: store.defaultSeoTitle ?? store.name, template: `%s · ${store.name}` },
    description: store.defaultSeoDescription ?? store.description ?? undefined,
    icons: store.theme?.faviconUrl ? [{ url: store.theme.faviconUrl }] : undefined,
    openGraph: { siteName: store.name, type: 'website' },
  };
}

/** Moldura da loja: tema, cabeçalho, categorias e rodapé vêm da API pública pelo host (F4-FE-01). */
export default async function StoreLayout({ params, children }: { params: Params; children: ReactNode }) {
  const host = decodeURIComponent((await params).host);
  const store = await getStore(host);
  if (!store) notFound();

  if (store.status === 'Maintenance') {
    return <StoreMessage title={t('store.maintenance')} description={store.maintenanceMessage ?? t('store.maintenanceDescription')} />;
  }

  const [categories, policies, menu] = await Promise.all([getCategories(host), getPolicies(host), getMenu(host).catch(() => undefined)]);
  return (
    <Suspense>
      <StoreShell store={store} categories={categories} policies={policies} hasMenu={(menu?.categories.length ?? 0) > 0}>
        {children}
      </StoreShell>
    </Suspense>
  );
}
