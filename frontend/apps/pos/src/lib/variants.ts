import { t } from './i18n';

const SIZES = ['RN', 'PP', 'P', 'M', 'G', 'GG', 'XG', 'XGG', 'EG', 'EGG', 'U', 'ÚNICO'];

/** Chave de uma parte da variação: tamanho na ordem natural, número pelo valor, o resto em ordem alfabética. */
function partKey(part: string): [number, number, string] {
  const p = part.trim().toUpperCase();
  const size = SIZES.indexOf(p);
  if (size >= 0) return [0, size, p];
  const n = Number(p.replace(',', '.'));
  if (Number.isFinite(n) && p !== '') return [1, n, p];
  return [2, 0, p.normalize('NFD').replace(/[̀-ͯ]/g, '')];
}

/** Grade na ordem que a operadora espera: P / Azul, P / Preto, M / Azul… (rótulos "Tamanho / Cor"). */
export function sortVariants<T extends { label: string }>(variants: readonly T[]): T[] {
  return [...variants].sort((a, b) => {
    const pa = a.label.split('/');
    const pb = b.label.split('/');
    for (let i = 0; i < Math.max(pa.length, pb.length); i++) {
      const ka = partKey(pa[i] ?? '');
      const kb = partKey(pb[i] ?? '');
      if (ka[0] !== kb[0]) return ka[0] - kb[0];
      if (ka[1] !== kb[1]) return ka[1] - kb[1];
      const c = ka[2].localeCompare(kb[2], 'pt-BR');
      if (c !== 0) return c;
    }
    return 0;
  });
}

const METHODS = ['Cash', 'Pix', 'CreditCard', 'DebitCard', 'Voucher'] as const;

/** Nome da forma de pagamento em português ("Cash" → "Dinheiro"); desconhecida aparece como veio. */
export function paymentMethodLabel(method: string): string {
  return (METHODS as readonly string[]).includes(method) ? t(`pos.method${method as (typeof METHODS)[number]}`) : method;
}

