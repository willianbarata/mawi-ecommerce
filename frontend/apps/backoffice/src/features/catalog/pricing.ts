import type { PromotionDto } from '@orbe/api-client';
import { formatMoney } from '@orbe/utils';

export const PROMOTION_KINDS: Record<string, string> = {
  Percent: 'Desconto em %',
  Amount: 'Desconto em R$ por unidade',
  BuyXPayY: 'Leve X pague Y',
  FixedPrice: 'Preço promocional',
  FreeShipping: 'Frete grátis',
};

export const WEEKDAYS = ['Dom', 'Seg', 'Ter', 'Qua', 'Qui', 'Sex', 'Sáb'];

/** Resumo em uma linha: "Leve 3 pague 2 · qua, sex · 17:00–01:00". */
export function describePromotion(p: PromotionDto): string {
  const benefit =
    p.kind === 'Percent' ? `${p.value}% off`
      : p.kind === 'Amount' ? `${formatMoney(p.value)} off por unidade`
        : p.kind === 'BuyXPayY' ? `Leve ${p.buyQuantity} pague ${p.payQuantity}`
          : p.kind === 'FixedPrice' ? `Por ${formatMoney(p.value)}`
            : 'Frete grátis';
  const days = p.daysOfWeek.length > 0 && p.daysOfWeek.length < 7 ? p.daysOfWeek.map((d) => WEEKDAYS[d]?.toLowerCase()).join(', ') : null;
  const hours = p.startTime && p.endTime ? `${p.startTime.slice(0, 5)}–${p.endTime.slice(0, 5)}` : null;
  return [benefit, days, hours].filter(Boolean).join(' · ');
}
