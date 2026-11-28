import { StoreMessage } from '@/components/StoreMessage';
import { t } from '@/lib/i18n';

export default function LojaNaoEncontrada() {
  return <StoreMessage title={t('store.notFoundTitle')} description={t('store.notFoundDescription')} />;
}
