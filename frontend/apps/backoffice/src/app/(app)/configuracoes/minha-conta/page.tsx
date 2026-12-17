'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiError, changePassword, getGetMeContextQueryKey, okData, mawiFetch, setPin, useGetMeContext } from '@mawi/api-client';
import { PageContainer, PageHeader, StatusChip } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

interface MeContextWithMfa {
  mfaEnabled?: boolean;
}

interface MfaSetupResponse {
  data: { secret: string; otpAuthUri: string; issuer: string; accountName: string };
  status: number;
}

/** Minha conta: troca de senha, PIN de operador (RN-IAM-03) e verificação em duas etapas MFA TOTP (F1-BE-03). */
export default function MinhaContaPage() {
  const router = useRouter();
  const me = okData(useGetMeContext().data);
  const mfaEnabled = Boolean((me as MeContextWithMfa | undefined)?.mfaEnabled);

  return (
    <PageContainer maxWidth="sm">
      <PageHeader title="Minha conta" subtitle={me?.email ?? undefined} onBack={() => router.push('/configuracoes')} />
      <Stack spacing={2}>
        <PasswordCard />
        <PinCard hasPin={me?.hasPin ?? false} />
        <MfaCard mfaEnabled={mfaEnabled} />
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

function MfaCard({ mfaEnabled }: { mfaEnabled: boolean }) {
  const queryClient = useQueryClient();
  const [password, setPassword] = useState('');
  const [setup, setSetup] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [code, setCode] = useState('');
  const { message, run } = useAction();

  const refreshMe = () => queryClient.invalidateQueries({ queryKey: getGetMeContextQueryKey() });

  return (
    <Card>
      <CardContent>
        <Stack spacing={2}>
          <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
            <Typography variant="subtitle1">Verificação em duas etapas (MFA TOTP)</Typography>
            <StatusChip label={mfaEnabled ? 'Ativo' : 'Desativado'} tone={mfaEnabled ? 'success' : 'neutral'} />
          </Stack>
          <Typography variant="body2" color="text.secondary">
            Proteja sua conta com um aplicativo autenticador (Google Authenticator, Microsoft Authenticator ou 1Password). Obrigatório para membros da equipe da plataforma (Console).
          </Typography>

          {!mfaEnabled && !setup && (
            <>
              <TextField
                label="Senha atual para iniciar"
                type="password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                autoComplete="current-password"
              />
              {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
              <Button
                variant="outlined"
                disabled={!password}
                onClick={async () => {
                  await run(async () => {
                    const res = await mawiFetch<MfaSetupResponse>('/api/v1/me/mfa/setup', {
                      method: 'POST',
                      body: JSON.stringify({ currentPassword: password }),
                    });
                    setSetup(res.data);
                    setPassword('');
                  }, 'Chave gerada. Adicione no aplicativo autenticador e confirme com o código de 6 dígitos.');
                }}
              >
                Configurar aplicativo autenticador
              </Button>
            </>
          )}

          {!mfaEnabled && setup && (
            <>
              <Alert severity="info">
                Adicione a chave abaixo no seu aplicativo autenticador (TOTP, 6 dígitos, 30s):
                <Typography variant="body2" sx={{ fontFamily: 'monospace', fontWeight: 700, mt: 1, wordBreak: 'break-all' }}>
                  {setup.secret}
                </Typography>
              </Alert>
              <TextField
                label="Código de 6 dígitos do aplicativo"
                value={code}
                onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                slotProps={{ htmlInput: { inputMode: 'numeric', autoComplete: 'one-time-code' } }}
              />
              {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
              <Stack direction="row" spacing={1}>
                <Button variant="text" onClick={() => setSetup(null)}>
                  Cancelar
                </Button>
                <Button
                  variant="contained"
                  disabled={code.length !== 6}
                  onClick={async () => {
                    if (
                      await run(
                        () => mawiFetch('/api/v1/me/mfa/confirm', { method: 'POST', body: JSON.stringify({ code }) }),
                        'Verificação em duas etapas (MFA) ativada com sucesso.',
                      )
                    ) {
                      setSetup(null);
                      setCode('');
                      await refreshMe();
                    }
                  }}
                >
                  Confirmar e ativar MFA
                </Button>
              </Stack>
            </>
          )}

          {mfaEnabled && (
            <>
              <TextField
                label="Senha atual"
                type="password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                autoComplete="current-password"
              />
              <TextField
                label="Código MFA atual (6 dígitos)"
                value={code}
                onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                slotProps={{ htmlInput: { inputMode: 'numeric', autoComplete: 'one-time-code' } }}
              />
              {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
              <Button
                variant="outlined"
                color="error"
                disabled={!password || code.length !== 6}
                onClick={async () => {
                  if (
                    await run(
                      () =>
                        mawiFetch('/api/v1/me/mfa/disable', {
                          method: 'POST',
                          body: JSON.stringify({ currentPassword: password, code }),
                        }),
                      'Verificação em duas etapas desativada.',
                    )
                  ) {
                    setPassword('');
                    setCode('');
                    await refreshMe();
                  }
                }}
              >
                Desativar MFA
              </Button>
            </>
          )}
        </Stack>
      </CardContent>
    </Card>
  );
}
