'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import Link from '@mui/material/Link';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

interface PublicSession {
  userName: string;
  tenantId: string;
  tenants: { tenantId: string; name?: string | null }[];
}

/** Login com e-mail ou celular (docs/20 §20.2). Quem trabalha em mais de uma empresa escolhe em seguida. */
export default function LoginPage() {
  const router = useRouter();
  const [login, setLogin] = useState('');
  const [password, setPassword] = useState('');
  const [mfaCode, setMfaCode] = useState('');
  const [mfaRequired, setMfaRequired] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [session, setSession] = useState<PublicSession | null>(null);

  const submit = async (event: React.FormEvent) => {
    event.preventDefault();
    setLoading(true);
    setError(null);
    const response = await fetch('/api/auth/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ login, password, mfaCode: mfaCode.trim() || undefined }),
    });
    setLoading(false);
    if (!response.ok) {
      const problem = (await response.json().catch(() => ({}))) as { title?: string; code?: string };
      if (problem.code === 'identity.auth.mfa_required') {
        setMfaRequired(true);
      }
      setError(problem.title ?? 'Não foi possível entrar.');
      return;
    }

    const result = (await response.json()) as PublicSession;
    if (result.tenants.length > 1) {
      setSession(result);
    } else {
      router.replace('/inicio');
      router.refresh();
    }
  };

  const choose = async (tenantId: string) => {
    if (tenantId !== session?.tenantId) {
      await fetch('/api/auth/switch-tenant', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ tenantId }) });
    }

    router.replace('/inicio');
    router.refresh();
  };

  return (
    <Box sx={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', p: 2, bgcolor: 'background.default' }}>
      <Card sx={{ width: '100%', maxWidth: 420 }}>
        {session ? (
          <CardContent>
            <Typography variant="h5" component="h1" gutterBottom>
              Olá, {session.userName.split(' ')[0]}! Qual empresa?
            </Typography>
            <List>
              {session.tenants.map((t) => (
                <ListItemButton key={t.tenantId} onClick={() => choose(t.tenantId)} sx={{ borderRadius: 1 }}>
                  <ListItemText primary={t.name ?? 'Empresa'} />
                </ListItemButton>
              ))}
            </List>
          </CardContent>
        ) : (
          <CardContent component="form" onSubmit={submit} noValidate>
            <Stack spacing={2}>
              <Typography variant="h5" component="h1">
                Entrar
              </Typography>
              <TextField
                label="E-mail ou celular"
                value={login}
                onChange={(e) => setLogin(e.target.value)}
                required
                autoComplete="username"
                autoFocus
                slotProps={{ htmlInput: { inputMode: 'email' } }}
              />
              <TextField
                label="Senha"
                type={showPassword ? 'text' : 'password'}
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                required
                autoComplete="current-password"
                slotProps={{
                  input: {
                    endAdornment: (
                      <InputAdornment position="end">
                        <IconButton aria-label={showPassword ? 'Ocultar senha' : 'Mostrar senha'} onClick={() => setShowPassword((v) => !v)} edge="end">
                          {showPassword ? <VisibilityOff /> : <Visibility />}
                        </IconButton>
                      </InputAdornment>
                    ),
                  },
                }}
              />
              {mfaRequired && (
                <TextField
                  label="Código MFA (6 dígitos do autenticador)"
                  value={mfaCode}
                  onChange={(e) => setMfaCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                  required
                  autoFocus
                  slotProps={{ htmlInput: { inputMode: 'numeric', autoComplete: 'one-time-code' } }}
                />
              )}
              {error && <Alert severity="error">{error}</Alert>}
              <Button type="submit" variant="contained" size="large" disabled={loading || !login || !password || (mfaRequired && mfaCode.length !== 6)}>
                {loading ? 'Entrando…' : 'Entrar'}
              </Button>
              <Typography variant="body2" sx={{ textAlign: 'center' }}>
                Ainda não tem conta?{' '}
                <Link component={NextLink} href="/cadastro">
                  Criar conta grátis
                </Link>
              </Typography>
            </Stack>
          </CardContent>
        )}
      </Card>
    </Box>
  );
}
