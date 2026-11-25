/**
 * Terminologia por perfil de negócio (docs/01-segmentos-perfis.md §1).
 * A mesma tela mostra "Cliente", "Paciente", "Tutor" ou "Aluno" conforme o perfil do tenant.
 * O tenant pode sobrescrever qualquer termo (vem de GET /me/context).
 */

export type TermKey =
  | 'customer'
  | 'customers'
  | 'asset'
  | 'assets'
  | 'professional'
  | 'professionals'
  | 'appointment'
  | 'appointments'
  | 'serviceOrder'
  | 'serviceOrders'
  | 'product'
  | 'products';

export type Terminology = Record<TermKey, string>;

export const defaultTerminology: Terminology = {
  customer: 'Cliente',
  customers: 'Clientes',
  asset: 'Item do cliente',
  assets: 'Itens do cliente',
  professional: 'Profissional',
  professionals: 'Profissionais',
  appointment: 'Agendamento',
  appointments: 'Agendamentos',
  serviceOrder: 'Ordem de serviço',
  serviceOrders: 'Ordens de serviço',
  product: 'Produto',
  products: 'Produtos',
};

export type BusinessProfileCode =
  | 'retail'
  | 'auto_parts'
  | 'grocery'
  | 'food_service'
  | 'beauty_wellness'
  | 'health'
  | 'repair_shop'
  | 'field_service'
  | 'rental_booking'
  | 'education'
  | 'professional_services'
  | 'wholesale';

/** Sobrescritas por perfil (presets). */
export const profileTerminology: Record<BusinessProfileCode, Partial<Terminology>> = {
  retail: {},
  auto_parts: { asset: 'Veículo', assets: 'Veículos', product: 'Peça', products: 'Peças' },
  grocery: {},
  food_service: { product: 'Item do cardápio', products: 'Cardápio' },
  beauty_wellness: { appointment: 'Horário', appointments: 'Agenda' },
  health: {
    customer: 'Paciente',
    customers: 'Pacientes',
    professional: 'Profissional de saúde',
    professionals: 'Profissionais de saúde',
    appointment: 'Consulta',
    appointments: 'Consultas',
  },
  repair_shop: { asset: 'Equipamento', assets: 'Equipamentos', professional: 'Técnico', professionals: 'Técnicos' },
  field_service: { asset: 'Equipamento', assets: 'Equipamentos', professional: 'Técnico', professionals: 'Técnicos' },
  rental_booking: { appointment: 'Reserva', appointments: 'Reservas' },
  education: { customer: 'Aluno', customers: 'Alunos', professional: 'Professor', professionals: 'Professores', appointment: 'Aula', appointments: 'Aulas' },
  professional_services: {},
  wholesale: { customer: 'Cliente (PJ)', customers: 'Clientes (PJ)' },
};

/** Resolve a terminologia final: padrão ← perfil ← sobrescritas do tenant. */
export function resolveTerminology(
  profile: BusinessProfileCode | undefined,
  overrides: Partial<Terminology> = {},
): Terminology {
  return { ...defaultTerminology, ...(profile ? profileTerminology[profile] : {}), ...overrides };
}

/** Pet shop usa "Tutor" e "Pet" — exemplo de sobrescrita de tenant sobre o perfil "retail". */
export const petShopOverrides: Partial<Terminology> = {
  customer: 'Tutor',
  customers: 'Tutores',
  asset: 'Pet',
  assets: 'Pets',
};
