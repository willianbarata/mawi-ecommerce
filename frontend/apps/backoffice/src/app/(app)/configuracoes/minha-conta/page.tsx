'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiError, changePassword, okData, setPin, useGetMeContext } from '@orbe/api-client';
import { PageContainer, PageHeader } from '@orbe/ui';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

/** Minha conta: troca de senha e PIN de operador (RN-IAM-03). */
export default function MinhaContaPage() {
  const router = useRouter();
  const me = okData(useGetMeContext().data);

  return (
    <PageContainer maxWidth="sm">
      <PageHeader title="Minha conta" subtitle={me?.email ?? undefined} onBack={() => router.push('/configuracoes')} />
      <Stack spacing={2}>
        <PasswordCard />
        <PinCard hasPin={me?.hasPin ?? false} />
      </Stack>
    </PageContainer>
  );
}

function useAction() {
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const run = async (fn: () => Promise<unknown>, success: string) => {
    setMessage(null);
    try {
      await fn();
      setMessage({ ok: true, text: success });
      return true;
    } catch (e) {
      setMessage({ ok: false, text: e instanceof ApiError ? e.message : 'Não foi possível salvar.' });
      return false;
    }
  };
  return { message, run };
}

function PasswordCard() {
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const { message, run } = useAction();

  return (
    <Card>
      <CardContent>
        <Stack spacing={2}>
          <Typography variant="subtitle1">Senha</Typography>
          <TextField label="Senha atual" type="password" value={current} onChange={(e) => setCurrent(e.target.value)} autoComplete="current-password" />
          <TextField label="Nova senha" type="password" value={next} onChange={(e) => setNext(e.target.value)} autoComplete="new-password" helperText="Mínimo de 8 caracteres, com letras e números." />
          {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
          <Button
            variant="contained"
            disabled={!current || next.length < 8}
            onClick={async () => {
              if (await run(() => changePassword({ currentPassword: current, newPassword: next }), 'Senha alterada.')) {
                setCurrent('');
                setNext('');
              }
            }}
          >
            Alterar senha
          </Button>
        </Stack>
      </CardContent>
    </Card>
  );
}

function PinCard({ hasPin }: { hasPin: boolean }) {
  const [password, setPassword] = useState('');
  const [pin, setPinValue] = useState('');
  const { message, run } = useAction();

  return (
    <Card>
      <CardContent>
        <Stack spacing={2}>
          <Typography variant="subtitle1">PIN de operador</Typography>
          <Typography variant="body2" color="text.secondary">
            Usado para trocar de operador no PDV e no app do garçom, e para autorizar descontos e cancelamentos. {hasPin ? 'Você já tem um PIN.' : 'Você ainda não tem PIN.'}
          </Typography>
          <TextField label="Senha atual" type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" />
          <TextField
            label="Novo PIN (4 a 6 dígitos)"
            value={pin}
            onChange={(e) => setPinValue(e.target.value.replace(/\D/g, '').slice(0, 6))}
            slotProps={{ htmlInput: { inputMode: 'numeric', autoComplete: 'off' } }}
            type="password"
          />
          {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
          <Button
            variant="contained"
            disabled={!password || pin.length < 4}
            onClick={async () => {
              if (await run(() => setPin({ currentPassword: password, pin }), 'PIN salvo.')) {
                setPassword('');
                setPinValue('');
              }
            }}
          >
            Salvar PIN
          </Button>
        </Stack>
      </CardContent>
    </Card>
  );
}
