import type { EstablishmentDto, MemberDto, SettingsDto } from '@mawi/api-client';
import { DEFAULT_BRAND } from '@mawi/ui/brand';

export type DashboardMetricId =
  | 'sales_today'
  | 'avg_ticket'
  | 'open_orders'
  | 'schedule_today'
  | 'open_service_orders'
  | 'low_stock'
  | 'catalog_count'
  | 'customers_count';

/** Atalho do perfil: textos em `dashboard.presets.<perfil>.shortcuts.<id>` (i18n); só aparece com a permissão. */
export interface DashboardShortcut {
  id: string;
  href: string;
  permission: string;
}

/** Cards e atalhos por perfil; a frase do topo fica em `dashboard.presets.<perfil>.headline`. */
export interface ProfileDashboardPreset {
  profileCode: string;
  metrics: DashboardMetricId[];
  shortcuts: DashboardShortcut[];
}

export const PROFILE_DASHBOARD_PRESETS: Record<string, ProfileDashboardPreset> = {
  food_service: {
    profileCode: 'food_service',
    metrics: ['sales_today', 'open_orders', 'avg_ticket', 'low_stock'],
    shortcuts: [
      { id: 's1', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's2', href: '/catalogo/promocoes', permission: 'catalog.items.read' },
      { id: 's3', href: '/estoque', permission: 'inventory.stock.read' },
      { id: 's4', href: '/clientes', permission: 'customers.customers.read' },
    ],
  },
  retail: {
    profileCode: 'retail',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'catalog_count'],
    shortcuts: [
      { id: 's1', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's2', href: '/catalogo/precos', permission: 'catalog.items.read' },
      { id: 's3', href: '/estoque', permission: 'inventory.stock.read' },
      { id: 's4', href: '/clientes', permission: 'customers.customers.read' },
    ],
  },
  auto_parts: {
    profileCode: 'auto_parts',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'catalog_count'],
    shortcuts: [
      { id: 's1', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's2', href: '/estoque/entradas', permission: 'inventory.stock.read' },
      { id: 's3', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's4', href: '/catalogo/precos', permission: 'catalog.items.read' },
    ],
  },
  grocery: {
    profileCode: 'grocery',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'catalog_count'],
    shortcuts: [
      { id: 's1', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's2', href: '/catalogo/promocoes', permission: 'catalog.items.read' },
      { id: 's3', href: '/estoque', permission: 'inventory.stock.read' },
      { id: 's4', href: '/estoque/entradas', permission: 'inventory.stock.read' },
    ],
  },
  beauty_wellness: {
    profileCode: 'beauty_wellness',
    metrics: ['schedule_today', 'sales_today', 'customers_count', 'low_stock'],
    shortcuts: [
      { id: 's1', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's2', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's3', href: '/configuracoes/equipe', permission: 'identity.users.read' },
      { id: 's4', href: '/configuracoes/unidades', permission: 'org.settings.write' },
    ],
  },
  health: {
    profileCode: 'health',
    metrics: ['schedule_today', 'customers_count', 'sales_today', 'avg_ticket'],
    shortcuts: [
      { id: 's1', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's2', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's3', href: '/configuracoes/campos-personalizados', permission: 'org.settings.write' },
      { id: 's4', href: '/configuracoes/equipe', permission: 'identity.users.read' },
    ],
  },
  repair_shop: {
    profileCode: 'repair_shop',
    metrics: ['open_service_orders', 'sales_today', 'low_stock', 'customers_count'],
    shortcuts: [
      { id: 's1', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's2', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's3', href: '/estoque', permission: 'inventory.stock.read' },
      { id: 's4', href: '/configuracoes/tipos-ativo', permission: 'org.settings.write' },
    ],
  },
  field_service: {
    profileCode: 'field_service',
    metrics: ['open_service_orders', 'schedule_today', 'low_stock', 'customers_count'],
    shortcuts: [
      { id: 's1', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's2', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's3', href: '/estoque', permission: 'inventory.stock.read' },
      { id: 's4', href: '/configuracoes/equipe', permission: 'identity.users.read' },
    ],
  },
  rental_booking: {
    profileCode: 'rental_booking',
    metrics: ['schedule_today', 'sales_today', 'customers_count', 'catalog_count'],
    shortcuts: [
      { id: 's1', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's2', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's3', href: '/configuracoes/unidades', permission: 'org.settings.write' },
      { id: 's4', href: '/catalogo/promocoes', permission: 'catalog.items.read' },
    ],
  },
  education: {
    profileCode: 'education',
    metrics: ['schedule_today', 'customers_count', 'sales_today', 'catalog_count'],
    shortcuts: [
      { id: 's1', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's2', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's3', href: '/configuracoes/equipe', permission: 'identity.users.read' },
      { id: 's4', href: '/configuracoes/terminologia', permission: 'org.settings.write' },
    ],
  },
  professional_services: {
    profileCode: 'professional_services',
    metrics: ['schedule_today', 'customers_count', 'sales_today', 'avg_ticket'],
    shortcuts: [
      { id: 's1', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's2', href: '/catalogo', permission: 'catalog.items.read' },
      { id: 's3', href: '/configuracoes/campos-personalizados', permission: 'org.settings.write' },
      { id: 's4', href: '/configuracoes/equipe', permission: 'identity.users.read' },
    ],
  },
  wholesale: {
    profileCode: 'wholesale',
    metrics: ['sales_today', 'avg_ticket', 'low_stock', 'customers_count'],
    shortcuts: [
      { id: 's1', href: '/catalogo/precos', permission: 'catalog.items.read' },
      { id: 's2', href: '/clientes', permission: 'customers.customers.read' },
      { id: 's3', href: '/estoque', permission: 'inventory.stock.read' },
      { id: 's4', href: '/catalogo', permission: 'catalog.items.read' },
    ],
  },
};

export function getProfileDashboardPreset(profileCode: string | undefined): ProfileDashboardPreset {
  const found = profileCode ? PROFILE_DASHBOARD_PRESETS[profileCode] : undefined;
  return found ?? PROFILE_DASHBOARD_PRESETS.retail!;
}

/** Passo do checklist; textos em `dashboard.checklist.<id>` (i18n). */
export interface ActivationStep {
  id: 'company' | 'brand' | 'catalog' | 'customers' | 'team';
  href: string;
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
    { id: 'company', href: '/configuracoes/unidades', completed: hasCompanyDetails },
    { id: 'brand', href: '/configuracoes/aparencia', completed: hasCustomBrand },
    { id: 'catalog', href: '/catalogo', completed: hasCatalogItems },
    { id: 'customers', href: '/clientes', completed: hasCustomers },
    { id: 'team', href: '/configuracoes/equipe', completed: hasTeamOrPin },
  ];
}
