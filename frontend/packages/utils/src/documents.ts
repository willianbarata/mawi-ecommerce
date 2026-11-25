/**
 * Validação e máscaras de documentos brasileiros.
 * Mesmas regras do backend (Orbe.SharedKernel.ValueObjects): CPF, CNPJ (inclusive alfanumérico), CEP, telefone.
 */

export const onlyDigits = (value: string | null | undefined): string => (value ?? '').replace(/\D/g, '');

const cpfCheckDigit = (digits: number[], startWeight: number): number => {
  const sum = digits.reduce((acc, d, i) => acc + d * (startWeight - i), 0);
  const rest = sum % 11;
  return rest < 2 ? 0 : 11 - rest;
};

export function isValidCpf(value: string | null | undefined): boolean {
  const digits = onlyDigits(value);
  if (digits.length !== 11 || /^(\d)\1{10}$/.test(digits)) return false;
  const nums = [...digits].map(Number);
  return cpfCheckDigit(nums.slice(0, 9), 10) === nums[9] && cpfCheckDigit(nums.slice(0, 10), 11) === nums[10];
}

const CNPJ_W1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
const CNPJ_W2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

/** Normaliza CNPJ numérico ou alfanumérico: mantém letras e dígitos em maiúsculas. */
export const normalizeCnpj = (value: string | null | undefined): string =>
  (value ?? '').replace(/[^0-9a-zA-Z]/g, '').toUpperCase();

export function isValidCnpj(value: string | null | undefined): boolean {
  const v = normalizeCnpj(value);
  if (!/^[0-9A-Z]{12}\d{2}$/.test(v) || /^(.)\1{13}$/.test(v)) return false;
  const vals = [...v].map((c) => c.charCodeAt(0) - 48);
  const dv = (weights: number[]) => {
    const rest = weights.reduce((acc, w, i) => acc + w * (vals[i] ?? 0), 0) % 11;
    return rest < 2 ? 0 : 11 - rest;
  };
  return dv(CNPJ_W1) === vals[12] && dv(CNPJ_W2) === vals[13];
}

export const isValidCpfOrCnpj = (value: string | null | undefined): boolean =>
  normalizeCnpj(value).length > 11 ? isValidCnpj(value) : isValidCpf(value);

export function formatCpf(value: string): string {
  const d = onlyDigits(value).slice(0, 11);
  return d
    .replace(/^(\d{3})(\d)/, '$1.$2')
    .replace(/^(\d{3})\.(\d{3})(\d)/, '$1.$2.$3')
    .replace(/\.(\d{3})(\d)/, '.$1-$2');
}

export function formatCnpj(value: string): string {
  const v = normalizeCnpj(value).slice(0, 14);
  const parts: [number, number, string][] = [
    [0, 2, ''],
    [2, 5, '.'],
    [5, 8, '.'],
    [8, 12, '/'],
    [12, 14, '-'],
  ];
  return parts
    .filter(([start]) => v.length > start)
    .map(([start, end, sep]) => sep + v.slice(start, end))
    .join('');
}

/** Máscara dinâmica: CPF até 11 caracteres, CNPJ acima disso. */
export const formatCpfCnpj = (value: string): string =>
  normalizeCnpj(value).length > 11 ? formatCnpj(value) : formatCpf(value);

/** CPF mascarado para exibição pública (LGPD): ***.456.789-** */
export function maskCpf(value: string): string {
  const d = onlyDigits(value);
  return d.length === 11 ? `***.${d.slice(3, 6)}.${d.slice(6, 9)}-**` : '';
}

export const isValidCep = (value: string | null | undefined): boolean => {
  const d = onlyDigits(value);
  return d.length === 8 && d !== '00000000';
};

export const formatCep = (value: string): string => onlyDigits(value).slice(0, 8).replace(/^(\d{5})(\d)/, '$1-$2');

/** Normaliza telefone para dígitos sem DDI (DDD + número). */
export function normalizePhone(value: string | null | undefined): string {
  let d = onlyDigits(value);
  if (d.startsWith('55') && (d.length === 12 || d.length === 13)) d = d.slice(2);
  return d.replace(/^0+/, '');
}

export function isValidPhone(value: string | null | undefined): boolean {
  const d = normalizePhone(value);
  if (d[0] === '0' || d[1] === '0') return false;
  if (d.length === 10) return /^[1-9]{2}[2-5]/.test(d);
  if (d.length === 11) return /^[1-9]{2}9/.test(d);
  return false;
}

export function formatPhone(value: string): string {
  const d = normalizePhone(value).slice(0, 11);
  if (d.length <= 2) return d.length ? `(${d}` : '';
  if (d.length <= 6) return `(${d.slice(0, 2)}) ${d.slice(2)}`;
  if (d.length <= 10) return `(${d.slice(0, 2)}) ${d.slice(2, 6)}-${d.slice(6)}`;
  return `(${d.slice(0, 2)}) ${d.slice(2, 7)}-${d.slice(7)}`;
}

/** Link de conversa no WhatsApp (wa.me) com mensagem opcional. */
export const whatsappLink = (phone: string, message?: string): string =>
  `https://wa.me/55${normalizePhone(phone)}${message ? `?text=${encodeURIComponent(message)}` : ''}`;
