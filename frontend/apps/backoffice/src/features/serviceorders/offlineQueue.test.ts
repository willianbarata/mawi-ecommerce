import { describe, expect, it } from 'vitest';
import { flushQueue, memoryStore, queueRequest, queueUpload, replaceLocal, type QueueTransport } from './offlineQueue';

function fakeTransport(failOn?: string) {
  const calls: string[] = [];
  let n = 0;
  const keys: string[] = [];
  const transport: QueueTransport = {
    upload: async (_blob, name) => {
      calls.push(`upload ${name}`);
      return `file-${++n}`;
    },
    send: async (method, url, body, key) => {
      if (failOn && url.includes(failOn)) throw new Error('offline');
      calls.push(`${method} ${url} ${JSON.stringify(body)}`);
      keys.push(key);
    },
  };
  return { transport, calls, keys };
}

describe('Fila offline do técnico (CA-SO-05)', () => {
  it('sobe 6 fotos e a assinatura antes do checklist e troca os ids locais', async () => {
    const store = memoryStore();
    const photos: string[] = [];
    for (let i = 1; i <= 6; i++) photos.push(await queueUpload(store, new Blob(['x']), `foto-${i}.png`));
    const sign = await queueUpload(store, new Blob(['s']), 'assinatura.png');
    await queueRequest(store, 'PUT', '/os/1/checklists/t', { answers: { fotos: photos.join(','), assinatura: sign } }, 'Checklist');
    await queueRequest(store, 'POST', '/os/1/stage', { status: 'Completed' }, 'Concluir');

    const { transport, calls } = fakeTransport();
    const result = await flushQueue(store, transport);

    expect(result).toEqual({ sent: 9, pending: 0 });
    expect(calls.slice(0, 7)).toEqual([...Array.from({ length: 6 }, (_, i) => `upload foto-${i + 1}.png`), 'upload assinatura.png']);
    expect(calls[7]).toBe('PUT /os/1/checklists/t {"answers":{"fotos":"file-1,file-2,file-3,file-4,file-5,file-6","assinatura":"file-7"}}');
    expect(calls[8]).toBe('POST /os/1/stage {"status":"Completed"}');
    expect(await store.all()).toHaveLength(0);
  });

  it('para no primeiro erro e reenvia o resto com a mesma chave depois', async () => {
    const store = memoryStore();
    await queueRequest(store, 'POST', '/visits/1/check-in', { latitude: -23.5 }, 'Check-in');
    await queueRequest(store, 'POST', '/os/1/stage', { status: 'InProgress' }, 'Iniciar');

    const first = fakeTransport('/stage');
    expect(await flushQueue(store, first.transport)).toMatchObject({ sent: 1, pending: 1, error: 'offline' });
    const pendingKey = (await store.all())[0];

    const second = fakeTransport();
    expect(await flushQueue(store, second.transport)).toEqual({ sent: 1, pending: 0 });
    expect(pendingKey?.kind === 'request' && second.keys[0] === pendingKey.key).toBe(true);
  });

  it('troca ids locais em textos, listas e objetos aninhados', () => {
    const map = { 'local:aa-1': 'F1', 'local:bb-2': 'F2' };
    expect(replaceLocal({ a: 'local:aa-1,local:bb-2', b: ['local:bb-2'], c: { d: 3, e: null } }, map)).toEqual({ a: 'F1,F2', b: ['F2'], c: { d: 3, e: null } });
  });
});
