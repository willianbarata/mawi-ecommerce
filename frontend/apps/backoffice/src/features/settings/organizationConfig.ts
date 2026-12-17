import { defaultTerminology, profileTerminology, type BusinessProfileCode, type TermKey, type Terminology } from '@mawi/i18n';

export const CUSTOM_FIELD_TARGETS: { code: string; label: string; description: string }[] = [
  { code: 'customer', label: 'Clientes', description: 'Ex.: convênio, grau OD/OE (ótica), profissão, código externo.' },
  { code: 'product', label: 'Catálogo (produtos e serviços)', description: 'Ex.: espécie indicada, estação/coleção, faixa etária, voltagem.' },
  { code: 'asset', label: 'Itens do cliente (ativos)', description: 'Ex.: vacinas em dia, número do motor, cor secundária.' },
  { code: 'service_order', label: 'Ordens de serviço', description: 'Ex.: número do sinistro, seguradora, local da chave.' },
  { code: 'appointment', label: 'Agendamentos', description: 'Ex.: preferência de bebida, sala reservada, observação clínica.' },
  { code: 'order', label: 'Pedidos e vendas', description: 'Ex.: mensagem do cartão (floricultura), número do pedido B2B.' },
];

export const CUSTOM_FIELD_TYPES: { code: string; label: string }[] = [
  { code: 'Text', label: 'Texto' },
  { code: 'Number', label: 'Número' },
  { code: 'Date', label: 'Data' },
  { code: 'Select', label: 'Lista de opções' },
  { code: 'Boolean', label: 'Sim / Não' },
  { code: 'File', label: 'Arquivo / Foto' },
];

export const ASSET_TYPE_PRESETS: { code: string; name: string; description: string; sampleFields: string[] }[] = [
  {
    code: 'vehicle',
    name: 'Veículo',
    description: 'Oficinas mecânicas, autoelétricas, estética automotiva e autopeças.',
    sampleFields: ['Placa', 'Marca', 'Modelo', 'Ano', 'Cor', 'Chassi', 'Km atual', 'Combustível'],
  },
  {
    code: 'motorcycle',
    name: 'Moto / Bicicleta',
    description: 'Oficinas de motos e bicicletarias.',
    sampleFields: ['Placa', 'Marca', 'Modelo', 'Ano', 'Cor', 'Chassi/Quadro'],
  },
  {
    code: 'device',
    name: 'Aparelho eletrônico',
    description: 'Assistências técnicas de celulares, notebooks, computadores e eletrodomésticos.',
    sampleFields: ['Tipo', 'Marca', 'Modelo', 'IMEI/Série', 'Cor', 'Senha/Padrão (protegido)', 'Acessórios deixados'],
  },
  {
    code: 'pet',
    name: 'Pet',
    description: 'Pet shops, banho e tosa e clínicas veterinárias.',
    sampleFields: ['Nome', 'Espécie', 'Raça', 'Porte', 'Sexo', 'Nascimento', 'Peso (kg)', 'Alergias'],
  },
  {
    code: 'property',
    name: 'Imóvel / Local',
    description: 'Serviços em campo, limpeza, dedetização, reformas e imobiliárias.',
    sampleFields: ['Endereço', 'Tipo', 'Área (m²)', 'Observações de acesso'],
  },
  {
    code: 'equipment',
    name: 'Equipamento',
    description: 'Ar-condicionado, energia solar, segurança eletrônica e manutenção industrial.',
    sampleFields: ['Tipo', 'Marca', 'Modelo', 'Série', 'Capacidade (BTUs, kWp...)', 'Instalação', 'Local'],
  },
  {
    code: 'dependent',
    name: 'Dependente',
    description: 'Escolas, cursos, clínicas pediátricas e atendimento familiar.',
    sampleFields: ['Nome', 'Nascimento', 'Parentesco'],
  },
  {
    code: 'generic',
    name: 'Item genérico',
    description: 'Chaveiros, costureiras, lavanderias, tapeçarias e locação em geral.',
    sampleFields: ['Nome', 'Descrição'],
  },
];

export const TERMINOLOGY_GROUPS: {
  group: string;
  singularKey: TermKey;
  pluralKey: TermKey;
  singularLabel: string;
  pluralLabel: string;
  examples: string;
}[] = [
  {
    group: 'Pessoas atendidas',
    singularKey: 'customer',
    pluralKey: 'customers',
    singularLabel: 'Singular (ex.: Cliente)',
    pluralLabel: 'Plural (ex.: Clientes)',
    examples: 'Paciente / Pacientes (saúde), Tutor / Tutores (pet shop), Aluno / Alunos (educação)',
  },
  {
    group: 'Itens / Ativos do cliente',
    singularKey: 'asset',
    pluralKey: 'assets',
    singularLabel: 'Singular (ex.: Item do cliente)',
    pluralLabel: 'Plural (ex.: Itens do cliente)',
    examples: 'Veículo / Veículos (oficina), Aparelho / Aparelhos (assistência), Pet / Pets (pet shop)',
  },
  {
    group: 'Catálogo de vendas',
    singularKey: 'product',
    pluralKey: 'products',
    singularLabel: 'Singular (ex.: Produto)',
    pluralLabel: 'Plural (ex.: Produtos)',
    examples: 'Item do cardápio / Cardápio (alimentação), Peça / Peças (autopeças)',
  },
  {
    group: 'Equipe de atendimento',
    singularKey: 'professional',
    pluralKey: 'professionals',
    singularLabel: 'Singular (ex.: Profissional)',
    pluralLabel: 'Plural (ex.: Profissionais)',
    examples: 'Técnico / Técnicos (oficina e campo), Professor / Professores (escola)',
  },
  {
    group: 'Agenda',
    singularKey: 'appointment',
    pluralKey: 'appointments',
    singularLabel: 'Singular (ex.: Agendamento)',
    pluralLabel: 'Plural (ex.: Agendamentos)',
    examples: 'Consulta / Consultas (saúde), Horário / Agenda (beleza), Reserva / Reservas (locação)',
  },
  {
    group: 'Ordens de serviço',
    singularKey: 'serviceOrder',
    pluralKey: 'serviceOrders',
    singularLabel: 'Singular (ex.: Ordem de serviço)',
    pluralLabel: 'Plural (ex.: Ordens de serviço)',
    examples: 'Chamado / Chamados, Orçamento técnico / Orçamentos técnicos',
  },
];

/**
 * Gera uma chave snake_case válida (`^[a-z][a-z0-9_]{1,39}$`) a partir do rótulo em português:
 * "Grau OD (Longe)" → "grau_od_longe".
 */
export function slugifyFieldKey(label: string): string {
  const normalized = label
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '_')
    .replace(/^_+|_+$/g, '');

  if (!normalized) return '';
  const startsWithLetter = /^[a-z]/.test(normalized) ? normalized : `c_${normalized}`;
  const padded = startsWithLetter.length < 2 ? `${startsWithLetter}_1` : startsWithLetter;
  return padded.slice(0, 40).replace(/_+$/g, '');
}

export function isValidFieldKey(key: string): boolean {
  return /^[a-z][a-z0-9_]{1,39}$/.test(key);
}

/** Retorna os termos padrão do perfil (sem as sobrescritas personalizadas do tenant). */
export function getProfileBaseTerminology(profileCode: string | undefined): Terminology {
  const code = profileCode as BusinessProfileCode | undefined;
  return {
    ...defaultTerminology,
    ...(code && profileTerminology[code] ? profileTerminology[code] : {}),
  };
}

/** Filtra apenas os termos que diferem do padrão do perfil para gravar no backend. */
export function buildTerminologyOverrides(current: Terminology, profileCode: string | undefined): Record<string, string> {
  const base = getProfileBaseTerminology(profileCode);
  const overrides: Record<string, string> = {};
  for (const key of Object.keys(defaultTerminology) as TermKey[]) {
    const val = current[key]?.trim();
    if (val && val !== base[key]) {
      overrides[key] = val;
    }
  }
  return overrides;
}
