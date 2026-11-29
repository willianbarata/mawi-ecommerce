/** Mesma regra de curingas do backend (PermissionFormat.Grants): "*", "modulo.*", "modulo.recurso.*". */
export function can(granted: readonly string[] | undefined, required: string): boolean {
  if (!granted) return false;
  return granted.some((g) => g === '*' || g === required || (g.endsWith('.*') && required.startsWith(g.slice(0, -1))));
}

/** Módulo de que cada tela do menu depende (o resto é núcleo). */
export const NAV_MODULES: Record<string, string> = {
  pedidos: 'foodservice',
  'cardapio-digital': 'foodservice',
  entregas: 'foodservice',
  salao: 'foodservice',
  cozinha: 'foodservice',
  encomendas: 'foodservice',
  caixas: 'pos',
  fiscal: 'fiscal',
  agenda: 'scheduling',
  'minha-agenda': 'scheduling',
};

/** Menu só com as telas dos módulos ativos da empresa (perfil/plano — docs/10 §6.4). */
export function withActiveModules<T extends { key: string }>(items: T[], modules: readonly string[] | undefined): T[] {
  if (!modules) return items;
  return items.filter((i) => !NAV_MODULES[i.key] || modules.includes(NAV_MODULES[i.key]!));
}
