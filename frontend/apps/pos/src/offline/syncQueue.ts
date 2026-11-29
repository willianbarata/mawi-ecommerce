import type { PendingSale, PosDatabase } from './db';
import { uuidv7 } from './uuidv7';

export type SendSale = (sale: PendingSale) => Promise<'ok' | 'retry' | 'rejected'>;

const activeFlushes = new WeakMap<PosDatabase, Promise<{ sent: number; remaining: number }>>();

/** Enfileira uma venda feita no caixa (online ou offline). */
export async function enqueueSale(db: PosDatabase, payload: unknown, now = Date.now()): Promise<string> {
  const id = uuidv7(now);
  await db.pendingSales.add({ id, createdAt: new Date(now).toISOString(), payload, status: 'pending', attempts: 0, nextAttemptAt: now });
  return id;
}

/**
 * Envia as vendas pendentes em ordem de criação. Idempotente no servidor (Idempotency-Key = id):
 * reenviar após queda de conexão não duplica a venda (CA-POS-03).
 * Repetição exponencial: 2, 4, 8... segundos (máx. 5 min).
 */
export async function flushQueue(db: PosDatabase, send: SendSale, now = Date.now()): Promise<{ sent: number; remaining: number }> {
  const active = activeFlushes.get(db);
  if (active) return active;

  // Web Locks serializa também abas diferentes do mesmo caixa; o WeakMap cobre chamadas no mesmo contexto.
  const flush = typeof navigator !== 'undefined' && navigator.locks
    ? navigator.locks.request(`orbe-pos-sync-${db.name}`, () => flushPendingSales(db, send, now))
    : flushPendingSales(db, send, now);
  activeFlushes.set(db, flush);
  try {
    return await flush;
  } finally {
    activeFlushes.delete(db);
  }
}

async function flushPendingSales(db: PosDatabase, send: SendSale, now: number): Promise<{ sent: number; remaining: number }> {
  const due = await db.pendingSales.where('nextAttemptAt').belowOrEqual(now).sortBy('createdAt');
  let sent = 0;

  for (const sale of due) {
    if (sale.status === 'failed') continue;
    await db.pendingSales.update(sale.id, { status: 'sending' });
    let outcome: Awaited<ReturnType<SendSale>>;
    try {
      outcome = await send(sale);
    } catch {
      outcome = 'retry';
    }

    if (outcome === 'ok') {
      await db.pendingSales.delete(sale.id);
      sent++;
    } else if (outcome === 'rejected') {
      await db.pendingSales.update(sale.id, { status: 'failed', lastError: 'Recusada pelo servidor' });
    } else {
      const attempts = sale.attempts + 1;
      const delay = Math.min(300_000, 2 ** attempts * 1000);
      await db.pendingSales.update(sale.id, { status: 'pending', attempts, nextAttemptAt: now + delay });
      // Mantém a ordem: se uma falhou por rede, as próximas provavelmente também falharão.
      break;
    }
  }

  return { sent, remaining: await db.pendingSales.count() };
}
