import type { Metadata } from 'next';
import { ContactView } from '@/components/crm/CrmViews';
import { t } from '@/lib/i18n';

export const metadata: Metadata = { title: t('crmPublic.contactTitle') };

/** Formulário de contato (F11-BE-08): vira contato no CRM da loja. */
export default function ContactPage() {
  return <ContactView />;
}
