'use client';

import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import InputAdornment from '@mui/material/InputAdornment';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { alpha, useTheme } from '@mui/material/styles';
import SearchIcon from '@mui/icons-material/Search';
import TrendingDownIcon from '@mui/icons-material/TrendingDown';
import TrendingUpIcon from '@mui/icons-material/TrendingUp';
import { DataGrid, type GridColDef, type GridPaginationModel, type GridValidRowModel } from '@mui/x-data-grid';
import { ptBR } from '@mawi/i18n';
import { useEffect, useState, type ReactNode } from 'react';
import type { StatusTone } from '../../theme/createMawiTheme';
import { EmptyState, ErrorState, LoadingSkeleton } from '../feedback/States';

/** Chip de status com cores fixas por tom (docs/50 §3.1). */
export function StatusChip({ label, tone = 'neutral' }: { label: string; tone?: StatusTone }) {
  const theme = useTheme();
  const color = theme.mawi.status[tone];
  return <Chip size="small" label={label} sx={{ bgcolor: alpha(color, 0.14), color, border: 1, borderColor: alpha(color, 0.3) }} />;
}

export interface StatCardProps {
  label: string;
  value: string;
  /** Variação percentual em relação ao período anterior. */
  delta?: number;
  hint?: string;
  icon?: ReactNode;
}

export function StatCard({ label, value, delta, hint, icon }: StatCardProps) {
  const up = (delta ?? 0) >= 0;
  return (
    <Card>
      <CardContent>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', color: 'text.secondary' }}>
          {icon}
          <Typography variant="body2">{label}</Typography>
        </Stack>
        <Typography variant="h4" sx={{ mt: 1 }}>
          {value}
        </Typography>
        {(delta !== undefined || hint) && (
          <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center', mt: 0.5 }}>
            {delta !== undefined && (
              <>
                {up ? <TrendingUpIcon fontSize="small" color="success" /> : <TrendingDownIcon fontSize="small" color="error" />}
                <Typography variant="body2" color={up ? 'success.main' : 'error.main'}>
                  {`${up ? '+' : ''}${delta.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}%`}
                </Typography>
              </>
            )}
            {hint && (
              <Typography variant="body2" color="text.secondary">
                {hint}
              </Typography>
            )}
          </Stack>
        )}
      </CardContent>
    </Card>
  );
}

/** Campo de busca com debounce (300 ms) — também recebe leitura de código de barras (modo teclado). */
export function SearchField({ value, onChange, placeholder = ptBR.common.search, debounceMs = 300, autoFocus }: {
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  debounceMs?: number;
  autoFocus?: boolean;
}) {
  const [text, setText] = useState(value);
  useEffect(() => setText(value), [value]);
  useEffect(() => {
    if (text === value) return;
    const id = setTimeout(() => onChange(text), debounceMs);
    return () => clearTimeout(id);
  }, [text, value, onChange, debounceMs]);

  return (
    <TextField
      value={text}
      onChange={(e) => setText(e.target.value)}
      placeholder={placeholder}
      type="search"
      autoFocus={autoFocus}
      slotProps={{
        input: { startAdornment: <InputAdornment position="start"><SearchIcon /></InputAdornment> },
        htmlInput: { 'aria-label': placeholder, enterKeyHint: 'search' },
      }}
    />
  );
}

export interface ResponsiveColumn<T extends GridValidRowModel> extends Omit<GridColDef<T>, 'renderCell'> {
  /** Renderização usada na tabela e no card. */
  render?: (row: T) => ReactNode;
  /** Papel no card do celular: título, subtítulo, valor (à direita) ou meta (linha de chips). */
  mobile?: 'title' | 'subtitle' | 'trailing' | 'meta' | 'hidden';
}

export interface ResponsiveListProps<T extends GridValidRowModel> {
  rows: T[];
  columns: ResponsiveColumn<T>[];
  getRowId: (row: T) => string;
  loading?: boolean;
  error?: boolean;
  onRetry?: () => void;
  onRowClick?: (row: T) => void;
  empty?: ReactNode;
  /** Paginação no servidor. */
  rowCount?: number;
  pagination?: GridPaginationModel;
  onPaginationChange?: (model: GridPaginationModel) => void;
}

/**
 * Uma definição de colunas, duas apresentações (docs/50 §3.3):
 * DataGrid no desktop (md+), cards tocáveis no celular.
 */
export function ResponsiveList<T extends GridValidRowModel>(props: ResponsiveListProps<T>) {
  const { rows, columns, getRowId, loading, error, onRetry, onRowClick, empty, rowCount, pagination, onPaginationChange } = props;
  const theme = useTheme();
  const isDesktop = useMediaQuery(theme.breakpoints.up('md'), { noSsr: true });

  if (error) return <ErrorState onRetry={onRetry} />;
  if (!isDesktop && loading) return <LoadingSkeleton variant="cards" />;
  if (!loading && rows.length === 0) return <>{empty ?? <EmptyState />}</>;

  if (isDesktop) {
    const gridColumns: GridColDef<T>[] = columns.map(({ render, mobile: _mobile, ...col }) => ({
        flex: 1,
        ...col,
        ...(render ? { renderCell: (params: { row: T }) => render(params.row) } : {}),
      }));

    return (
      <DataGrid
        rows={rows}
        columns={gridColumns}
        getRowId={getRowId}
        loading={loading}
        disableRowSelectionOnClick
        onRowClick={onRowClick ? (p) => onRowClick(p.row as T) : undefined}
        paginationMode={rowCount !== undefined ? 'server' : 'client'}
        rowCount={rowCount}
        paginationModel={pagination}
        onPaginationModelChange={onPaginationChange}
        pageSizeOptions={[25, 50, 100]}
        autoHeight
        sx={{ bgcolor: 'background.paper', '& .MuiDataGrid-row': { cursor: onRowClick ? 'pointer' : 'default' } }}
      />
    );
  }

  const cell = (row: T, col: ResponsiveColumn<T>): ReactNode =>
    col.render ? col.render(row) : String((row as Record<string, unknown>)[col.field] ?? '');
  const byRole = (role: ResponsiveColumn<T>['mobile']) => columns.filter((c) => c.mobile === role);
  const titleCol = byRole('title')[0] ?? columns[0];

  return (
    <Stack spacing={1} component="ul" sx={{ listStyle: 'none', p: 0, m: 0 }}>
      {rows.map((row) => {
        const content = (
          <CardContent sx={{ display: 'flex', gap: 1.5, alignItems: 'flex-start' }}>
            <Stack sx={{ flexGrow: 1, minWidth: 0 }} spacing={0.25}>
              {titleCol && <Typography variant="subtitle1" component="div" noWrap>{cell(row, titleCol)}</Typography>}
              {byRole('subtitle').map((c) => (
                <Typography key={c.field} variant="body2" color="text.secondary" component="div" noWrap>
                  {cell(row, c)}
                </Typography>
              ))}
              {byRole('meta').length > 0 && (
                <Stack direction="row" spacing={0.5} sx={{ pt: 0.5, flexWrap: 'wrap' }}>
                  {byRole('meta').map((c) => <span key={c.field}>{cell(row, c)}</span>)}
                </Stack>
              )}
            </Stack>
            {byRole('trailing').map((c) => (
              <Typography key={c.field} variant="subtitle1" component="div" sx={{ whiteSpace: 'nowrap' }}>
                {cell(row, c)}
              </Typography>
            ))}
          </CardContent>
        );
        return (
          <li key={getRowId(row)}>
            <Card>{onRowClick ? <CardActionArea onClick={() => onRowClick(row)}>{content}</CardActionArea> : content}</Card>
          </li>
        );
      })}
    </Stack>
  );
}
