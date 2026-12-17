import type { PublicModifierGroupDto } from '@mawi/api-client';
import { describe, expect, it } from 'vitest';
import { canIncrement, choose, estimateExtra, pendingGroups, toChoices, type ModifierSelection } from './modifiers';

const massa: PublicModifierGroupDto = {
  id: 'massa',
  name: 'Massa',
  min: 1,
  max: 1,
  allowRepeat: false,
  pricing: 'Sum',
  options: [
    { id: 'trad', name: 'Tradicional', price: 0, available: true },
    { id: 'int', name: 'Integral', price: 5, available: true },
  ],
};
const adicionais: PublicModifierGroupDto = {
  id: 'add',
  name: 'Adicionais',
  min: 0,
  max: 3,
  allowRepeat: true,
  pricing: 'Sum',
  options: [{ id: 'bacon', name: 'Bacon', price: 4, available: true }],
};
const sabores: PublicModifierGroupDto = {
  id: 'sab',
  name: 'Sabores',
  min: 1,
  max: 2,
  allowRepeat: false,
  pricing: 'Highest',
  options: [
    { id: 'cal', name: 'Calabresa', price: 50, available: true },
    { id: 'cam', name: 'Camarão', price: 70, available: true },
  ],
};

describe('complementos da página do produto', () => {
  it('CA-FOOD-02 grupo obrigatório fica pendente até escolher', () => {
    let sel: ModifierSelection = {};
    expect(pendingGroups([massa, adicionais], sel).map((g) => g.id)).toEqual(['massa']);
    sel = choose(massa, sel, 'int', 1);
    expect(pendingGroups([massa, adicionais], sel)).toEqual([]);
  });

  it('escolha única troca a opção e respeita máximo e repetição', () => {
    let sel = choose(massa, {}, 'trad', 1);
    sel = choose(massa, sel, 'int', 1);
    expect(sel.massa).toEqual({ int: 1 });

    sel = choose(adicionais, sel, 'bacon', 3);
    expect(canIncrement(adicionais, sel, 'bacon')).toBe(false);
    expect(canIncrement(sabores, choose(sabores, {}, 'cal', 1), 'cal')).toBe(false);
    expect(canIncrement(sabores, choose(sabores, {}, 'cal', 1), 'cam')).toBe(true);
  });

  it('CA-FOOD-01 estimativa soma, ou cobra pelo maior (meio a meio)', () => {
    let sel = choose(massa, {}, 'int', 1);
    sel = choose(adicionais, sel, 'bacon', 2);
    expect(estimateExtra([massa, adicionais], sel)).toBe(13);
    sel = choose(sabores, choose(sabores, {}, 'cal', 1), 'cam', 1);
    expect(estimateExtra([sabores], sel)).toBe(70);
    expect(toChoices(sel)).toEqual([
      { groupId: 'sab', optionId: 'cal', quantity: 1 },
      { groupId: 'sab', optionId: 'cam', quantity: 1 },
    ]);
  });
});
