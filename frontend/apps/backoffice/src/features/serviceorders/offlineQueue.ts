/**
 * Fila offline do app do técnico (F10-FE-06, CA-SO-05): sem internet, fotos, assinatura, checklist, check-in/out e
 * etapas ficam guardados no aparelho (IndexedDB) e sobem em ordem ao reconectar. Arquivos ganham um id local
 * ("local:…") que é trocado pelo id real depois do upload; cada requisição leva a própria Idempotency-Key, então
 * reenviar depois de uma queda no meio não duplica nada no servidor.
 */

export type QueueOp =
  | { seq: number; kind: 'upload'; localId: string; blob: Blob; name: string }
  | { seq: number; kind: 'request'; method: 'POST' | 'PUT'; url: string; body: unknown; key: string; label: string };

export interface QueueStore {
  all(): Promise<QueueOp[]>;
  put(op: QueueOp): Promise<void>;
  remove(seq: number): Promise<void>;
  getMap(): Promise<Record<string, string>>;
  setMap(map: Record<string, string>): Promise<void>;
}

export interface QueueTransport {
  upload(blob: Blob, name: string): Promise<string>;
  send(method: 'POST' | 'PUT', url: string, body: unknown, key: string): Promise<void>;
}

export const LOCAL_PREFIX = 'local:';

let counter = 0;
const nextSeq = () => Date.now() * 1000 + (counter++ % 1000);
const uuid = () => (typeof crypto !== 'undefined' && 'randomUUID' in crypto ? crypto.randomUUID() : `${Date.now()}-${Math.random().toString(16).slice(2)}`);

/** Guarda um arquivo para subir depois; devolve o id local usado nas respostas do checklist/check-out. */
export async function queueUpload(store: QueueStore, blob: Blob, name: string): Promise<string> {
  const localId = `${LOCAL_PREFIX}${uuid()}`;
  await store.put({ seq: nextSeq(), kind: 'upload', localId, blob, name });
  return localId;
}

export async function queueRequest(store: QueueStore, method: 'POST' | 'PUT', url: string, body: unknown, label: string): Promise<void> {
  await store.put({ seq: nextSeq(), kind: 'request', method, url, body, key: uuid(), label });
}

/** Troca ids locais pelos ids reais em qualquer texto do corpo (inclusive listas "a,b,c" das fotos). */
export function replaceLocal(value: unknown, map: Record<string, string>): unknown {
  if (typeof value === 'string') {
    return value.includes(LOCAL_PREFIX) ? value.replace(/local:[0-9a-f-]+/gi, (m) => map[m] ?? m) : value;
  }
  if (Array.isArray(value)) return value.map((v) => replaceLocal(v, map));
  if (value && typeof value === 'object') return Object.fromEntries(Object.entries(value).map(([k, v]) => [k, replaceLocal(v, map)]));
  return value;
}

export interface FlushResult {
  sent: number;
  pending: number;
  error?: string;
}

/** Envia a fila em ordem; para no primeiro erro (a ordem importa: foto → checklist → concluir). */
export async function flushQueue(store: QueueStore, transport: QueueTransport): Promise<FlushResult> {
  const ops = (await store.all()).sort((a, b) => a.seq - b.seq);
  const map = await store.getMap();
  let sent = 0;
  for (const op of ops) {
    try {
      if (op.kind === 'upload') {
        map[op.localId] = await transport.upload(op.blob, op.name);
        await store.setMap(map);
      } else {
        await transport.send(op.method, op.url, replaceLocal(op.body, map), op.key);
      }
      await store.remove(op.seq);
      sent++;
    } catch (e) {
      return { sent, pending: ops.length - sent, error: e instanceof Error ? e.message : String(e) };
    }
  }
  return { sent, pending: 0 };
}

/** Armazenamento em memória (testes e navegadores sem IndexedDB). */
export function memoryStore(): QueueStore {
  const ops = new Map<number, QueueOp>();
  let map: Record<string, string> = {};
  return {
    all: async () => [...ops.values()],
    put: async (op) => void ops.set(op.seq, op),
    remove: async (seq) => void ops.delete(seq),
    getMap: async () => ({ ...map }),
    setMap: async (m) => void (map = { ...m }),
  };
}

/** IndexedDB do navegador: guarda Blobs (fotos) sem converter. */
export function indexedDbStore(name = 'mawi-tecnico'): QueueStore {
  const open = () =>
    new Promise<IDBDatabase>((resolve, reject) => {
      const req = indexedDB.open(name, 1);
      req.onupgradeneeded = () => {
        req.result.createObjectStore('ops', { keyPath: 'seq' });
        req.result.createObjectStore('meta');
      };
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => reject(req.error);
    });
  const run = async <T>(storeName: string, mode: IDBTransactionMode, fn: (s: IDBObjectStore) => IDBRequest<T>) => {
    const db = await open();
    return new Promise<T>((resolve, reject) => {
      const tx = db.transaction(storeName, mode);
      const req = fn(tx.objectStore(storeName));
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => reject(req.error);
      tx.oncomplete = () => db.close();
    });
  };
  return {
    all: () => run<QueueOp[]>('ops', 'readonly', (s) => s.getAll() as IDBRequest<QueueOp[]>),
    put: async (op) => void (await run('ops', 'readwrite', (s) => s.put(op))),
    remove: async (seq) => void (await run('ops', 'readwrite', (s) => s.delete(seq))),
    getMap: async () => ((await run<Record<string, string> | undefined>('meta', 'readonly', (s) => s.get('map') as IDBRequest<Record<string, string> | undefined>)) ?? {}),
    setMap: async (m) => void (await run('meta', 'readwrite', (s) => s.put(m, 'map'))),
  };
}
