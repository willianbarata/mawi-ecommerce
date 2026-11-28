'use client';

import { useCallback, useEffect, useState } from 'react';
import { addLine, loadBag, saveBag, setQuantity, type BagLine } from '@/lib/menu';

/** Sacola do cardápio guardada no aparelho (uma por loja). Valores são só estimativa; o servidor recalcula. */
export function useMenuBag(host: string) {
  const [bag, setBag] = useState<BagLine[]>([]);
  const [ready, setReady] = useState(false);

  useEffect(() => {
    setBag(loadBag(host));
    setReady(true);
  }, [host]);

  const update = useCallback(
    (next: (current: BagLine[]) => BagLine[]) =>
      setBag((current) => {
        const value = next(current);
        saveBag(host, value);
        return value;
      }),
    [host],
  );

  return {
    bag,
    ready,
    add: (line: BagLine) => update((b) => addLine(b, line)),
    setQuantity: (key: string, quantity: number) => update((b) => setQuantity(b, key, quantity)),
    clear: () => update(() => []),
  };
}
