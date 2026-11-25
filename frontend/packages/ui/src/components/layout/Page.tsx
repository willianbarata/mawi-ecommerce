'use client';

import Box from '@mui/material/Box';
import Container from '@mui/material/Container';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import IconButton from '@mui/material/IconButton';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import SwipeableDrawer from '@mui/material/SwipeableDrawer';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useTheme } from '@mui/material/styles';
import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import CloseIcon from '@mui/icons-material/Close';
import { ptBR } from '@orbe/i18n';
import type { ReactNode } from 'react';

export interface PageHeaderProps {
  title: string;
  subtitle?: string;
  /** Ação principal (botão primário no desktop; no celular use também um FAB). */
  actions?: ReactNode;
  onBack?: () => void;
}

export function PageHeader({ title, subtitle, actions, onBack }: PageHeaderProps) {
  return (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 2, minHeight: 48 }}>
      {onBack && (
        <IconButton aria-label={ptBR.common.back} onClick={onBack} edge="start">
          <ArrowBackIcon />
        </IconButton>
      )}
      <Box sx={{ flexGrow: 1, minWidth: 0 }}>
        <Typography variant="h5" component="h1" noWrap>
          {title}
        </Typography>
        {subtitle && (
          <Typography variant="body2" color="text.secondary" noWrap>
            {subtitle}
          </Typography>
        )}
      </Box>
      {actions && <Stack direction="row" spacing={1}>{actions}</Stack>}
    </Stack>
  );
}

export function PageContainer({ children, maxWidth = 'lg' }: { children: ReactNode; maxWidth?: 'sm' | 'md' | 'lg' | 'xl' | false }) {
  return (
    <Container maxWidth={maxWidth} sx={{ py: { xs: 2, md: 3 }, px: { xs: 2, md: 3 } }}>
      {children}
    </Container>
  );
}

/** Barra de ações fixa no rodapé (formulários no celular): botão primário sempre visível. */
export function StickyActionBar({ children }: { children: ReactNode }) {
  return (
    <Paper
      square
      sx={{
        position: 'sticky',
        bottom: 0,
        mt: 3,
        mx: { xs: -2, md: 0 },
        px: 2,
        py: 1.5,
        pb: 'calc(12px + env(safe-area-inset-bottom))',
        borderTop: 1,
        borderColor: 'divider',
        zIndex: 1,
      }}
    >
      <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end', '& > *': { flex: { xs: 1, sm: 'none' } } }}>
        {children}
      </Stack>
    </Paper>
  );
}

export interface ResponsiveDialogProps {
  open: boolean;
  title: string;
  onClose: () => void;
  actions?: ReactNode;
  children: ReactNode;
}

/** Dialog no desktop; tela cheia no celular (docs/50 §3.4). */
export function ResponsiveDialog({ open, title, onClose, actions, children }: ResponsiveDialogProps) {
  const theme = useTheme();
  const fullScreen = useMediaQuery(theme.breakpoints.down('sm'));
  return (
    <Dialog open={open} onClose={onClose} fullScreen={fullScreen} aria-labelledby="responsive-dialog-title">
      <DialogTitle id="responsive-dialog-title" sx={{ pr: 7 }}>
        {title}
        <IconButton aria-label={ptBR.common.close} onClick={onClose} sx={{ position: 'absolute', right: 8, top: 8 }}>
          <CloseIcon />
        </IconButton>
      </DialogTitle>
      <DialogContent dividers>{children}</DialogContent>
      {actions && <DialogActions sx={{ px: 3, py: 2 }}>{actions}</DialogActions>}
    </Dialog>
  );
}

/** Painel que sobe do rodapé (filtros e produto do cardápio no celular). */
export function BottomSheet({ open, onClose, title, children }: { open: boolean; onClose: () => void; title?: string; children: ReactNode }) {
  return (
    <SwipeableDrawer
      anchor="bottom"
      open={open}
      onClose={onClose}
      onOpen={() => undefined}
      disableSwipeToOpen
      slotProps={{ paper: { sx: { borderTopLeftRadius: 16, borderTopRightRadius: 16, maxHeight: '90dvh' } } }}
    >
      <Box sx={{ width: 40, height: 4, bgcolor: 'divider', borderRadius: 2, mx: 'auto', mt: 1 }} />
      {title && (
        <Typography variant="h6" sx={{ px: 2, pt: 2 }}>
          {title}
        </Typography>
      )}
      <Box sx={{ p: 2, pb: 'calc(16px + env(safe-area-inset-bottom))', overflowY: 'auto' }}>{children}</Box>
    </SwipeableDrawer>
  );
}
