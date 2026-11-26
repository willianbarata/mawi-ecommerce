import type { EstablishmentDto, MemberDto, SettingsDto } from '@orbe/api-client';
import { DEFAULT_BRAND } from '@orbe/ui/brand';

export type DashboardMetricId =
  | 'sales_today'
  | 'avg_ticket'
  | 'open_orders'
  | 'schedule_today'
  | 'open_service_orders'
  | 'low_stock'
  | 'catalog_count'
  | 'customers_count';

export interface ProfileDashboardPreset {
  profileCode: string;
  headline: string;
  metrics: DashboardMetricId[];
  shortcuts: { label: string; href: string; description: string }[];
}

export const PROFILE_DASHBOARD_PRESETS: Record<string, ProfileDashboardPreset> = {
  food_service: {
    profileCode: 'food_service',
    headline: 'Acompanhe pedidos do cardápio, vendas de balcão e estoque de insumos.',
    metrics: ['sales_today', 'open_orders', 'avg_ticket', 'low_stock'],
    shortcuts: [
      { label: 'Cardápio e itens', href: '/catalogo', description: 'Pratos, pizzas, bebidas e adicionais.' },
      { label: 'Promoções e happy hour', href: '/catalogo/promocoes', description: 'Descontos por horário e combos.' },
      { label: 'Estoque e entradas', href: '/estoque', description: 'Saldos, validade e notas fiscais.' },
      { label: 'Clientes', href: '/clientes', description: 'Cadastro rápido para delivery.' },
    ],
  },
  retail: {
    profileCode: 'retail',
    headline: 'Visão rápida das vendas da loja, catálogo com grade e alertas de reposição.',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'catalog_count'],
    shortcuts: [
      { label: 'Produtos e variações', href: '/catalogo', description: 'Grade tamanho × cor, código de barras e fotos.' },
      { label: 'Tabelas de preço e promoções', href: '/catalogo/precos', description: 'Atacado, varejo e leve X pague Y.' },
      { label: 'Estoque e inventário', href: '/estoque', description: 'Saldos por local, XML de NF-e e contagem.' },
      { label: 'Clientes', href: '/clientes', description: 'Histórico, endereços e LGPD.' },
    ],
  },
  auto_parts: {
    profileCode: 'auto_parts',
    headline: 'Controle de peças, aplicação veicular, estoque por corredor e vendas.',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'catalog_count'],
    shortcuts: [
      { label: 'Catálogo de peças', href: '/catalogo', description: 'Aplicação por veículo e códigos OEM.' },
      { label: 'Entrada por XML de NF-e', href: '/estoque/entradas', description: 'Importe notas de fornecedores com vínculo automático.' },
      { label: 'Clientes e oficinas', href: '/clientes', description: 'Frotas, veículos e limite de crédito.' },
      { label: 'Tabelas de preço', href: '/catalogo/precos', description: 'Preços especiais para mecânicos e balcão.' },
    ],
  },
  grocery: {
    profileCode: 'grocery',
    headline: 'Operação de caixa rápido, validade de lotes (FEFO) e reposição de gôndola.',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'catalog_count'],
    shortcuts: [
      { label: 'Produtos e códigos', href: '/catalogo', description: 'EAN, produtos pesáveis e categorias.' },
      { label: 'Promoções de gôndola', href: '/catalogo/promocoes', description: 'Leve 3 pague 2 e ofertas da semana.' },
      { label: 'Lotes e validade', href: '/estoque', description: 'Alertas de vencimento próximo e estoque mínimo.' },
      { label: 'Entrada de nota fiscal', href: '/estoque/entradas', description: 'Recebimento rápido via XML.' },
    ],
  },
  beauty_wellness: {
    profileCode: 'beauty_wellness',
    headline: 'Agenda do dia, atendimentos realizados, venda de produtos e retorno de clientes.',
    metrics: ['schedule_today', 'sales_today', 'customers_count', 'low_stock'],
    shortcuts: [
      { label: 'Serviços e produtos', href: '/catalogo', description: 'Cortes, procedimentos, duração e cosméticos.' },
      { label: 'Clientes', href: '/clientes', description: 'Ficha completa, preferências e histórico.' },
      { label: 'Equipe e profissionais', href: '/configuracoes/equipe', description: 'Cabeleireiros, barbeiros, esteticistas e recepção.' },
      { label: 'Horário de funcionamento', href: '/configuracoes/unidades', description: 'Expediente e feriados.' },
    ],
  },
  health: {
    profileCode: 'health',
    headline: 'Consultas do dia, prontuário/fichas de pacientes e faturamento da clínica.',
    metrics: ['schedule_today', 'customers_count', 'sales_today', 'avg_ticket'],
    shortcuts: [
      { label: 'Pacientes', href: '/clientes', description: 'Cadastro, dependentes e consentimentos LGPD.' },
      { label: 'Procedimentos e consultas', href: '/catalogo', description: 'Serviços clínicos e valores.' },
      { label: 'Campos personalizados', href: '/configuracoes/campos-personalizados', description: 'Convênio, número da carteira e anamnese.' },
      { label: 'Corpo clínico e equipe', href: '/configuracoes/equipe', description: 'Profissionais de saúde e secretárias.' },
    ],
  },
  repair_shop: {
    profileCode: 'repair_shop',
    headline: 'Ordens de serviço por etapa, peças reservadas e vendas de balcão.',
    metrics: ['open_service_orders', 'sales_today', 'low_stock', 'customers_count'],
    shortcuts: [
      { label: 'Clientes e veículos/aparelhos', href: '/clientes', description: 'Busca por placa, IMEI, série ou telefone.' },
      { label: 'Peças e mão de obra', href: '/catalogo', description: 'Catálogo unificado de produtos e serviços.' },
      { label: 'Estoque de peças', href: '/estoque', description: 'Saldos, números de série e alertas de mínimo.' },
      { label: 'Tipos de ativo', href: '/configuracoes/tipos-ativo', description: 'Configure fichas de veículos e aparelhos.' },
    ],
  },
  field_service: {
    profileCode: 'field_service',
    headline: 'Chamados e visitas técnicas em campo, equipamentos atendidos e estoque móvel.',
    metrics: ['open_service_orders', 'schedule_today', 'low_stock', 'customers_count'],
    shortcuts: [
      { label: 'Clientes e equipamentos', href: '/clientes', description: 'Locais de atendimento e ativos instalados.' },
      { label: 'Serviços e materiais', href: '/catalogo', description: 'Instalação, manutenção preventiva e peças.' },
      { label: 'Estoque por local/veículo', href: '/estoque', description: 'Depósito central e carro do técnico.' },
      { label: 'Equipe técnica', href: '/configuracoes/equipe', description: 'Técnicos de campo e atendentes.' },
    ],
  },
  rental_booking: {
    profileCode: 'rental_booking',
    headline: 'Reservas do dia, disponibilidade de espaços/itens e faturamento.',
    metrics: ['schedule_today', 'sales_today', 'customers_count', 'catalog_count'],
    shortcuts: [
      { label: 'Espaços e itens locáveis', href: '/catalogo', description: 'Quadras, estúdios, equipamentos e diárias.' },
      { label: 'Clientes', href: '/clientes', description: 'Cadastro rápido e histórico de reservas.' },
      { label: 'Horários de funcionamento', href: '/configuracoes/unidades', description: 'Turnos e feriados.' },
      { label: 'Promoções por horário', href: '/catalogo/promocoes', description: 'Tarifas reduzidas em horários de menor movimento.' },
    ],
  },
  education: {
    profileCode: 'education',
    headline: 'Aulas do dia, alunos ativos e materiais didáticos.',
    metrics: ['schedule_today', 'customers_count', 'sales_today', 'catalog_count'],
    shortcuts: [
      { label: 'Alunos', href: '/clientes', description: 'Matrículas, responsáveis e contatos.' },
      { label: 'Cursos, aulas e materiais', href: '/catalogo', description: 'Modalidades, mensalidades e apostilas.' },
      { label: 'Professores e equipe', href: '/configuracoes/equipe', description: 'Acessos e permissões.' },
      { label: 'Terminologia', href: '/configuracoes/terminologia', description: 'Personalize termos como Aluno e Professor.' },
    ],
  },
  professional_services: {
    profileCode: 'professional_services',
    headline: 'Reuniões agendadas, carteira de clientes e propostas em andamento.',
    metrics: ['schedule_today', 'customers_count', 'sales_today', 'avg_ticket'],
    shortcuts: [
      { label: 'Carteira de clientes', href: '/clientes', description: 'Pessoas físicas, empresas e contatos.' },
      { label: 'Serviços e honorários', href: '/catalogo', description: 'Catálogo de serviços consultivos.' },
      { label: 'Campos personalizados', href: '/configuracoes/campos-personalizados', description: 'Dados específicos do seu segmento.' },
      { label: 'Equipe', href: '/configuracoes/equipe', description: 'Consultores e atendimento.' },
    ],
  },
  wholesale: {
    profileCode: 'wholesale',
    headline: 'Pedidos de atacado, tabelas de preço por volume e giro de estoque.',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'customers_count'],
    shortcuts: [
      { label: 'Tabelas de preço por quantidade', href: '/catalogo/precos', description: 'Preços diferenciados para revenda e volume.' },
      { label: 'Clientes PJ e rotas', href: '/clientes', description: 'Cadastro com CNPJ, endereço de entrega e tags.' },
      { label: 'Estoque e lotes', href: '/estoque', description: 'Saldos em depósitos, XML de compra e kardex.' },
      { label: 'Catálogo de produtos', href: '/catalogo', description: 'Caixas, fardos e unidades.' },
    ],
  },
};

export function getProfileDashboardPreset(profileCode: string | undefined): ProfileDashboardPreset {
  const found = profileCode ? PROFILE_DASHBOARD_PRESETS[profileCode] : undefined;
  return found ?? PROFILE_DASHBOARD_PRESETS.retail!;
}

export interface ActivationStep {
  id: string;
  title: string;
  description: string;
  href: string;
  actionLabel: string;
  completed: boolean;
}

export interface ActivationChecklistInput {
  establishments: EstablishmentDto[];
  settings?: SettingsDto;
  catalogTotalCount: number;
  customersTotalCount: number;
  members: MemberDto[];
}

/**
 * Avalia o progresso real do checklist de ativação (docs/50 §4 item 10 e docs/20 §20.1 passo 5)
 * com base nos dados já cadastrados pelo tenant.
 */
export function buildActivationChecklist(input: ActivationChecklistInput): ActivationStep[] {
  const hq = input.establishments[0];
  const hasCompanyDetails = Boolean(hq && (hq.document || hq.address || hq.phone));
  const hasCustomBrand = Boolean(
    input.settings &&
      (Boolean(input.settings.logoUrl) ||
        input.settings.primaryColor.toLowerCase() !== DEFAULT_BRAND.primary.toLowerCase() ||
        Object.keys(input.settings.terminology ?? {}).length > 0),
  );
  const hasCatalogItems = input.catalogTotalCount > 0;
  const hasCustomers = input.customersTotalCount > 0;
  const hasTeamOrPin = input.members.length > 1;

  return [
    {
      id: 'company',
      title: 'Completar dados da unidade e horário',
      description: 'Informe CNPJ/CPF, endereço, telefone e horário de funcionamento da sua unidade.',
      href: '/configuracoes/unidades',
      actionLabel: 'Configurar unidade',
      completed: hasCompanyDetails,
    },
    {
      id: 'brand',
      title: 'Personalizar marca e terminologia',
      description: 'Ajuste as cores, o logo e os termos do seu segmento para deixar o sistema com a sua cara.',
      href: '/configuracoes/aparencia',
      actionLabel: 'Personalizar marca',
      completed: hasCustomBrand,
    },
    {
      id: 'catalog',
      title: 'Cadastrar seus primeiros itens no catálogo',
      description: 'Adicione produtos ou serviços manualmente ou importe sua planilha CSV.',
      href: '/catalogo',
      actionLabel: 'Ir para o catálogo',
      completed: hasCatalogItems,
    },
    {
      id: 'customers',
      title: 'Registrar seu primeiro cliente',
      description: 'Cadastre um cliente (e seus veículos, aparelhos ou pets, quando aplicável).',
      href: '/clientes',
      actionLabel: 'Cadastrar cliente',
      completed: hasCustomers,
    },
    {
      id: 'team',
      title: 'Convidar equipe e definir permissões',
      description: 'Adicione vendedores, caixas, garçons ou técnicos com acesso controlado.',
      href: '/configuracoes/equipe',
      actionLabel: 'Gerenciar equipe',
      completed: hasTeamOrPin,
    },
  ];
}
