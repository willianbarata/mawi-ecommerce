import type { CartModifierChoiceDto, PublicModifierGroupDto } from '@orbe/api-client';

/** Escolha por grupo: opção → quantidade. */
export type ModifierSelection = Record<string, Record<string, number>>;

export function groupCount(selection: ModifierSelection, groupId: string): number {
  return Object.values(selection[groupId] ?? {}).reduce((sum, q) => sum + q, 0);
}

/** Grupos que ainda não atingiram o mínimo (ex.: massa da pizza não escolhida). */
export function pendingGroups(groups: PublicModifierGroupDto[], selection: ModifierSelection): PublicModifierGroupDto[] {
  return groups.filter((g) => groupCount(selection, g.id) < g.min);
}

/** Pode somar mais uma unidade da opção sem passar do máximo nem repetir quando o grupo não deixa. */
export function canIncrement(group: PublicModifierGroupDto, selection: ModifierSelection, optionId: string): boolean {
  const current = selection[group.id]?.[optionId] ?? 0;
  if (!group.allowRepeat && current >= 1) return false;
  return groupCount(selection, group.id) < group.max;
}

/** Grupo de escolha única: trocar a opção substitui a anterior. */
export function choose(group: PublicModifierGroupDto, selection: ModifierSelection, optionId: string, quantity: number): ModifierSelection {
  const next = group.max === 1 ? {} : { ...(selection[group.id] ?? {}) };
  if (quantity <= 0) delete next[optionId];
  else next[optionId] = quantity;
  return { ...selection, [group.id]: next };
}

/**
 * Estimativa do acréscimo só para exibir na tela (soma, maior ou média, como no catálogo).
 * O valor cobrado é sempre recalculado no servidor.
 */
export function estimateExtra(groups: PublicModifierGroupDto[], selection: ModifierSelection): number {
  let extra = 0;
  for (const g of groups) {
    const prices: number[] = [];
    for (const [optionId, quantity] of Object.entries(selection[g.id] ?? {})) {
      const option = g.options.find((o) => o.id === optionId);
      if (option) for (let i = 0; i < quantity; i++) prices.push(option.price);
    }
    if (prices.length === 0) continue;
    if (g.pricing === 'Highest') extra += Math.max(...prices);
    else if (g.pricing === 'Average') extra += Math.round((prices.reduce((a, b) => a + b, 0) / prices.length) * 100) / 100;
    else extra += prices.reduce((a, b) => a + b, 0);
  }
  return extra;
}

export function toChoices(selection: ModifierSelection): CartModifierChoiceDto[] {
  return Object.entries(selection).flatMap(([groupId, options]) =>
    Object.entries(options)
      .filter(([, quantity]) => quantity > 0)
      .map(([optionId, quantity]) => ({ groupId, optionId, quantity })),
  );
}
