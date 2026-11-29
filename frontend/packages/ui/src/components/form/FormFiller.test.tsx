import { describe, expect, it } from 'vitest';
import { answerText, formComplete, type FormFillerQuestion } from './FormFiller';

const questions: FormFillerQuestion[] = [
  { id: 'alergias', label: 'Alergias', type: 'text', required: true },
  { id: 'gestante', label: 'Gestante?', type: 'yesno', required: true },
  { id: 'pele', label: 'Pele', type: 'choice', options: ['Seca', 'Oleosa'], required: false },
];

describe('ficha/anamnese (F9-BE-10)', () => {
  it('só está completa com as obrigatórias respondidas (espaços não contam)', () => {
    expect(formComplete(questions, {})).toBe(false);
    expect(formComplete(questions, { alergias: '  ', gestante: 'no' })).toBe(false);
    expect(formComplete(questions, { alergias: 'Nenhuma', gestante: 'no' })).toBe(true);
  });

  it('sim/não aparece traduzido e o resto como foi respondido', () => {
    const labels = { yes: 'Sim', no: 'Não' };
    expect(answerText(questions[1], 'yes', labels)).toBe('Sim');
    expect(answerText(questions[1], 'no', labels)).toBe('Não');
    expect(answerText(questions[2], 'Seca', labels)).toBe('Seca');
    expect(answerText(undefined, 'qualquer', labels)).toBe('qualquer');
  });
});
