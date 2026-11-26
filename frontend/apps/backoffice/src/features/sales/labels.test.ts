import { describe, expect, it } from 'vitest';
import { changeFor, nextSteps } from './labels';

describe('vendas', () => {
  it('sugere o próximo passo e o atalho para concluir conforme o atendimento', () => {
    expect(nextSteps('Placed', 'Delivery').map((s) => s.status)).toEqual(['Confirmed', 'Completed']);
    expect(nextSteps('Ready', 'Delivery').map((s) => s.status)).toEqual(['Dispatched', 'Completed']);
    expect(nextSteps('Ready', 'Counter').map((s) => s.status)).toEqual(['Completed']);
    expect(nextSteps('Completed', 'Counter')).toEqual([]);
    expect(nextSteps('Draft', 'Counter')).toEqual([]);
  });

  it('calcula o troco só quando recebe mais', () => {
    expect(changeFor(18, 20)).toBe(2);
    expect(changeFor(18, 18)).toBe(0);
    expect(changeFor(18, null)).toBe(0);
  });
});
