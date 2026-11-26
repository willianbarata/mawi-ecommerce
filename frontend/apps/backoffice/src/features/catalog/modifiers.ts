import type { ModifierDto, ModifierGroupDto } from '@orbe/api-client';
import { formatMoney } from '@orbe/utils';

export const EMPTY_ID = '00000000-0000-0000-0000-000000000000';

/** Regras de preço dos complementos (docs/20 — CA-FOOD-01). */
export const MODIFIER_PRICING: Record<string, { label: string; help: string }> = {
  Sum: { label: 'Soma dos escolhidos', help: 'Cada complemento soma o seu preço (ex.: adicionais do lanche).' },
  Highest: { label: 'Pelo maior preço', help: 'Cobra o sabor mais caro (pizza meio a meio "pelo maior").' },
  Average: { label: 'Pela média', help: 'Cobra a média dos sabores escolhidos (pizza meio a meio "pela média").' },
};

/** Descreve a regra de escolha do grupo em linguagem simples: "Obrigatório · escolha até 2". */
export function describeChoice(group: Pick<ModifierGroupDto, 'min' | 'max'>): string {
  const required = group.min > 0 ? 'Obrigatório' : 'Opcional';
  if (group.min === group.max) return `${required} · escolha ${group.max}`;
  if (group.min > 0) return `${required} · escolha de ${group.min} a ${group.max}`;
  return `${required} · escolha até ${group.max}`;
}

export function priceRange(options: Pick<ModifierDto, 'price'>[]): string {
  if (options.length === 0) return '—';
  const prices = options.map((o) => o.price);
  const min = Math.min(...prices);
  const max = Math.max(...prices);
  return min === max ? (min === 0 ? 'Sem acréscimo' : `+ ${formatMoney(min)}`) : `+ ${formatMoney(min)} a ${formatMoney(max)}`;
}

/** Mesmas regras do domínio (ModifierGroup.Update), para avisar antes de enviar. */
export function validateGroup(group: { name: string; min: number; max: number; options: { name: string; price: number }[] }): string | null {
  if (!group.name.trim()) return 'Informe o nome do grupo.';
  if (group.max < 1) return 'O máximo deve ser pelo menos 1.';
  if (group.min < 0 || group.min > group.max) return 'O mínimo não pode ser maior que o máximo.';
  const options = group.options.filter((o) => o.name.trim());
  if (options.length === 0) return 'Adicione pelo menos uma opção.';
  if (options.some((o) => o.price < 0)) return 'O preço da opção não pode ser negativo.';
  return null;
}
