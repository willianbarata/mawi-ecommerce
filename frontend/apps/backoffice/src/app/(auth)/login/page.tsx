'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

// Tenant de demonstração criado pelo comando: dotnet run -- seed --tenant <este id> --profile pizzaria
const DEMO_TENANT = '0193a000-0000-7000-8000-000000000001';

/**
 * Login provisório de desenvolvimento. O login real (e-mail/celular + senha, MFA, PIN)
 * chega com o módulo Identity na F1 (docs/20 §20.2).
 */
export default function LoginPage() {
  const router = useRouter();
  const [tenantId, setTenantId] = useState(DEMO_TENANT);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const submit = async (event: React.FormEvent) => {
    event.preventDefault();
    setLoading(true);
    setError(null);
    const response = await fetch('/api/auth/dev-login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ tenantId }),
    });
    setLoading(false);
    if (response.ok) {
      router.replace('/inicio');
      router.refresh();
    } else {
      const body = (await response.json().catch(() => ({}))) as { title?: string };
      setError(body.title ?? 'Não foi possível entrar.');
    }
  };

  return (
    <Box sx={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', p: 2, bgcolor: 'background.default' }}>
      <Card sx={{ width: '100%', maxWidth: 420 }}>
        <CardContent component="form" onSubmit={submit}>
          <Stack spacing={2}>
            <Typography variant="h5" component="h1">
              Entrar
            </Typography>
            <Alert severity="info">
              Login de desenvolvimento: entra como proprietário do tenant informado. O login real chega na F1.
            </Alert>
            <TextField label="Tenant (UUID)" value={tenantId} onChange={(e) => setTenantId(e.target.value)} required autoComplete="off" />
            {error && <Alert severity="error">{error}</Alert>}
            <Button type="submit" variant="contained" size="large" disabled={loading}>
              {loading ? 'Entrando…' : 'Entrar'}
            </Button>
          </Stack>
        </CardContent>
      </Card>
    </Box>
  );
}
