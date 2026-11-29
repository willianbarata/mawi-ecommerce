import 'fake-indexeddb/auto';
import { beforeEach, describe, expect, it } from 'vitest';
import { PosDatabase } from './db';
import { enqueueSale, flushQueue } from './syncQueue';
import { uuidv7 } from './uuidv7';

let db: PosDatabase;

beforeEach(async () => {
  db = new PosDatabase(`test-${Math.random()}`);
  await db.open();
});

describe('fila de vendas offline (CA-POS-03)', () => {
  it('envia 20 vendas feitas sem internet exatamente uma vez cada, em ordem', async () => {
    for (let i = 0; i < 20; i++) await enqueueSale(db, { n: i }, 1_000 + i);

    const received: number[] = [];
    const result = await flushQueue(db, async (sale) => {
      received.push((sale.payload as { n: number }).n);
      return 'ok';
    }, 10_000);

    expect(result).toEqual({ sent: 20, remaining: 0 });
    expect(received).toEqual([...Array(20).keys()]);
  });

  it('não envia a mesma venda duas vezes quando a sincronização é iniciada em paralelo', async () => {
    await enqueueSale(db, { total: 43.7 }, 1_000);
    let sends = 0;
    let release!: () => void;
    const gate = new Promise<void>((resolve) => { release = resolve; });
    const send = async () => {
      sends++;
      await gate;
      return 'ok' as const;
    };

    const first = flushQueue(db, send, 2_000);
    const second = flushQueue(db, send, 2_000);
    release();

    expect(await Promise.all([first, second])).toEqual([{ sent: 1, remaining: 0 }, { sent: 1, remaining: 0 }]);
    expect(sends).toBe(1);
  });

  it('falha de rede reagenda com backoff e reenvia com a mesma chave', async () => {
    const id = await enqueueSale(db, { total: 43.7 }, 1_000);
    const keys: string[] = [];

    await flushQueue(db, async (s) => (keys.push(s.id), 'retry'), 1_000);
    const after = await db.pendingSales.get(id);
    expect(after?.attempts).toBe(1);
    expect(after?.nextAttemptAt).toBe(3_000);

    expect((await flushQueue(db, async () => 'ok', 2_000)).sent).toBe(0); // ainda não venceu
    const done = await flushQueue(db, async (s) => (keys.push(s.id), 'ok'), 3_000);
    expect(done).toEqual({ sent: 1, remaining: 0 });
    expect(keys).toEqual([id, id]);
  });

  it('venda recusada fica marcada para revisão e não bloqueia as demais', async () => {
    await enqueueSale(db, { bad: true }, 1);
    await enqueueSale(db, { bad: false }, 2);
    const result = await flushQueue(db, async (s) => ((s.payload as { bad: boolean }).bad ? 'rejected' : 'ok'), 10);
    expect(result).toEqual({ sent: 1, remaining: 1 });
    expect((await db.pendingSales.toArray())[0]?.status).toBe('failed');
  });
});

describe('uuidv7', () => {
  it('é ordenável por tempo e tem versão 7', () => {
    const a = uuidv7(1000);
    const b = uuidv7(2000);
    expect(a < b).toBe(true);
    expect(a[14]).toBe('7');
  });
});
