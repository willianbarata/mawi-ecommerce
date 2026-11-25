import { describe, expect, it } from 'vitest';
import {
  formatCep,
  formatCnpj,
  formatCpf,
  formatCpfCnpj,
  formatMoney,
  formatPhone,
  formatQuantity,
  formatRelative,
  isValidCep,
  isValidCnpj,
  isValidCpf,
  isValidPhone,
  maskCpf,
  parseMoney,
  whatsappLink,
} from './index';

describe('documentos', () => {
  it('valida CPF', () => {
    expect(isValidCpf('529.982.247-25')).toBe(true);
    expect(isValidCpf('52998224724')).toBe(false);
    expect(isValidCpf('111.111.111-11')).toBe(false);
  });

  it('valida CNPJ numérico e alfanumérico (mesmas regras do backend)', () => {
    expect(isValidCnpj('11.222.333/0001-81')).toBe(true);
    expect(isValidCnpj('12.ABC.345/01DE-35')).toBe(true);
    expect(isValidCnpj('12ABC34501DE36')).toBe(false);
    expect(isValidCnpj('00000000000000')).toBe(false);
  });

  it('aplica máscaras enquanto o usuário digita', () => {
    expect(formatCpf('5299822')).toBe('529.982.2');
    expect(formatCpf('52998224725')).toBe('529.982.247-25');
    expect(formatCnpj('11222333000181')).toBe('11.222.333/0001-81');
    expect(formatCpfCnpj('529982247')).toBe('529.982.247');
    expect(formatCpfCnpj('112223330001')).toBe('11.222.333/0001');
    expect(maskCpf('52998224725')).toBe('***.982.247-**');
  });

  it('CEP', () => {
    expect(formatCep('01001000')).toBe('01001-000');
    expect(isValidCep('01001-000')).toBe(true);
    expect(isValidCep('0100100')).toBe(false);
  });

  it('telefone', () => {
    expect(formatPhone('11987654321')).toBe('(11) 98765-4321');
    expect(formatPhone('+55 11 3333-4444')).toBe('(11) 3333-4444');
    expect(formatPhone('119')).toBe('(11) 9');
    expect(isValidPhone('(11) 98765-4321')).toBe(true);
    expect(isValidPhone('11887654321')).toBe(false);
    expect(whatsappLink('(11) 98765-4321', 'Olá!')).toBe('https://wa.me/5511987654321?text=Ol%C3%A1!');
  });
});

describe('formatação', () => {
  it('dinheiro em reais', () => {
    expect(formatMoney('1234.5')).toBe('R$ 1.234,50');
    expect(formatMoney(0)).toBe('R$ 0,00');
    expect(parseMoney('R$ 1.234,56')).toBe(1234.56);
  });

  it('quantidade com unidade', () => {
    expect(formatQuantity(0.3, 'kg')).toBe('0,3 kg');
  });

  it('tempo relativo', () => {
    const now = new Date('2026-11-25T12:00:00Z');
    expect(formatRelative('2026-11-25T11:55:00Z', now)).toBe('há 5 min');
    expect(formatRelative('2026-11-24T11:00:00Z', now)).toBe('ontem');
  });
});
