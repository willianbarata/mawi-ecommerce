'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import KeyOutlinedIcon from '@mui/icons-material/KeyOutlined';
import LockOutlinedIcon from '@mui/icons-material/LockOutlined';
import { useState } from 'react';
import { setStoredConsoleToken } from '@/app/ConsoleProviders';

export function ConsoleAuthBanner({ onAuthenticated }: { onAuthenticated: () => void }) {
  const [token, setToken] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = token.trim();
    if (!trimmed) return;
    setSaving(true);
    setError(null);
    try {
      setStoredConsoleToken(trimmed);
      const res = await fetch('/api/auth/session', {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ token: trimmed }),
      });
      if (!res.ok) {
        const problem = (await res.json().catch(() => ({}))) as { title?: string };
        setError(problem.title ?? 'Não foi possível validar o token.');
        return;
      }
      setToken('');
      onAuthenticated();
    } finally {
      setSaving(false);
    }
  };

  return (
    <Card sx={{ mb: 3, border: 1, borderColor: 'divider' }}>
      <CardContent component="form" onSubmit={submit}>
        <Stack spacing={2}>
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <LockOutlinedIcon color="primary" />
            <Typography variant="subtitle1">Autenticação da equipe da plataforma (scope=platform + MFA)</Typography>
          </Stack>
          <Typography variant="body2" color="text.secondary">
            Os endpoints de gestão de tenants (`/api/v1/console/*`) exigem um token JWT emitido com escopo exclusivo da plataforma (`scope=platform`). O acesso de proprietário de loja (`*`) não concede acesso ao console.
          </Typography>
          {error && <Alert severity="error">{error}</Alert>}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <TextField
              label="Token JWT da plataforma (Bearer)"
              placeholder="Cole o token com claim scope=platform"
              value={token}
              onChange={(e) => setToken(e.target.value)}
              size="small"
              fullWidth
              type="password"
              slotProps={{ htmlInput: { 'aria-label': 'Token JWT da plataforma' } }}
            />
            <Button
              type="submit"
              variant="contained"
              startIcon={<KeyOutlinedIcon />}
              disabled={saving || !token.trim()}
              sx={{ whiteSpace: 'nowrap', minHeight: 40 }}
            >
              {saving ? 'Conectando…' : 'Conectar ao console'}
            </Button>
          </Stack>
        </Stack>
      </CardContent>
    </Card>
  );
}
