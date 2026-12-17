'use client';

import {
  okData,
  publicCart,
  publicCartAddItem,
  publicCartRemoveItem,
  publicCartUpdateItem,
  type CartDto,
  type CartItemDto,
  type CartModifierChoiceDto,
} from '@mawi/api-client';
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { cartToken, resetCartToken } from '@/lib/browser';

interface CartContextValue {
  storefrontId: string;
  cart: CartDto | null;
  count: number;
  busy: boolean;
  error: boolean;
  open: boolean;
  setOpen: (open: boolean) => void;
  add: (itemId: string, variantId: string | null, quantity: number, modifiers?: CartModifierChoiceDto[]) => Promise<boolean>;
  /** Linha do carrinho (o mesmo produto pode aparecer com complementos diferentes). */
  setQuantity: (line: CartItemDto, quantity: number) => Promise<void>;
  remove: (line: CartItemDto) => Promise<void>;
  /** Token da sessão do carrinho (checkout). */
  token: () => string;
  /** Pedido feito: começa um carrinho novo. */
  reset: () => void;
}

const CartContext = createContext<CartContextValue | null>(null);

/** Carrinho anônimo da loja (F4-FE-04): sessão por token no aparelho, valores sempre vindos da API. */
export function CartProvider({ storefrontId, children }: { storefrontId: string; children: ReactNode }) {
  const [cart, setCart] = useState<CartDto | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(false);
  const [open, setOpen] = useState(false);

  const token = useCallback(() => cartToken(storefrontId), [storefrontId]);

  const run = useCallback(async (call: () => Promise<{ status: number; data: unknown }>) => {
    setBusy(true);
    setError(false);
    try {
      const data = okData(await call()) as CartDto | undefined;
      if (data) setCart(data);
      return Boolean(data);
    } catch {
      setError(true);
      return false;
    } finally {
      setBusy(false);
    }
  }, []);

  useEffect(() => {
    void run(() => publicCart({ storefrontId, sessionToken: token() }));
  }, [run, storefrontId, token]);

  const value = useMemo<CartContextValue>(
    () => ({
      storefrontId,
      cart,
      count: cart?.items.reduce((sum, i) => sum + i.quantity, 0) ?? 0,
      busy,
      error,
      open,
      setOpen,
      token,
      add: async (itemId, variantId, quantity, modifiers) => {
        const ok = await run(() => publicCartAddItem({ storefrontId, sessionToken: token(), itemId, variantId, quantity, modifiers: modifiers ?? [] }));
        if (ok) setOpen(true);
        return ok;
      },
      setQuantity: async (line, quantity) => {
        await run(() => publicCartUpdateItem(line.itemId, { storefrontId, sessionToken: token(), variantId: line.variantId, quantity, lineId: line.id }));
      },
      remove: async (line) => {
        await run(() => publicCartRemoveItem(line.itemId, { storefrontId, sessionToken: token(), lineId: line.id, ...(line.variantId ? { variantId: line.variantId } : {}) }));
      },
      reset: () => {
        resetCartToken(storefrontId);
        setCart(null);
      },
    }),
    [busy, cart, error, open, run, storefrontId, token],
  );

  return <CartContext.Provider value={value}>{children}</CartContext.Provider>;
}

export function useCart(): CartContextValue {
  const value = useContext(CartContext);
  if (!value) throw new Error('useCart fora do CartProvider');
  return value;
}
