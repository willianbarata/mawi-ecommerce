'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import PrintIcon from '@mui/icons-material/Print';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormGroup from '@mui/material/FormGroup';
import Grid from '@mui/material/Grid';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { useTheme } from '@mui/material/styles';
import {
  createCourier,
  createDeliveryArea,
  createMenuPeriod,
  deleteDeliveryArea,
  deleteMenuPeriod,
  getCourierSettlementPreview,
  okData,
  saveFoodserviceSettings,
  settleCourier,
  updateCourier,
  updateDeliveryArea,
  updateMenuPeriod,
  useGetFoodserviceSettings,
  useListCategories,
  useListCourierSettlements,
  useListCouriers,
  useListDeliveryAreas,
  useListMenuPeriods,
  type CourierDto,
  type CourierSettlementPreviewDto,
  type DeliveryAreaDto,
  type FoodserviceSettingsDto,
  type MenuPeriodDto,
  type OpeningHoursDto,
} from '@orbe/api-client';
import { EmptyState, LoadingSkeleton, MoneyField, PhoneField, ResponsiveDialog, ResponsiveList, StatusChip } from '@orbe/ui';
import { formatDateTime, formatMoney } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import QRCode from 'qrcode';
import { useEffect, useState } from 'react';
import { apiMessage, useStore } from '@/features/storefront/store';
import { menuUrl } from './board';
import { areaCircles, polygonText, parsePolygon } from './areas';

const DAYS = [0, 1, 2, 3, 4, 5, 6] as const;
const dayKey = (d: number) => `day${d}` as 'day0';

// ---------------------------------------------------------------- Configurações (F5-FE-05)

export function SettingsPanel() {
  const t = useTranslations('food');
  const query = useGetFoodserviceSettings();
  const loaded = okData(query.data);
  const [s, setS] = useState<FoodserviceSettingsDto | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  useEffect(() => {
    if (loaded) setS(loaded);
  }, [loaded]);
  if (!s) return <LoadingSkeleton />;
  const set = (patch: Partial<FoodserviceSettingsDto>) => setS((x) => (x ? { ...x, ...patch } : x));
  const setHours = (hours: OpeningHoursDto[]) => set({ hours });

  const save = async () => {
    setMessage(null);
    try {
      const res = okData(await saveFoodserviceSettings({ ...s }));
      if (res) setS(res);
      setMessage({ ok: true, text: t('saved') });
    } catch (e) {
      setMessage({ ok: false, text: apiMessage(e, t('saved')) });
    }
  };

  const num = (v: string, fallback = 0) => (v === '' ? fallback : Number(v));

  return (
    <Stack spacing={2}>
      <Card variant="outlined">
        <CardContent>
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, md: 6 }}>
              <TextField select fullWidth label={t('acceptance')} value={s.acceptanceMode} onChange={(e) => set({ acceptanceMode: e.target.value })}>
                <MenuItem value="Manual">{t('acceptManual')}</MenuItem>
                <MenuItem value="Automatic">{t('acceptAutomatic')}</MenuItem>
              </TextField>
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <TextField type="number" fullWidth label={t('prepMin')} value={s.prepTimeMinMinutes} onChange={(e) => set({ prepTimeMinMinutes: num(e.target.value, 1) })} />
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <TextField type="number" fullWidth label={t('prepMax')} value={s.prepTimeMaxMinutes} onChange={(e) => set({ prepTimeMaxMinutes: num(e.target.value, 1) })} />
            </Grid>
            <Grid size={{ xs: 12, md: 4 }}>
              <MoneyField label={t('minimumOrder')} value={s.minimumOrder} onChange={(v) => set({ minimumOrder: v })} fullWidth />
            </Grid>
            <Grid size={{ xs: 6, md: 4 }}>
              <TextField type="number" fullWidth label={t('alertMinutes')} value={s.unacceptedAlertMinutes} onChange={(e) => set({ unacceptedAlertMinutes: num(e.target.value, 3) })} />
            </Grid>
            <Grid size={{ xs: 6, md: 4 }}>
              <TextField type="number" fullWidth label={t('maxScheduleDays')} value={s.maxScheduleDays} disabled={!s.allowScheduling} onChange={(e) => set({ maxScheduleDays: num(e.target.value) })} />
            </Grid>
            <Grid size={{ xs: 12, md: 6 }}>
              <PhoneField label={t('alertPhone')} value={s.alertPhone ?? ''} onChange={(v) => set({ alertPhone: v || null })} fullWidth />
            </Grid>
            <Grid size={{ xs: 12, md: 6 }}>
              <TextField type="email" fullWidth label={t('alertEmail')} value={s.alertEmail ?? ''} onChange={(e) => set({ alertEmail: e.target.value || null })} />
            </Grid>
          </Grid>
          <FormGroup row sx={{ mt: 2 }}>
            <FormControlLabel control={<Switch checked={s.deliveryEnabled} onChange={(e) => set({ deliveryEnabled: e.target.checked })} />} label={t('deliveryEnabled')} />
            <FormControlLabel control={<Switch checked={s.pickupEnabled} onChange={(e) => set({ pickupEnabled: e.target.checked })} />} label={t('pickupEnabled')} />
            <FormControlLabel control={<Switch checked={s.allowScheduling} onChange={(e) => set({ allowScheduling: e.target.checked })} />} label={t('allowScheduling')} />
          </FormGroup>
        </CardContent>
      </Card>

      <Card variant="outlined">
        <CardContent>
          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('payments')}
          </Typography>
          <FormGroup row>
            <FormControlLabel control={<Checkbox checked={s.onlinePixEnabled} onChange={(e) => set({ onlinePixEnabled: e.target.checked })} />} label={t('payment.OnlinePix')} />
            <FormControlLabel control={<Checkbox checked={s.cashOnDeliveryEnabled} onChange={(e) => set({ cashOnDeliveryEnabled: e.target.checked })} />} label={t('payment.CashOnDelivery')} />
            <FormControlLabel control={<Checkbox checked={s.cardOnDeliveryEnabled} onChange={(e) => set({ cardOnDeliveryEnabled: e.target.checked })} />} label={t('payment.CardOnDelivery')} />
            <FormControlLabel control={<Checkbox checked={s.pixOnDeliveryEnabled} onChange={(e) => set({ pixOnDeliveryEnabled: e.target.checked })} />} label={t('payment.PixOnDelivery')} />
          </FormGroup>
          <Typography variant="subtitle1" fontWeight={700} sx={{ mt: 2 }} gutterBottom>
            {t('origin')}
          </Typography>
          <Grid container spacing={2}>
            <Grid size={6}>
              <TextField type="number" fullWidth label={t('latitude')} value={s.originLatitude ?? ''} onChange={(e) => set({ originLatitude: e.target.value === '' ? null : Number(e.target.value) })} />
            </Grid>
            <Grid size={6}>
              <TextField type="number" fullWidth label={t('longitude')} value={s.originLongitude ?? ''} onChange={(e) => set({ originLongitude: e.target.value === '' ? null : Number(e.target.value) })} />
            </Grid>
          </Grid>
        </CardContent>
      </Card>

      <Card variant="outlined">
        <CardContent>
          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('hours')}
          </Typography>
          <Stack spacing={1}>
            {s.hours.map((h, i) => (
              <Stack key={i} direction="row" spacing={1} alignItems="center">
                <TextField select size="small" label="" value={h.day} onChange={(e) => setHours(s.hours.map((x, j) => (j === i ? { ...x, day: Number(e.target.value) } : x)))} sx={{ minWidth: 130 }}>
                  {DAYS.map((d) => (
                    <MenuItem key={d} value={d}>
                      {t(dayKey(d))}
                    </MenuItem>
                  ))}
                </TextField>
                <TextField size="small" type="time" label={t('opens')} value={h.opens} onChange={(e) => setHours(s.hours.map((x, j) => (j === i ? { ...x, opens: e.target.value } : x)))} slotProps={{ inputLabel: { shrink: true } }} />
                <TextField size="small" type="time" label={t('closes')} value={h.closes} onChange={(e) => setHours(s.hours.map((x, j) => (j === i ? { ...x, closes: e.target.value } : x)))} slotProps={{ inputLabel: { shrink: true } }} />
                <IconButton aria-label={t('removeHours')} onClick={() => setHours(s.hours.filter((_, j) => j !== i))}>
                  <DeleteOutlineIcon />
                </IconButton>
              </Stack>
            ))}
            <Button startIcon={<AddIcon />} onClick={() => setHours([...s.hours, { day: 1, opens: '18:00', closes: '23:00' }])} sx={{ alignSelf: 'start' }}>
              {t('addHours')}
            </Button>
          </Stack>
        </CardContent>
      </Card>

      {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
      <Box>
        <Button variant="contained" size="large" onClick={save}>
          {t('save')}
        </Button>
      </Box>
    </Stack>
  );
}

// ---------------------------------------------------------------- Cardápio por horário (F5-BE-02)

export function PeriodsPanel() {
  const t = useTranslations('food');
  const query = useListMenuPeriods();
  const periods = okData(query.data) ?? [];
  const categories = okData(useListCategories().data) ?? [];
  const [editing, setEditing] = useState<MenuPeriodDto | null>(null);
  const empty: MenuPeriodDto = { id: '', name: '', days: [1, 2, 3, 4, 5], starts: '11:00', ends: '15:00', categoryIds: [], isActive: true };
  const catName = (id: string) => categories.find((c) => c.id === id)?.name ?? '—';
  return (
    <Stack spacing={2}>
      <Alert severity="info">{t('periodHint')}</Alert>
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing(empty)}>
          {t('periodNew')}
        </Button>
      </Box>
      <ResponsiveList
        rows={periods}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => setEditing(r)}
        empty={<EmptyState title={t('periods')} />}
        columns={[
          { field: 'name', headerName: t('periodName'), flex: 1.2, mobile: 'title' },
          { field: 'starts', headerName: t('periodDays'), flex: 2, mobile: 'subtitle', render: (r) => `${r.days.map((d) => t(dayKey(d)).slice(0, 3)).join(', ')} · ${r.starts}–${r.ends}` },
          { field: 'categoryIds', headerName: t('periodCategories'), flex: 1.5, render: (r) => r.categoryIds.map(catName).join(', ') },
          { field: 'isActive', headerName: '', flex: 0.6, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? t('active') : t('inactive')} tone={r.isActive ? 'success' : 'neutral'} /> },
        ]}
      />
      {editing && (
        <PeriodDialog
          period={editing}
          categories={categories.map((c) => ({ id: c.id, name: c.name }))}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            void query.refetch();
          }}
        />
      )}
    </Stack>
  );
}

function PeriodDialog({ period, categories, onClose, onSaved }: { period: MenuPeriodDto; categories: { id: string; name: string }[]; onClose: () => void; onSaved: () => void }) {
  const t = useTranslations('food');
  const [p, setP] = useState(period);
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      const body = { id: null, name: p.name, days: p.days, starts: p.starts, ends: p.ends, categoryIds: p.categoryIds, isActive: p.isActive };
      if (p.id) await updateMenuPeriod(p.id, body);
      else await createMenuPeriod(body);
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('saved')));
    }
  };
  const remove = async () => {
    await deleteMenuPeriod(p.id);
    onSaved();
  };
  return (
    <ResponsiveDialog
      open
      title={p.id ? p.name : t('periodNew')}
      onClose={onClose}
      actions={
        <>
          {p.id && (
            <Button color="error" onClick={remove} sx={{ mr: 'auto' }}>
              <DeleteOutlineIcon />
            </Button>
          )}
          <Button variant="contained" disabled={!p.name.trim() || p.days.length === 0 || p.categoryIds.length === 0} onClick={save}>
            {t('save')}
          </Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 460 } }}>
        <TextField label={t('periodName')} value={p.name} onChange={(e) => setP({ ...p, name: e.target.value })} />
        <Box>
          <Typography variant="subtitle2" gutterBottom>
            {t('periodDays')}
          </Typography>
          <ToggleButtonGroup value={p.days} onChange={(_, days: number[]) => setP({ ...p, days })} size="small" sx={{ flexWrap: 'wrap' }}>
            {DAYS.map((d) => (
              <ToggleButton key={d} value={d}>
                {t(dayKey(d)).slice(0, 3)}
              </ToggleButton>
            ))}
          </ToggleButtonGroup>
        </Box>
        <Stack direction="row" spacing={2}>
          <TextField type="time" label={t('periodStarts')} value={p.starts} onChange={(e) => setP({ ...p, starts: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} fullWidth />
          <TextField type="time" label={t('periodEnds')} value={p.ends} onChange={(e) => setP({ ...p, ends: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} fullWidth />
        </Stack>
        <TextField select SelectProps={{ multiple: true }} label={t('periodCategories')} value={p.categoryIds} onChange={(e) => setP({ ...p, categoryIds: e.target.value as unknown as string[] })}>
          {categories.map((c) => (
            <MenuItem key={c.id} value={c.id}>
              {c.name}
            </MenuItem>
          ))}
        </TextField>
        <FormControlLabel control={<Switch checked={p.isActive} onChange={(e) => setP({ ...p, isActive: e.target.checked })} />} label={t('active')} />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

// ---------------------------------------------------------------- Áreas de entrega com mapa (F5-FE-05)

function AreasMap({ areas, origin }: { areas: DeliveryAreaDto[]; origin: { lat: number; lng: number } | null }) {
  const t = useTranslations('food');
  const theme = useTheme();
  if (!origin) return null;
  const size = 320;
  const { circles, polygons, scale } = areaCircles(areas, origin, size);
  const colors = [theme.palette.primary.main, theme.palette.secondary.main, theme.palette.warning.main, theme.palette.success.main, theme.palette.info.main];
  return (
    <Card variant="outlined">
      <CardContent>
        <Typography variant="subtitle1" fontWeight={700}>
          {t('map')}
        </Typography>
        <Typography variant="caption" color="text.secondary">
          {t('mapHint')}
        </Typography>
        <Box component="svg" viewBox={`0 0 ${size} ${size}`} sx={{ width: '100%', maxWidth: 360, display: 'block', mx: 'auto', mt: 1 }} role="img" aria-label={t('map')}>
          <rect width={size} height={size} fill={theme.palette.action.hover} rx={12} />
          {[...circles].reverse().map((c, i) => (
            <circle key={c.id} cx={size / 2} cy={size / 2} r={c.r} fill={colors[i % colors.length]} fillOpacity={0.15} stroke={colors[i % colors.length]} strokeWidth={2} />
          ))}
          {polygons.map((p, i) => (
            <polygon key={p.id} points={p.points} fill={colors[(i + 2) % colors.length]} fillOpacity={0.2} stroke={colors[(i + 2) % colors.length]} strokeWidth={2} />
          ))}
          {circles.map((c) => (
            <text key={`l-${c.id}`} x={size / 2 + 4} y={size / 2 - c.r + 14} fontSize={11} fill={theme.palette.text.primary}>
              {c.label}
            </text>
          ))}
          <circle cx={size / 2} cy={size / 2} r={5} fill={theme.palette.error.main} />
        </Box>
        <Typography variant="caption" color="text.secondary" display="block" textAlign="center">
          {t('mapScale', { px: Math.round(scale) })}
        </Typography>
      </CardContent>
    </Card>
  );
}

export function AreasPanel() {
  const t = useTranslations('food');
  const query = useListDeliveryAreas();
  const settings = okData(useGetFoodserviceSettings().data);
  const areas = okData(query.data) ?? [];
  const [editing, setEditing] = useState<DeliveryAreaDto | null>(null);
  const empty: DeliveryAreaDto = { id: '', name: '', kind: 'Radius', fee: 5, minimumOrder: null, etaMinMinutes: 10, etaMaxMinutes: 20, districts: [], minKm: 0, maxKm: 3, polygon: [], isActive: true, sortOrder: areas.length };
  const summary = (a: DeliveryAreaDto) => {
    const detail =
      a.kind === 'District' ? t('areaSummaryDistrict', { count: a.districts.length }) : a.kind === 'Radius' ? t('areaSummaryRadius', { min: a.minKm ?? 0, max: a.maxKm ?? 0 }) : t('areaSummaryPolygon', { count: a.polygon.length });
    return `${detail} · ${formatMoney(a.fee)} · ${a.etaMinMinutes}–${a.etaMaxMinutes} min`;
  };
  const origin = settings?.originLatitude != null && settings.originLongitude != null ? { lat: settings.originLatitude, lng: settings.originLongitude } : null;
  return (
    <Grid container spacing={2}>
      <Grid size={{ xs: 12, md: 7 }}>
        <Stack spacing={2}>
          <Box>
            <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing(empty)}>
              {t('areaNew')}
            </Button>
          </Box>
          <ResponsiveList
            rows={areas}
            getRowId={(r) => r.id}
            loading={query.isLoading}
            error={query.isError}
            onRetry={() => query.refetch()}
            onRowClick={(r) => setEditing(r)}
            empty={<EmptyState title={t('deliveryAreas')} />}
            columns={[
              { field: 'name', headerName: t('areaName'), flex: 1.2, mobile: 'title' },
              { field: 'kind', headerName: t('areaKind'), flex: 2, mobile: 'subtitle', render: summary },
              { field: 'isActive', headerName: '', flex: 0.6, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? t('active') : t('inactive')} tone={r.isActive ? 'success' : 'neutral'} /> },
            ]}
          />
        </Stack>
      </Grid>
      <Grid size={{ xs: 12, md: 5 }}>
        <AreasMap areas={areas.filter((a) => a.isActive)} origin={origin} />
      </Grid>
      {editing && (
        <AreaDialog
          area={editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            void query.refetch();
          }}
        />
      )}
    </Grid>
  );
}

function AreaDialog({ area, onClose, onSaved }: { area: DeliveryAreaDto; onClose: () => void; onSaved: () => void }) {
  const t = useTranslations('food');
  const [a, setA] = useState(area);
  const [districts, setDistricts] = useState(area.districts.join('\n'));
  const [polygon, setPolygon] = useState(polygonText(area.polygon));
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    setError(null);
    const body = {
      id: null,
      name: a.name,
      kind: a.kind,
      fee: a.fee,
      minimumOrder: a.minimumOrder,
      etaMinMinutes: a.etaMinMinutes,
      etaMaxMinutes: a.etaMaxMinutes,
      districts: a.kind === 'District' ? districts.split('\n').map((d) => d.trim()).filter(Boolean) : null,
      minKm: a.kind === 'Radius' ? a.minKm : null,
      maxKm: a.kind === 'Radius' ? a.maxKm : null,
      polygon: a.kind === 'Polygon' ? parsePolygon(polygon) : null,
      isActive: a.isActive,
      sortOrder: a.sortOrder,
    };
    try {
      if (a.id) await updateDeliveryArea(a.id, body);
      else await createDeliveryArea(body);
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('saved')));
    }
  };
  const remove = async () => {
    await deleteDeliveryArea(a.id);
    onSaved();
  };
  const num = (v: string) => (v === '' ? null : Number(v));
  return (
    <ResponsiveDialog
      open
      title={a.id ? t('areaEdit') : t('areaNew')}
      onClose={onClose}
      actions={
        <>
          {a.id && (
            <Button color="error" onClick={remove} sx={{ mr: 'auto' }}>
              <DeleteOutlineIcon />
            </Button>
          )}
          <Button variant="contained" disabled={!a.name.trim()} onClick={save}>
            {t('save')}
          </Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 460 } }}>
        <TextField label={t('areaName')} value={a.name} onChange={(e) => setA({ ...a, name: e.target.value })} />
        <TextField select label={t('areaKind')} value={a.kind} onChange={(e) => setA({ ...a, kind: e.target.value })}>
          <MenuItem value="District">{t('kindDistrict')}</MenuItem>
          <MenuItem value="Radius">{t('kindRadius')}</MenuItem>
          <MenuItem value="Polygon">{t('kindPolygon')}</MenuItem>
        </TextField>
        {a.kind === 'District' && <TextField multiline minRows={3} label={t('districts')} value={districts} onChange={(e) => setDistricts(e.target.value)} />}
        {a.kind === 'Radius' && (
          <Stack direction="row" spacing={2}>
            <TextField type="number" label={t('minKm')} value={a.minKm ?? ''} onChange={(e) => setA({ ...a, minKm: num(e.target.value) })} fullWidth />
            <TextField type="number" label={t('maxKm')} value={a.maxKm ?? ''} onChange={(e) => setA({ ...a, maxKm: num(e.target.value) })} fullWidth />
          </Stack>
        )}
        {a.kind === 'Polygon' && <TextField multiline minRows={4} label={t('polygon')} value={polygon} onChange={(e) => setPolygon(e.target.value)} />}
        <Stack direction="row" spacing={2}>
          <MoneyField label={t('fee')} value={a.fee} onChange={(v) => setA({ ...a, fee: v })} fullWidth />
          <MoneyField label={t('areaMinimum')} value={a.minimumOrder ?? 0} onChange={(v) => setA({ ...a, minimumOrder: v || null })} fullWidth />
        </Stack>
        <Stack direction="row" spacing={2}>
          <TextField type="number" label={t('etaMin')} value={a.etaMinMinutes} onChange={(e) => setA({ ...a, etaMinMinutes: Number(e.target.value) || 0 })} fullWidth />
          <TextField type="number" label={t('etaMax')} value={a.etaMaxMinutes} onChange={(e) => setA({ ...a, etaMaxMinutes: Number(e.target.value) || 0 })} fullWidth />
        </Stack>
        <FormControlLabel control={<Switch checked={a.isActive} onChange={(e) => setA({ ...a, isActive: e.target.checked })} />} label={t('active')} />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

// ---------------------------------------------------------------- Entregadores e acerto (F5-FE-05)

export function CouriersPanel() {
  const t = useTranslations('food');
  const query = useListCouriers();
  const couriers = okData(query.data) ?? [];
  const history = okData(useListCourierSettlements().data) ?? [];
  const [editing, setEditing] = useState<CourierDto | null>(null);
  const [settling, setSettling] = useState<CourierSettlementPreviewDto | null>(null);
  const empty: CourierDto = { id: '', name: '', phone: '', vehicle: null, userId: null, isActive: true };
  const openSettlement = async (c: CourierDto) => setSettling(okData(await getCourierSettlementPreview(c.id)) ?? null);
  return (
    <Stack spacing={2}>
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing(empty)}>
          {t('courierNew')}
        </Button>
      </Box>
      <ResponsiveList
        rows={couriers}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => setEditing(r)}
        empty={<EmptyState title={t('couriers')} />}
        columns={[
          { field: 'name', headerName: t('courierName'), flex: 1.2, mobile: 'title' },
          { field: 'phone', headerName: t('courierPhone'), flex: 1, mobile: 'subtitle', render: (r) => `${r.phone}${r.vehicle ? ` · ${r.vehicle}` : ''}` },
          {
            field: 'id',
            headerName: t('settlement'),
            flex: 0.8,
            mobile: 'meta',
            render: (r) => (
              <Button size="small" onClick={(e) => { e.stopPropagation(); void openSettlement(r); }}>
                {t('settlement')}
              </Button>
            ),
          },
        ]}
      />
      {history.length > 0 && (
        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {t('history')}
            </Typography>
            {history.slice(0, 10).map((h) => (
              <Typography key={h.id} variant="body2">
                {formatDateTime(h.settledAt)} · {h.courierName} · {t('settlementDeliveries', { count: h.deliveries })} · {formatMoney(h.balance)}
              </Typography>
            ))}
          </CardContent>
        </Card>
      )}
      {editing && (
        <CourierDialog
          courier={editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            void query.refetch();
          }}
        />
      )}
      {settling && <SettlementDialog preview={settling} onClose={() => setSettling(null)} />}
    </Stack>
  );
}

function CourierDialog({ courier, onClose, onSaved }: { courier: CourierDto; onClose: () => void; onSaved: () => void }) {
  const t = useTranslations('food');
  const [c, setC] = useState(courier);
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      const body = { id: null, name: c.name, phone: c.phone, vehicle: c.vehicle, userId: c.userId || null, isActive: c.isActive };
      if (c.id) await updateCourier(c.id, body);
      else await createCourier(body);
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('saved')));
    }
  };
  return (
    <ResponsiveDialog
      open
      title={c.id ? t('courierEdit') : t('courierNew')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!c.name.trim() || c.phone.replace(/\D/g, '').length < 10} onClick={save}>
          {t('save')}
        </Button>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 420 } }}>
        <TextField label={t('courierName')} value={c.name} onChange={(e) => setC({ ...c, name: e.target.value })} />
        <PhoneField label={t('courierPhone')} value={c.phone} onChange={(v) => setC({ ...c, phone: v })} />
        <TextField label={t('courierVehicle')} value={c.vehicle ?? ''} onChange={(e) => setC({ ...c, vehicle: e.target.value || null })} />
        <TextField label={t('courierUser')} value={c.userId ?? ''} onChange={(e) => setC({ ...c, userId: e.target.value.trim() || null })} />
        <FormControlLabel control={<Switch checked={c.isActive} onChange={(e) => setC({ ...c, isActive: e.target.checked })} />} label={t('active')} />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

function SettlementDialog({ preview, onClose }: { preview: CourierSettlementPreviewDto; onClose: () => void }) {
  const t = useTranslations('food');
  const [notes, setNotes] = useState('');
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const settle = async () => {
    try {
      await settleCourier(preview.courierId, { notes: notes || null });
      setDone(true);
    } catch (e) {
      setError(apiMessage(e, t('nothingToSettle')));
    }
  };
  return (
    <ResponsiveDialog
      open
      title={t('settlementTitle', { name: preview.courierName })}
      onClose={onClose}
      actions={
        !done && (
          <Button variant="contained" disabled={preview.deliveries === 0} onClick={settle}>
            {t('settle')}
          </Button>
        )
      }
    >
      <Stack spacing={1} sx={{ minWidth: { sm: 420 } }}>
        {preview.deliveries === 0 ? (
          <Alert severity="info">{t('nothingToSettle')}</Alert>
        ) : (
          <>
            <Typography>{t('settlementDeliveries', { count: preview.deliveries })}</Typography>
            <Typography>
              {t('settlementCash')}: {formatMoney(preview.cashCollected)}
            </Typography>
            <Typography>
              {t('settlementFees')}: {formatMoney(preview.feesTotal)}
            </Typography>
            <Typography variant="h6">
              {preview.balance >= 0 ? t('settlementBalance') : t('settlementBalanceNegative')}: {formatMoney(Math.abs(preview.balance))}
            </Typography>
            {preview.orders.map((o) => (
              <Chip key={o.id} size="small" variant="outlined" label={`#${o.number} · ${t(`payment.${o.paymentMethod as 'OnlinePix'}`)} · ${formatMoney(o.total)}`} sx={{ alignSelf: 'start' }} />
            ))}
            {!done && <TextField label={t('settlementNotes')} value={notes} onChange={(e) => setNotes(e.target.value)} />}
          </>
        )}
        {done && <Alert severity="success">{t('settled')}</Alert>}
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

// ---------------------------------------------------------------- QR Code e material (F5-FE-07)

export function QrPanel() {
  const t = useTranslations('food');
  const { store } = useStore();
  const [qr, setQr] = useState<string | null>(null);
  const url = store ? menuUrl(store.primaryDomain) : null;
  useEffect(() => {
    if (url) void QRCode.toDataURL(url, { width: 480, margin: 1, errorCorrectionLevel: 'M' }).then(setQr);
  }, [url]);
  if (!store) return <LoadingSkeleton />;

  const print = () => {
    const w = window.open('', '_blank', 'width=640,height=900');
    if (!w || !qr) return;
    const esc = (v: string) => v.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!);
    const card = `<div class="card"><h2>${esc(store.name)}</h2><h1>${esc(t('qrFlyerTitle'))}</h1><img src="${qr}" alt=""/><p>${esc(t('qrCta'))}</p><small>${esc(url!)}</small></div>`;
    w.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>${esc(t('qrTitle'))}</title><style>
      body{font-family:sans-serif;margin:0;display:grid;grid-template-columns:1fr 1fr;gap:8mm;padding:8mm}
      .card{border:2px dashed #999;border-radius:8px;padding:6mm;text-align:center;break-inside:avoid}
      img{width:55mm;height:55mm} h1{font-size:18px;margin:4px 0} h2{font-size:14px;margin:0;color:#555}
    </style></head><body>${card.repeat(4)}<script>window.onload=()=>window.print()</script></body></html>`);
    w.document.close();
  };

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2} alignItems="center" textAlign="center">
          <Typography variant="h6">{t('qrTitle')}</Typography>
          <Typography color="text.secondary">{t('qrHint')}</Typography>
          {qr && <Box component="img" src={qr} alt={t('qrTitle')} sx={{ width: 240, height: 240 }} />}
          <TextField label={t('qrLink')} value={url ?? ''} fullWidth slotProps={{ input: { readOnly: true } }} />
          <Button variant="contained" startIcon={<PrintIcon />} onClick={print} disabled={!qr}>
            {t('qrPrint')}
          </Button>
        </Stack>
      </CardContent>
    </Card>
  );
}
