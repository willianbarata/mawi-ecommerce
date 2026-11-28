import { StoreMessage } from '@/components/StoreMessage';
import { t } from '@/lib/i18n';

export default function StoreNotFound() {
  return <StoreMessage title={t('store.productNotFound')} description={t('store.noProductsHint')} />;
}
