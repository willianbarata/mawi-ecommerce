'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Collapse from '@mui/material/Collapse';
import Skeleton from '@mui/material/Skeleton';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import CloudOffIcon from '@mui/icons-material/CloudOff';
import ErrorOutlineIcon from '@mui/icons-material/ErrorOutline';
import InboxOutlinedIcon from '@mui/icons-material/InboxOutlined';
import LockOutlinedIcon from '@mui/icons-material/LockOutlined';
import ExtensionOutlinedIcon from '@mui/icons-material/ExtensionOutlined';
import { ptBR } from '@orbe/i18n';
import { useEffect, useState, useSyncExternalStore, type ReactNode } from 'react';

interface StateProps {
  icon: ReactNode;
  title: string;
  description?: string;
  action?: ReactNode;
}

function StateLayout({ icon, title, description, action }: StateProps) {
  return (
    <Stack role="status" spacing={1.5} sx={{ alignItems: 'center', textAlign: 'center', py: 6, px: 2, color: 'text.secondary' }}>
      <Box sx={{ fontSize: 48, display: 'flex', '& svg': { fontSize: 'inherit' } }}>{icon}</Box>
      <Typography variant="h6" color="text.primary">
        {title}
      </Typography>
      {description && <Typography variant="body2" sx={{ maxWidth: 420 }}>{description}</Typography>}
      {action && <Box sx={{ pt: 1 }}>{action}</Box>}
    </Stack>
  );
}

/** Estado vazio com ação ("Cadastre seu primeiro produto"). */
export function EmptyState({ title = ptBR.states.emptyTitle, description, action }: Partial<Omit<StateProps, 'icon'>>) {
  return <StateLayout icon={<InboxOutlinedIcon />} title={title} description={description} action={action} />;
}

export function ErrorState({ title = ptBR.states.errorTitle, description = ptBR.states.errorDescription, onRetry }: { title?: string; description?: string; onRetry?: () => void }) {
  return (
    <StateLayout
      icon={<ErrorOutlineIcon color="error" />}
      title={title}
      description={description}
      action={onRetry && <Button variant="outlined" onClick={onRetry}>{ptBR.common.tryAgain}</Button>}
    />
  );
}

export function ForbiddenState() {
  return <StateLayout icon={<LockOutlinedIcon />} title={ptBR.states.forbiddenTitle} description={ptBR.states.forbiddenDescription} />;
}

export function ModuleNotEnabledState({ action }: { action?: ReactNode }) {
  return <StateLayout icon={<ExtensionOutlinedIcon />} title={ptBR.states.moduleTitle} description={ptBR.states.moduleDescription} action={action} />;
}

/** Skeleton de lista (nunca spinner de tela cheia — docs/50 §4). */
export function LoadingSkeleton({ rows = 5, variant = 'list' }: { rows?: number; variant?: 'list' | 'cards' }) {
  return (
    <Stack spacing={1.5} aria-busy="true" aria-label={ptBR.common.loading}>
      {Array.from({ length: rows }, (_, i) =>
        variant === 'cards' ? (
          <Card key={i}>
            <CardContent>
              <Skeleton width="60%" />
              <Skeleton width="40%" />
            </CardContent>
          </Card>
        ) : (
          <Skeleton key={i} variant="rounded" height={48} />
        ),
      )}
    </Stack>
  );
}

const subscribeOnline = (callback: () => void) => {
  window.addEventListener('online', callback);
  window.addEventListener('offline', callback);
  return () => {
    window.removeEventListener('online', callback);
    window.removeEventListener('offline', callback);
  };
};

/** true quando o navegador está online. */
export function useOnlineStatus(): boolean {
  return useSyncExternalStore(subscribeOnline, () => navigator.onLine, () => true);
}

/** Aviso de sem conexão, com contador opcional de itens aguardando sincronização. */
export function OfflineBanner({ pendingCount = 0 }: { pendingCount?: number }) {
  const online = useOnlineStatus();
  const [showSynced, setShowSynced] = useState(false);

  useEffect(() => {
    if (online && pendingCount > 0) setShowSynced(true);
  }, [online, pendingCount]);

  return (
    <Collapse in={!online || showSynced}>
      <Alert
        severity={online ? 'info' : 'warning'}
        icon={online ? undefined : <CloudOffIcon />}
        square
        onClose={online ? () => setShowSynced(false) : undefined}
      >
        {online ? ptBR.states.syncing : ptBR.states.offline}
        {pendingCount > 0 && ` (${pendingCount})`}
      </Alert>
    </Collapse>
  );
}
