/**
 * Junta chamadas concorrentes com a mesma chave numa só execução e reaproveita o resultado por `reuseMs`.
 *
 * Uso: renovação de sessão no BFF. O painel dispara várias chamadas ao mesmo tempo; quando o access token vence,
 * todas recebem 401 juntas e tentariam renovar com o mesmo refresh token. Como o refresh token é de uso único,
 * só a primeira renovação valeria e as outras derrubariam a sessão. Com isto, só uma chamada vai à API e as demais
 * (inclusive as que chegam logo depois ainda com o cookie antigo) recebem a mesma sessão nova.
 */
export function createSingleFlight<T>(reuseMs: number) {
  const entries = new Map<string, { promise: Promise<T>; at: number }>();

  return (key: string, run: () => Promise<T>, now: number = Date.now()): Promise<T> => {
    for (const [k, e] of entries) {
      if (now - e.at > reuseMs) entries.delete(k);
    }

    const existing = entries.get(key);
    if (existing) return existing.promise;

    const promise = run();
    entries.set(key, { promise, at: now });
    // Falha não fica guardada: a próxima tentativa vai à API de novo.
    promise.catch(() => entries.delete(key));
    return promise;
  };
}
