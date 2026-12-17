'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import Grid from '@mui/material/Grid';
import LinearProgress from '@mui/material/LinearProgress';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import ArrowForwardIcon from '@mui/icons-material/ArrowForward';
import BuildOutlinedIcon from '@mui/icons-material/BuildOutlined';
import CalendarMonthOutlinedIcon from '@mui/icons-material/CalendarMonthOutlined';
import CategoryOutlinedIcon from '@mui/icons-material/CategoryOutlined';
import CheckCircleIcon from '@mui/icons-material/CheckCircle';
import Inventory2OutlinedIcon from '@mui/icons-material/Inventory2Outlined';
import PaymentsOutlinedIcon from '@mui/icons-material/PaymentsOutlined';
import PeopleOutlineIcon from '@mui/icons-material/PeopleOutline';
import RadioButtonUncheckedIcon from '@mui/icons-material/RadioButtonUnchecked';
import ReceiptLongOutlinedIcon from '@mui/icons-material/ReceiptLongOutlined';
import ShoppingBagOutlinedIcon from '@mui/icons-material/ShoppingBagOutlined';
import StorefrontOutlinedIcon from '@mui/icons-material/StorefrontOutlined';
import WarningAmberOutlinedIcon from '@mui/icons-material/WarningAmberOutlined';
import {
  okData,
  useGetCurrentTenant,
  useGetMeContext,
  useGetMyCalendar,
  useGetOrgSettings,
  useGetPlatformCatalog,
  useGetSalesSummary,
  useGetSchedulingCalendar,
  useGetStockAlerts,
  useListEstablishments,
  useListMembers,
  useSearchCatalogItems,
  useSearchCustomers,
} from '@mawi/api-client';
import { PageContainer, PageHeader, StatCard, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import NextLink from 'next/link';
import { useEffect, useState, type ReactNode } from 'react';
import {
  buildActivationChecklist,
  getProfileDashboardPreset,
  type DashboardMetricId,
} from '@/features/dashboard/profileDashboard';
import { can } from '@/lib/permissions';

const CHECKLIST_DISMISSED_KEY = 'mawi_activation_checklist_dismissed';

/**
 * Painel inicial por perfil com cards de indicadores, alertas reais de estoque/catálogo/clientes
 * e checklist de ativação (docs/20 §20.13 e docs/50 §4 item 10 — F1-FE-03).
 */
/** Card só aparece para quem pode ver o dado (senão mostraria zero enganoso). */
const METRIC_PERMISSIONS: Record<DashboardMetricId, string[]> = {
  sales_today: ['sales.orders.read'],
  avg_ticket: ['sales.orders.read'],
  open_orders: ['sales.orders.read'],
  schedule_today: ['scheduling.appointments.read', 'scheduling.own.read'],
  open_service_orders: ['serviceorders.orders.read', 'serviceorders.own.read'],
  low_stock: ['inventory.stock.read'],
  catalog_count: ['catalog.items.read'],
  customers_count: ['customers.customers.read'],
};

export default function InicioPage() {
  const t = useTranslations();
  const d = useTranslations('dashboard');
  const me = okData(useGetMeContext().data);
  const tenant = okData(useGetCurrentTenant().data);
  const catalogInfo = okData(useGetPlatformCatalog().data);
  const establishments = okData(useListEstablishments().data) ?? [];
  const settings = okData(useGetOrgSettings().data);

  const permissions = me?.permissions ?? [];
  const canReadCatalog = can(permissions, 'catalog.items.read');
  const canReadCustomers = can(permissions, 'customers.customers.read');
  const canReadInventory = can(permissions, 'inventory.stock.read');
  const canReadUsers = can(permissions, 'identity.users.read');
  const canReadSales = can(permissions, 'sales.orders.read');
  // Checklist de ativação é tarefa de quem configura a empresa (dono/gerente), não de profissional ou caixa.
  const canSetUp = can(permissions, 'org.settings.write');

  const catalogItems = okData(useSearchCatalogItems({ page: 1, pageSize: 1 }, { query: { enabled: canReadCatalog } }).data);
  const customers = okData(useSearchCustomers({ page: 1, pageSize: 1 }, { query: { enabled: canReadCustomers } }).data);
  const stockAlerts = okData(useGetStockAlerts(undefined, { query: { enabled: canReadInventory } }).data) ?? [];
  const members = okData(useListMembers({ query: { enabled: canReadUsers } }).data) ?? [];
  const sales = okData(useGetSalesSummary({ query: { enabled: canReadSales, refetchInterval: 30_000 } }).data);
  // Agenda de hoje: a recepção vê a agenda toda; o profissional, só a dele.
  const canReadAgenda = can(permissions, 'scheduling.appointments.read');
  const canReadOwnAgenda = !canReadAgenda && can(permissions, 'scheduling.own.read');
  const todayStart = new Date();
  todayStart.setHours(0, 0, 0, 0);
  const todayRange = { from: todayStart.toISOString(), to: new Date(todayStart.getTime() + 86_400_000).toISOString() };
  const agendaToday = okData(useGetSchedulingCalendar(todayRange, { query: { enabled: canReadAgenda, refetchInterval: 60_000 } }).data);
  const myAgendaToday = okData(useGetMyCalendar(todayRange, { query: { enabled: canReadOwnAgenda, refetchInterval: 60_000 } }).data);
  const scheduledToday = (agendaToday ?? myAgendaToday ?? []).filter((a) => !['Canceled', 'Expired', 'NoShow'].includes(a.status)).length;

  const [checklistDismissed, setChecklistDismissed] = useState(false);

  useEffect(() => {
    if (typeof window !== 'undefined') {
      setChecklistDismissed(window.localStorage.getItem(CHECKLIST_DISMISSED_KEY) === '1');
    }
  }, []);

  const profileCode = tenant?.profileCode;
  const profileName = catalogInfo?.profiles.find((p) => p.code === profileCode)?.name;
  const preset = getProfileDashboardPreset(profileCode);
  const hq = establishments[0];

  const checklist = buildActivationChecklist({
    establishments,
    settings,
    catalogTotalCount: catalogItems?.totalCount ?? 0,
    customersTotalCount: customers?.totalCount ?? 0,
    members,
  });

  const completedSteps = checklist.filter((s) => s.completed).length;
  const progressPercent = Math.round((completedSteps / checklist.length) * 100);

  const renderMetricCard = (metricId: DashboardMetricId): { label: string; value: string; hint?: string; icon: ReactNode; delta?: number } => {
    switch (metricId) {
      case 'sales_today':
        return {
          label: d('salesToday'),
          value: formatMoney(sales?.salesToday ?? 0),
          hint: d('salesTodayHint', { count: sales?.ordersToday ?? 0, yesterday: formatMoney(sales?.salesYesterday ?? 0) }),
          icon: <PaymentsOutlinedIcon fontSize="small" />,
          delta: sales && sales.salesYesterday > 0 ? Math.round(((sales.salesToday - sales.salesYesterday) / sales.salesYesterday) * 100) : undefined,
        };
      case 'avg_ticket':
        return {
          label: d('avgTicket'),
          value: formatMoney(sales?.averageTicket ?? 0),
          hint: d('avgTicketHint'),
          icon: <ReceiptLongOutlinedIcon fontSize="small" />,
        };
      case 'open_orders':
        return {
          label: d('openOrders'),
          value: String(sales?.openOrders ?? 0),
          hint: sales && sales.toReceive > 0 ? d('toReceive', { value: formatMoney(sales.toReceive) }) : d('openOrdersHint'),
          icon: <ShoppingBagOutlinedIcon fontSize="small" />,
        };
      case 'schedule_today':
        return {
          label: d('scheduleToday', { term: t('nav.schedule') }),
          value: String(scheduledToday),
          hint: d('scheduleTodayHint'),
          icon: <CalendarMonthOutlinedIcon fontSize="small" />,
        };
      case 'open_service_orders':
        return {
          label: d('openServiceOrders', { term: t('nav.serviceOrders') }),
          value: '0',
          hint: d('openServiceOrdersHint'),
          icon: <BuildOutlinedIcon fontSize="small" />,
        };
      case 'low_stock':
        return {
          label: d('lowStock'),
          value: String(stockAlerts.length),
          hint: stockAlerts.length > 0 ? d('lowStockHint') : d('stockOk'),
          icon: <Inventory2OutlinedIcon fontSize="small" />,
        };
      case 'catalog_count':
        return {
          label: d('catalogCount', { term: t('nav.catalog') }),
          value: String(catalogItems?.totalCount ?? 0),
          hint: d('catalogCountHint'),
          icon: <CategoryOutlinedIcon fontSize="small" />,
        };
      case 'customers_count':
        return {
          label: d('customersCount', { term: t('nav.customers') }),
          value: String(customers?.totalCount ?? 0),
          hint: d('customersCountHint'),
          icon: <PeopleOutlineIcon fontSize="small" />,
        };
    }
  };

  return (
    <PageContainer>
      <PageHeader
        title={me?.name ? d('hello', { name: me.name.split(' ')[0] ?? me.name }) : t('nav.home')}
        subtitle={d(`presets.${preset.profileCode}.headline` as 'presets.retail.headline')}
        actions={
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
            {profileName && <Chip size="small" label={d('profileChip', { name: profileName })} variant="outlined" />}
            {hq && (
              <StatusChip
                label={d(hq.isPaused ? 'unitPaused' : hq.isOpenNow ? 'unitOpen' : 'unitClosed', { name: hq.name })}
                tone={hq.isPaused ? 'warning' : hq.isOpenNow ? 'success' : 'neutral'}
              />
            )}
          </Stack>
        }
      />

      {tenant && !tenant.allowsWrites && (
        <Alert
          severity="error"
          sx={{ mb: 2.5 }}
          action={
            <Button component={NextLink} href="/configuracoes/modulos" color="inherit" size="small">
              {d('seeSubscription')}
            </Button>
          }
        >
          {d('readOnly')}
        </Alert>
      )}

      {tenant?.status === 'Trial' && tenant.trialEndsAt && (
        <Alert
          severity="info"
          icon={<StorefrontOutlinedIcon />}
          sx={{ mb: 2.5 }}
          action={
            <Button component={NextLink} href="/configuracoes/modulos" color="inherit" size="small">
              {d('modulesAndPlan')}
            </Button>
          }
        >
          {d('trial', { date: formatDate(tenant.trialEndsAt), address: `${tenant.slug}.mawi.app` })}
        </Alert>
      )}

      <Grid container spacing={2} sx={{ mb: 3 }}>
        {preset.metrics.filter((metricId) => METRIC_PERMISSIONS[metricId].some((permission) => can(permissions, permission))).map((metricId) => {
          const card = renderMetricCard(metricId);
          return (
            <Grid key={metricId} size={{ xs: 12, sm: 6, md: 3 }}>
              <StatCard label={card.label} value={card.value} hint={card.hint} icon={card.icon} delta={card.delta} />
            </Grid>
          );
        })}
      </Grid>

      {stockAlerts.length > 0 && (
        <Alert
          severity="warning"
          icon={<WarningAmberOutlinedIcon />}
          sx={{ mb: 3 }}
          action={
            <Button component={NextLink} href="/estoque" color="inherit" size="small">
              {d('seeStock')}
            </Button>
          }
        >
          {d('stockAlert', { count: stockAlerts.length })}
        </Alert>
      )}

      <Grid container spacing={3}>
        {canSetUp && !checklistDismissed && (
          <Grid size={{ xs: 12, md: 7 }}>
            <Card sx={{ height: '100%' }}>
              <CardContent>
                <Stack spacing={2}>
                  <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
                    <div>
                      <Typography variant="h6">{d('checklistTitle')}</Typography>
                      <Typography variant="body2" color="text.secondary">
                        {d('checklistProgress', { done: completedSteps, total: checklist.length })}
                      </Typography>
                    </div>
                    <Chip
                      label={`${progressPercent}%`}
                      color={progressPercent === 100 ? 'success' : 'primary'}
                      variant={progressPercent === 100 ? 'filled' : 'outlined'}
                    />
                  </Stack>

                  <LinearProgress variant="determinate" value={progressPercent} sx={{ height: 8, borderRadius: 4 }} />

                  <List disablePadding>
                    {checklist.map((step, index) => (
                      <Box key={step.id}>
                        {index > 0 && <Divider component="li" />}
                        <ListItem
                          disableGutters
                          sx={{ py: 1.5, flexDirection: { xs: 'column', sm: 'row' }, alignItems: { xs: 'flex-start', sm: 'center' }, gap: 1 }}
                        >
                          <Stack direction="row" spacing={1.5} sx={{ alignItems: 'flex-start', flex: 1, minWidth: 0 }}>
                            <ListItemIcon sx={{ minWidth: 32, mt: 0.5 }}>
                              {step.completed ? <CheckCircleIcon color="success" /> : <RadioButtonUncheckedIcon color="action" />}
                            </ListItemIcon>
                            <ListItemText
                              primary={
                                <Typography
                                  variant="subtitle2"
                                  sx={{ textDecoration: step.completed ? 'line-through' : 'none', color: step.completed ? 'text.secondary' : 'text.primary' }}
                                >
                                  {d(`checklist.${step.id}.title`)}
                                </Typography>
                              }
                              secondary={d(`checklist.${step.id}.description`)}
                            />
                          </Stack>
                          <Button
                            component={NextLink}
                            href={step.href}
                            size="small"
                            variant={step.completed ? 'text' : 'outlined'}
                            endIcon={<ArrowForwardIcon fontSize="small" />}
                            sx={{ alignSelf: { xs: 'flex-end', sm: 'center' }, whiteSpace: 'nowrap' }}
                          >
                            {step.completed ? d('review') : d(`checklist.${step.id}.action`)}
                          </Button>
                        </ListItem>
                      </Box>
                    ))}
                  </List>

                  {progressPercent === 100 && (
                    <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', pt: 1 }}>
                      <Typography variant="body2" color="success.main">
                        {d('checklistDone')}
                      </Typography>
                      <Button
                        size="small"
                        onClick={() => {
                          setChecklistDismissed(true);
                          window.localStorage.setItem(CHECKLIST_DISMISSED_KEY, '1');
                        }}
                      >
                        {d('hideChecklist')}
                      </Button>
                    </Stack>
                  )}
                </Stack>
              </CardContent>
            </Card>
          </Grid>
        )}

        <Grid size={{ xs: 12, md: !canSetUp || checklistDismissed ? 12 : 5 }}>
          <Stack spacing={2}>
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
              <Typography variant="h6">{d('shortcutsTitle')}</Typography>
              {canSetUp && checklistDismissed && (
                <Button
                  size="small"
                  onClick={() => {
                    setChecklistDismissed(false);
                    window.localStorage.removeItem(CHECKLIST_DISMISSED_KEY);
                  }}
                >
                  {d('showChecklist')}
                </Button>
              )}
            </Stack>
            <Grid container spacing={2}>
              {preset.shortcuts.filter((s) => can(permissions, s.permission)).map((shortcut) => (
                <Grid key={shortcut.id} size={{ xs: 12, sm: checklistDismissed ? 6 : 12 }}>
                  <Card variant="outlined">
                    <CardActionArea component={NextLink} href={shortcut.href}>
                      <CardContent>
                        <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
                          <div>
                            <Typography variant="subtitle1">{d(`presets.${preset.profileCode}.shortcuts.${shortcut.id}.label` as 'presets.retail.shortcuts.s1.label')}</Typography>
                            <Typography variant="body2" color="text.secondary">
                              {d(`presets.${preset.profileCode}.shortcuts.${shortcut.id}.description` as 'presets.retail.shortcuts.s1.description')}
                            </Typography>
                          </div>
                          <ArrowForwardIcon fontSize="small" color="action" />
                        </Stack>
                      </CardContent>
                    </CardActionArea>
                  </Card>
                </Grid>
              ))}
            </Grid>
          </Stack>
        </Grid>
      </Grid>
    </PageContainer>
  );
}
