'use client';

import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import CircularProgress from '@mui/material/CircularProgress';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  ApiError,
  getPosDeviceTerminal,
  getPosSession,
  getPosSuggestedOpening,
  okData,
  openPosSession,
  pairPosDevice,
  type CashSessionDto,
  type TerminalDto,
} from '@orbe/api-client';
import { MoneyField } from '@orbe/ui';
import { useCallback, useEffect, useState, type FormEvent, type ReactNode } from 'react';
import { t } from '@/lib/i18n';
import { isNetworkError, storedTerminal, storeTerminal } from '@/lib/pos';
import { SaleScreen } from './SaleScreen';

type Stage =
  | { name: 'loading' }
  | { name: 'login' }
  | { name: 'pair' }
  | { name: 'open'; terminal: TerminalDto }
  | { name: 'sale'; terminal: TerminalDto; session: CashSessionDto | null };

const OFFLINE_SNAPSHOT = 'orbe.pos.snapshot';

/** Fluxo do caixa (docs/33 §6): login do operador → pareamento → abertura → venda. */
export function PosApp() {
  const [stage, setStage] = useState<Stage>({ name: 'loading' });

  const boot = useCallback(async () => {
    setStage({ name: 'loading' });
    let status: { paired: boolean; loggedIn: boolean };
    try {
      status = (await (await fetch('/api/device', { cache: 'no-store' })).json()) as { paired: boolean; loggedIn: boolean };
    } catch {
      status = { paired: true, loggedIn: true };
    }
    if (!status.loggedIn) return setStage({ name: 'login' });
    const terminalId = storedTerminal();
    if (!status.paired || !terminalId) return setStage({ name: 'pair' });

    try {
      const terminal = okData(await getPosDeviceTerminal(terminalId));
      if (!terminal) return setStage({ name: 'pair' });
      const session = await getPosSession(terminalId).then(okData).catch((e: unknown) => {
        if (e instanceof ApiError && e.status === 404) return null;
        throw e;
      });
      window.localStorage.setItem(OFFLINE_SNAPSHOT, JSON.stringify({ terminal, session }));
      setStage(session ? { name: 'sale', terminal, session } : { name: 'open', terminal });
    } catch (e) {
      if (isNetworkError(e)) {
        // Sem internet: segue com o último caixa conhecido (as vendas vão para a fila do aparelho).
        const snap = window.localStorage.getItem(OFFLINE_SNAPSHOT);
        if (snap) {
          const { terminal, session } = JSON.parse(snap) as { terminal: TerminalDto; session: CashSessionDto | null };
          return setStage({ name: 'sale', terminal, session });
        }
      }
      if (e instanceof ApiError && e.status === 401) return setStage({ name: 'login' });
      setStage({ name: 'pair' });
    }
  }, []);

  useEffect(() => {
    void boot();
  }, [boot]);

  const logout = async () => {
    await fetch('/api/auth/logout', { method: 'POST' });
    setStage({ name: 'login' });
  };

  const unpair = async () => {
    await fetch('/api/device', { method: 'DELETE' });
    storeTerminal(null);
    window.localStorage.removeItem(OFFLINE_SNAPSHOT);
    setStage({ name: 'pair' });
  };

  switch (stage.name) {
    case 'loading':
      return (
        <Box sx={{ display: 'grid', placeItems: 'center', minHeight: '100dvh' }}>
          <CircularProgress />
        </Box>
      );
    case 'login':
      return <LoginView onDone={boot} />;
    case 'pair':
      return <PairView onDone={boot} onLogout={logout} />;
    case 'open':
      return <OpenSessionView terminal={stage.terminal} onDone={(session) => setStage({ name: 'sale', terminal: stage.terminal, session })} onLogout={logout} />;
    case 'sale':
      return (
        <SaleScreen
          terminal={stage.terminal}
          session={stage.session}
          onSessionChange={(session) => (session ? setStage({ ...stage, session }) : setStage({ name: 'open', terminal: stage.terminal }))}
          onLogout={logout}
          onUnpair={unpair}
        />
      );
  }
}

function CenterCard({ title, subtitle, children }: { title: string; subtitle?: string; children: ReactNode }) {
  return (
    <Box sx={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', p: 2, bgcolor: 'background.default' }}>
      <Card variant="outlined" sx={{ width: '100%', maxWidth: 420 }}>
        <CardContent sx={{ p: { xs: 3, sm: 4 } }}>
          <Stack spacing={2.5}>
            <Stack direction="row" spacing={1} alignItems="center">
              <PointOfSaleIcon color="primary" />
              <Typography variant="overline" color="text.secondary">
                {t('pos.appName')}
              </Typography>
            </Stack>
            <Box>
              <Typography variant="h5" component="h1" fontWeight={700}>
                {title}
              </Typography>
              {subtitle && (
                <Typography color="text.secondary" sx={{ mt: 0.5 }}>
                  {subtitle}
                </Typography>
              )}
            </Box>
            {children}
          </Stack>
        </CardContent>
      </Card>
    </Box>
  );
}

function LoginView({ onDone }: { onDone: () => void }) {
  const [login, setLogin] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState(false);
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(false);
    const res = await fetch('/api/auth/login', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ login, password }) }).catch(() => null);
    setBusy(false);
    if (!res?.ok) return setError(true);
    onDone();
  };

  return (
    <CenterCard title={t('pos.loginTitle')} subtitle={t('pos.loginSubtitle')}>
      <Stack component="form" spacing={2} onSubmit={submit}>
        {error && <Alert severity="error">{t('pos.loginError')}</Alert>}
        <TextField label={t('pos.login')} value={login} onChange={(e) => setLogin(e.target.value)} autoFocus autoComplete="username" required />
        <TextField label={t('pos.password')} type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" required />
        <Button type="submit" variant="contained" size="large" disabled={busy}>
          {t('pos.enter')}
        </Button>
      </Stack>
    </CenterCard>
  );
}

function PairView({ onDone, onLogout }: { onDone: () => void; onLogout: () => void }) {
  const [code, setCode] = useState('');
  const [name, setName] = useState(t('pos.deviceNameDefault'));
  const [error, setError] = useState(false);
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(false);
    try {
      const paired = okData(await pairPosDevice({ code: code.trim(), deviceName: name }));
      if (!paired) throw new Error('pair');
      await fetch('/api/device', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ deviceKey: paired.deviceKey }) });
      storeTerminal(paired.terminal.id);
      onDone();
    } catch {
      setError(true);
    } finally {
      setBusy(false);
    }
  };

  return (
    <CenterCard title={t('pos.pairTitle')} subtitle={t('pos.pairSubtitle')}>
      <Stack component="form" spacing={2} onSubmit={submit}>
        {error && <Alert severity="error">{t('pos.pairError')}</Alert>}
        <TextField
          label={t('pos.pairCode')}
          value={code}
          onChange={(e) => setCode(e.target.value.toUpperCase())}
          autoFocus
          required
          slotProps={{ htmlInput: { autoComplete: 'off', style: { letterSpacing: 4, fontSize: 24, textAlign: 'center' } } }}
        />
        <TextField label={t('pos.deviceName')} value={name} onChange={(e) => setName(e.target.value)} />
        <Button type="submit" variant="contained" size="large" disabled={busy || code.trim().length < 4}>
          {t('pos.pair')}
        </Button>
        <Button onClick={onLogout}>{t('pos.switchOperator')}</Button>
      </Stack>
    </CenterCard>
  );
}

function OpenSessionView({ terminal, onDone, onLogout }: { terminal: TerminalDto; onDone: (s: CashSessionDto) => void; onLogout: () => void }) {
  const [amount, setAmount] = useState<number | null>(null);
  const [operator, setOperator] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    // Abertura sugerida = fechamento anterior (docs/33 §3).
    getPosSuggestedOpening(terminal.id)
      .then((r) => setAmount((a) => a ?? okData(r) ?? 0))
      .catch(() => setAmount((a) => a ?? 0));
  }, [terminal.id]);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const session = okData(await openPosSession(terminal.id, { openingAmount: amount ?? 0, operatorName: operator || null }));
      if (session) onDone(session);
    } catch (err) {
      setError(err instanceof ApiError ? (err.problem.detail ?? err.problem.title ?? t('pos.error')) : t('pos.error'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <CenterCard title={`${t('pos.openTitle')} · ${terminal.name}`} subtitle={t('pos.openSubtitle')}>
      <Stack component="form" spacing={2} onSubmit={submit}>
        {error && <Alert severity="error">{error}</Alert>}
        <MoneyField label={t('pos.openingAmount')} value={amount} onChange={setAmount} autoFocus />
        <TextField label={t('pos.operatorName')} value={operator} onChange={(e) => setOperator(e.target.value)} />
        <Button type="submit" variant="contained" size="large" disabled={busy || amount === null}>
          {t('pos.openCash')}
        </Button>
        <Button onClick={onLogout}>{t('pos.switchOperator')}</Button>
      </Stack>
    </CenterCard>
  );
}
