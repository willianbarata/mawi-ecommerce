import Dexie, { type EntityTable } from 'dexie';

/**
 * Banco local do PDV (IndexedDB) — docs/10 §11 e docs/33 §3 (Offline).
 * O servidor é a fonte da verdade para preço e estoque; vendas offline são sempre aceitas.
 */
export interface CachedItem {
  id: string;
  name: string;
  sku?: string;
  barcodes: string[];
  price: number;
  unit: string;
  updatedAt: string;
}

export type PendingStatus = 'pending' | 'sending' | 'failed';

export interface PendingSale {
  /** UUID v7 gerado no dispositivo: vira o Id e a Idempotency-Key da venda no servidor. */
  id: string;
  createdAt: string;
  payload: unknown;
  status: PendingStatus;
  attempts: number;
  lastError?: string;
  nextAttemptAt: number;
}

export interface SyncState {
  key: string;
  value: string;
}

export class PosDatabase extends Dexie {
  items!: EntityTable<CachedItem, 'id'>;
  pendingSales!: EntityTable<PendingSale, 'id'>;
  syncState!: EntityTable<SyncState, 'key'>;

  constructor(name = 'mawi-pos') {
    super(name);
    this.version(1).stores({
      items: 'id, sku, *barcodes, name, updatedAt',
      pendingSales: 'id, status, nextAttemptAt, createdAt',
      syncState: 'key',
    });
  }
}

let shared: PosDatabase | undefined;

/** Banco único da página: abrir e fechar a cada montagem quebra no modo estrito do React (DatabaseClosedError). */
export function getPosDatabase(): PosDatabase {
  shared ??= new PosDatabase();
  return shared;
}
