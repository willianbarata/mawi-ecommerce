/** Mesma regra de curingas do backend (PermissionFormat.Grants): "*", "modulo.*", "modulo.recurso.*". */
export function can(granted: readonly string[] | undefined, required: string): boolean {
  if (!granted) return false;
  return granted.some((g) => g === '*' || g === required || (g.endsWith('.*') && required.startsWith(g.slice(0, -1))));
}
