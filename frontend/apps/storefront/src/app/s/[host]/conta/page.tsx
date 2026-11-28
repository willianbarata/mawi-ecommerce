import type { Metadata } from 'next';
import { AccountView } from '@/components/account/AccountView';
import { t } from '@/lib/i18n';

export const metadata: Metadata = { title: t('account.title'), robots: { index: false } };

/** Minha conta: login por código e pedidos (F4-FE-05). Página privada, fora dos buscadores. */
export default function AccountPage() {
  return <AccountView />;
}
