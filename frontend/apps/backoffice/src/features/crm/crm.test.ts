import { describe, expect, it } from 'vitest';
import { groupByStage, renderCampaign, toFilter, whatsappLink } from './crm';

describe('CRM: telas', () => {
  it('agrupa os negócios abertos por etapa com o total', () => {
    const stages = [{ id: 'a' }, { id: 'b' }];
    const groups = groupByStage(
      [
        { stageId: 'a', value: 100, status: 'Open' },
        { stageId: 'a', value: 50.5, status: 'Open' },
        { stageId: 'b', value: 999, status: 'Won' },
      ],
      stages,
    );
    expect(groups.map((g) => [g.stageId, g.deals.length, g.total])).toEqual([
      ['a', 2, 150.5],
      ['b', 0, 0],
    ]);
  });

  it('prévia da campanha usa o primeiro nome e o cupom', () => {
    expect(renderCampaign('Oi {nome}! Cupom {cupom}', 'Ana Maria Souza', 'black10')).toBe('Oi Ana! Cupom BLACK10');
  });

  it('link de WhatsApp com DDI e texto', () => {
    expect(whatsappLink('(11) 98888-7777', 'Olá')).toBe('https://wa.me/5511988887777?text=Ol%C3%A1');
    expect(whatsappLink('123')).toBeNull();
  });

  it('formulário vazio vira filtro sem restrições', () => {
    expect(toFilter({ minOrders: '', inactiveDays: '60', tags: 'vip, atacado', classes: ['AtRisk'], consent: '' })).toMatchObject({
      minOrders: null,
      inactiveDays: 60,
      tags: ['vip', 'atacado'],
      classes: ['AtRisk'],
      consent: null,
      birthdayThisMonth: false,
    });
  });
});
