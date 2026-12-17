'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import MenuIcon from '@mui/icons-material/Menu';
import PauseCircleOutlineIcon from '@mui/icons-material/PauseCircleOutline';
import PercentIcon from '@mui/icons-material/Percent';
import RemoveIcon from '@mui/icons-material/Remove';
import Alert from '@mui/material/Alert';
import AppBar from '@mui/material/AppBar';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Toolbar from '@mui/material/Toolbar';
import Typography from '@mui/material/Typography';
import { createPosSale, okData, posPrintTest, previewPosSale, type CashSessionDto, type PosSaleCommand, type PosSaleResultDto, type TerminalDto } from '@mawi/api-client';
import { BarcodeScanButton, ResponsiveDialog, SupervisorAuthDialog, useOnlineStatus } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { addLine, localTotals, looksLikeCode, parseScan, setQuantity, type CartLine, type Discount, type PaymentEntry } from '@/lib/cart';
import { t } from '@/lib/i18n';
import { authorizeSupervisor, errorCode, errorMessage, findByCode, isNetworkError, searchByName, sendQueuedSale, sortVariants, syncCatalog, type LocalItem } from '@/lib/pos';
import { getPosDatabase } from '@/offline/db';
import { enqueueSale, flushQueue } from '@/offline/syncQueue';
import { uuidv7 } from '@/offline/uuidv7';
import { CloseSessionDialog, MovementDialog, SalesDialog } from './CashDialogs';
import { DiscountDialog, PaymentDialog } from './PaymentDialog';

interface HeldSale {
  id: string;
  lines: CartLine[];
  discount?: Discount;
  at: string;
}

const HELD_KEY = 'mawi.pos.held';
const SYNC_MS = 10_000;

type Done = { result: PosSaleResultDto | null; change: number };

interface Props {
  terminal: TerminalDto;
  session: CashSessionDto | null;
  onSessionChange: (s: CashSessionDto | null) => void;
  onLogout: () => void;
  onUnpair: () => void;
}

/** Tela de venda (docs/33 §6.3): desktop com busca e itens à esquerda e totais à direita; celular com barra fixa "Pagar". */
export function SaleScreen({ terminal, session, onSessionChange, onLogout, onUnpair }: Props) {
  const db = useMemo(() => getPosDatabase(), []);
  const online = useOnlineStatus();
  const searchRef = useRef<HTMLInputElement>(null);

  const [lines, setLines] = useState<CartLine[]>([]);
  const [discount, setDiscount] = useState<Discount | undefined>();
  const [clientId, setClientId] = useState(() => uuidv7());
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<LocalItem[]>([]);
  const [variantsOf, setVariantsOf] = useState<{ item: LocalItem; quantity: number } | null>(null);
  const [server, setServer] = useState<{ subtotal: number; discount: number; total: number } | null>(null);
  const [message, setMessage] = useState<{ text: string; tone: 'error' | 'success' | 'info' } | null>(null);
  const [dialog, setDialog] = useState<'pay' | 'discount' | 'withdrawal' | 'supply' | 'sales' | 'close' | 'held' | null>(null);
  const [supervisorFor, setSupervisorFor] = useState<{ reason: string; resolve: (token: string | null) => void } | null>(null);
  const [done, setDone] = useState<Done | null>(null);
  const [pending, setPending] = useState(0);
  const [held, setHeld] = useState<HeldSale[]>([]);
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);

  const local = localTotals(lines, discount);
  const totals = online && server ? server : local;
  const usingLocal = !online || !server;

  // Catálogo no aparelho + fila de vendas offline (F7-FE-07).
  useEffect(() => {
    void syncCatalog(db).catch(() => undefined);
    setHeld(JSON.parse(window.localStorage.getItem(HELD_KEY) ?? '[]') as HeldSale[]);
  }, [db]);

  const flush = useCallback(async () => {
    const { remaining } = await flushQueue(db, sendQueuedSale).catch(() => ({ sent: 0, remaining: pending }));
    setPending(remaining);
  }, [db, pending]);

  useEffect(() => {
    void db.pendingSales.count().then(setPending);
    const timer = setInterval(() => {
      if (navigator.onLine) void flush();
    }, SYNC_MS);
    return () => clearInterval(timer);
  }, [db, flush]);

  useEffect(() => {
    if (online) void flush();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [online]);

  // Total da tela pelo servidor (preço do canal PDV e promoções); o aparelho só calcula sem internet.
  useEffect(() => {
    if (!online || lines.length === 0) return setServer(null);
    const timer = setTimeout(() => {
      previewPosSale({ lines: lines.map((l) => ({ itemId: l.itemId, variantId: l.variantId, quantity: l.quantity })), discountAmount: discount?.amount ?? null, discountPercent: discount?.percent ?? null })
        .then((r) => setServer(okData(r) ?? null))
        .catch(() => setServer(null));
    }, 200);
    return () => clearTimeout(timer);
  }, [lines, discount, online]);

  const focusSearch = () => setTimeout(() => searchRef.current?.focus(), 0);

  const add = (item: LocalItem, quantity: number, variantId: string | null = null, price?: number) => {
    const variant = item.variants?.find((v) => v.id === variantId);
    setLines((ls) =>
      addLine(ls, {
        itemId: item.id,
        variantId,
        name: variant && !item.name.endsWith(variant.label) ? `${item.name} ${variant.label}` : item.name,
        unit: item.unit,
        price: price ?? variant?.price ?? item.price,
        quantity,
        fractional: item.fractional ?? false,
      }),
    );
    setQuery('');
    setResults([]);
    focusSearch();
  };

  const scan = async (raw: string) => {
    const { quantity, code } = parseScan(raw);
    if (!code) return;
    if (!looksLikeCode(code)) {
      const found = await searchByName(db, code);
      setResults(found);
      if (found.length === 0) setMessage({ text: t('pos.notFound', { code }), tone: 'error' });
      return;
    }
    try {
      const found = await findByCode(db, terminal.id, code);
      if (!found) return setMessage({ text: t('pos.notFound', { code }), tone: 'error' });
      if (!found.variantId && (found.item.variants?.length ?? 0) > 0) return setVariantsOf({ item: found.item, quantity });
      add(found.item, found.quantity !== 1 ? found.quantity : quantity, found.variantId, found.price);
    } catch (e) {
      setMessage({ text: errorMessage(e, t('pos.error')), tone: 'error' });
    }
  };

  const onSearchKey = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Enter') {
      e.preventDefault();
      if (results.length > 0 && !looksLikeCode(parseScan(query).code)) return add(results[0]!, parseScan(query).quantity);
      void scan(query);
    }
  };

  const askSupervisor = (reason: string) => new Promise<string | null>((resolve) => setSupervisorFor({ reason, resolve }));

  const newSale = () => {
    setLines([]);
    setDiscount(undefined);
    setServer(null);
    setDone(null);
    setDialog(null);
    setClientId(uuidv7());
    focusSearch();
  };

  /** Finaliza: online grava direto; sem internet vai para a fila (mesmo clientId → nunca duplica). */
  const finish = async (payments: PaymentEntry[], document: string | null, change: number) => {
    const payload: PosSaleCommand = {
      clientId,
      terminalId: terminal.id,
      lines: lines.map((l) => ({ itemId: l.itemId, variantId: l.variantId, quantity: l.quantity })),
      payments: payments.map((p) => ({ method: p.method, amount: p.amount, received: p.received ?? null, reference: p.reference ?? null })),
      customerId: null,
      customerName: null,
      customerDocument: document,
      discountAmount: discount?.amount ?? null,
      discountPercent: discount?.percent ?? null,
      discountReason: discount?.reason ?? null,
      supervisorToken: null,
      soldAt: new Date().toISOString(),
      offline: false,
    };

    const send = async (body: PosSaleCommand): Promise<boolean> => {
      try {
        const result = okData(await createPosSale(body));
        setDialog(null);
        setDone({ result: result ?? null, change: result?.change ?? change });
        return true;
      } catch (e) {
        if (errorCode(e) === 'pos.supervisor_required') {
          const token = await askSupervisor(t('pos.supervisorRequired'));
          return token ? send({ ...body, supervisorToken: token }) : false;
        }
        if (isNetworkError(e)) {
          await enqueueSale(db, { ...body, offline: true });
          setPending((p) => p + 1);
          setDialog(null);
          setDone({ result: null, change });
          return true;
        }
        setMessage({ text: errorMessage(e, t('pos.error')), tone: 'error' });
        return false;
      }
    };
    return send(payload);
  };

  const hold = () => {
    if (lines.length === 0) return;
    const next = [...held, { id: clientId, lines, discount, at: new Date().toISOString() }];
    setHeld(next);
    window.localStorage.setItem(HELD_KEY, JSON.stringify(next));
    newSale();
  };

  const resume = (h: HeldSale) => {
    const next = held.filter((x) => x.id !== h.id);
    setHeld(next);
    window.localStorage.setItem(HELD_KEY, JSON.stringify(next));
    setLines(h.lines);
    setDiscount(h.discount);
    setClientId(h.id);
    setDialog(null);
    focusSearch();
  };

  // Atalhos (docs/33 §3): F4 desconto, F6 pagamento, F8 espera, Esc limpa a busca.
  useEffect(() => {
    const onKey = (e: globalThis.KeyboardEvent) => {
      if (done && e.key === 'Enter') {
        e.preventDefault();
        return newSale();
      }
      if (dialog || supervisorFor || done) return;
      if (e.key === 'F4' && lines.length > 0) {
        e.preventDefault();
        setDialog('discount');
      } else if (e.key === 'F6' && lines.length > 0) {
        e.preventDefault();
        setDialog('pay');
      } else if (e.key === 'F8') {
        e.preventDefault();
        hold();
      } else if (e.key === 'Escape') {
        setQuery('');
        setResults([]);
        focusSearch();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  });

  const noSession = !session;

  return (
    <Box sx={{ minHeight: '100dvh', display: 'flex', flexDirection: 'column', bgcolor: 'background.default' }}>
      <AppBar position="sticky" color="default" elevation={0} sx={{ borderBottom: 1, borderColor: 'divider' }}>
        <Toolbar sx={{ gap: 1 }}>
          <Typography fontWeight={700} noWrap sx={{ flex: 1 }}>
            {terminal.name}
            {session && (
              <Typography component="span" color="text.secondary" sx={{ ml: 1, display: { xs: 'none', sm: 'inline' } }}>
                · {session.operatorName}
              </Typography>
            )}
          </Typography>
          {pending > 0 && <Chip size="small" color="warning" label={t('pos.pending', { count: pending })} />}
          <Chip size="small" color={online ? 'success' : 'error'} variant="outlined" label={online ? t('pos.online') : t('pos.offline')} />
          {held.length > 0 && (
            <Button size="small" onClick={() => setDialog('held')}>
              {t('pos.held', { count: held.length })}
            </Button>
          )}
          <IconButton aria-label={t('pos.menu')} onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MenuIcon />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={() => setMenuAnchor(null)} onClick={() => setMenuAnchor(null)}>
            <MenuItem disabled={noSession || !online} onClick={() => setDialog('withdrawal')}>{t('pos.movementWithdrawal')}</MenuItem>
            <MenuItem disabled={noSession || !online} onClick={() => setDialog('supply')}>{t('pos.movementSupply')}</MenuItem>
            <MenuItem disabled={!online} onClick={() => setDialog('sales')}>{t('pos.sales')}</MenuItem>
            <MenuItem disabled={noSession || !online} onClick={() => setDialog('close')}>{t('pos.closeTitle')}</MenuItem>
            <Divider />
            <MenuItem
              disabled={!online}
              onClick={() => void posPrintTest(terminal.id).then(() => setMessage({ text: t('pos.printQueued'), tone: 'success' })).catch(() => setMessage({ text: t('pos.error'), tone: 'error' }))}
            >
              {t('pos.printTest')}
            </MenuItem>
            <MenuItem onClick={onLogout}>{t('pos.switchOperator')}</MenuItem>
            <MenuItem onClick={onUnpair}>{t('pos.unpair')}</MenuItem>
          </Menu>
        </Toolbar>
      </AppBar>

      {session?.needsWithdrawal && (
        <Alert severity="warning" sx={{ borderRadius: 0 }} action={<Button onClick={() => setDialog('withdrawal')}>{t('pos.movementWithdrawal')}</Button>}>
          {t('pos.needsWithdrawal')}
        </Alert>
      )}

      <Box sx={{ flex: 1, display: 'grid', gridTemplateColumns: { xs: '1fr', md: '1fr 360px' }, gap: 2, p: { xs: 1.5, md: 2 }, pb: { xs: 14, md: 2 } }}>
        <Stack spacing={1.5} sx={{ minWidth: 0 }}>
          <Paper variant="outlined" sx={{ p: 1.5 }}>
            <Stack direction="row" spacing={1} alignItems="center">
              <TextField
                inputRef={searchRef}
                fullWidth
                autoFocus
                value={query}
                placeholder={t('pos.search')}
                onChange={(e) => setQuery(e.target.value)}
                onKeyDown={onSearchKey}
                slotProps={{ htmlInput: { 'aria-label': t('pos.search'), autoComplete: 'off', inputMode: 'search' } }}
              />
              <BarcodeScanButton onDetected={(code) => void scan(code)} />
            </Stack>
            {results.length > 0 && (
              <List dense sx={{ mt: 1, maxHeight: 280, overflow: 'auto' }}>
                {results.map((r) => (
                  <ListItemButton key={r.id} onClick={() => ((r.variants?.length ?? 0) > 0 ? setVariantsOf({ item: r, quantity: parseScan(query).quantity }) : add(r, parseScan(query).quantity))}>
                    <ListItemText primary={r.name} secondary={r.sku} />
                    <Typography fontWeight={600}>{formatMoney(r.price)}</Typography>
                  </ListItemButton>
                ))}
              </List>
            )}
          </Paper>

          <Paper variant="outlined" sx={{ flex: 1, minHeight: 200 }}>
            {lines.length === 0 ? (
              <Box sx={{ p: 4, textAlign: 'center', color: 'text.secondary' }}>
                <Typography>{t('pos.emptyCart')}</Typography>
                <Typography variant="caption" sx={{ display: { xs: 'none', md: 'block' }, mt: 1 }}>
                  {t('pos.shortcuts')}
                </Typography>
              </Box>
            ) : (
              <List disablePadding>
                {lines.map((l, i) => (
                  <Box key={l.key}>
                    {i > 0 && <Divider />}
                    <Stack direction="row" alignItems="center" spacing={1} sx={{ px: 1.5, py: 1 }}>
                      <Box sx={{ flex: 1, minWidth: 0 }}>
                        <Typography fontWeight={600} noWrap>
                          {l.name}
                        </Typography>
                        <Typography variant="body2" color="text.secondary">
                          {l.quantity.toLocaleString('pt-BR', { maximumFractionDigits: 3 })} {l.unit} × {formatMoney(l.price)}
                        </Typography>
                      </Box>
                      {!l.fractional && (
                        <>
                          <IconButton size="small" aria-label={t('pos.quantity')} onClick={() => setLines((ls) => setQuantity(ls, l.key, l.quantity - 1))}>
                            <RemoveIcon fontSize="small" />
                          </IconButton>
                          <IconButton size="small" aria-label={t('pos.quantity')} onClick={() => setLines((ls) => setQuantity(ls, l.key, l.quantity + 1))}>
                            <AddIcon fontSize="small" />
                          </IconButton>
                        </>
                      )}
                      <Typography fontWeight={700} sx={{ minWidth: 84, textAlign: 'right' }}>
                        {formatMoney(Math.round(l.price * l.quantity * 100) / 100)}
                      </Typography>
                      <IconButton size="small" aria-label={t('pos.remove')} onClick={() => setLines((ls) => setQuantity(ls, l.key, 0))}>
                        <DeleteOutlineIcon fontSize="small" />
                      </IconButton>
                    </Stack>
                  </Box>
                ))}
              </List>
            )}
          </Paper>
        </Stack>

        <Paper
          variant="outlined"
          sx={{
            p: 2,
            position: { xs: 'fixed', md: 'sticky' },
            bottom: { xs: 0, md: 'auto' },
            top: { md: 80 },
            left: { xs: 0, md: 'auto' },
            right: { xs: 0, md: 'auto' },
            alignSelf: 'start',
            zIndex: (th) => th.zIndex.appBar - 1,
            borderRadius: { xs: 0, md: 1 },
          }}
        >
          <Stack spacing={1}>
            <Stack direction="row" justifyContent="space-between" sx={{ display: { xs: 'none', md: 'flex' } }}>
              <Typography color="text.secondary">{t('pos.subtotal')}</Typography>
              <Typography>{formatMoney(totals.subtotal)}</Typography>
            </Stack>
            {totals.discount > 0 && (
              <Stack direction="row" justifyContent="space-between">
                <Typography color="text.secondary">{t('pos.discount')}</Typography>
                <Typography color="success.main">− {formatMoney(totals.discount)}</Typography>
              </Stack>
            )}
            <Stack direction="row" justifyContent="space-between" alignItems="baseline">
              <Typography variant="h6">{t('pos.total')}</Typography>
              <Typography variant="h4" fontWeight={800} color="primary" data-testid="pos-total">
                {formatMoney(totals.total)}
              </Typography>
            </Stack>
            {usingLocal && lines.length > 0 && !online && (
              <Typography variant="caption" color="warning.main">
                {t('pos.offlineTotal')}
              </Typography>
            )}
            <Stack direction="row" spacing={1}>
              <Button variant="outlined" startIcon={<PercentIcon />} disabled={lines.length === 0} onClick={() => setDialog('discount')} sx={{ flex: 1 }}>
                {t('pos.discount')}
              </Button>
              <Button variant="outlined" startIcon={<PauseCircleOutlineIcon />} disabled={lines.length === 0} onClick={hold} sx={{ flex: 1 }}>
                {t('pos.hold')}
              </Button>
            </Stack>
            <Button variant="contained" size="large" disabled={lines.length === 0 || noSession} onClick={() => setDialog('pay')} sx={{ py: 1.5, fontSize: 18 }}>
              {t('pos.pay')} · {formatMoney(totals.total)}
            </Button>
            {lines.length > 0 && (
              <Button color="inherit" size="small" onClick={newSale}>
                {t('pos.clear')}
              </Button>
            )}
          </Stack>
        </Paper>
      </Box>

      <PaymentDialog open={dialog === 'pay'} total={totals.total} online={online} onClose={() => setDialog(null)} onFinish={finish} />
      <DiscountDialog
        open={dialog === 'discount'}
        value={discount}
        onClose={() => setDialog(null)}
        onApply={(d) => {
          setDiscount(d);
          setDialog(null);
          focusSearch();
        }}
      />
      <MovementDialog
        open={dialog === 'withdrawal' || dialog === 'supply'}
        kind={dialog === 'supply' ? 'supply' : 'withdrawal'}
        terminalId={terminal.id}
        askSupervisor={askSupervisor}
        onClose={() => setDialog(null)}
        onDone={(s) => {
          onSessionChange(s);
          setDialog(null);
          setMessage({ text: t('pos.movementDone', { kind: dialog === 'supply' ? t('pos.movementSupply') : t('pos.movementWithdrawal') }), tone: 'success' });
        }}
      />
      <SalesDialog open={dialog === 'sales'} terminalId={terminal.id} onClose={() => setDialog(null)} />
      <CloseSessionDialog open={dialog === 'close'} terminalId={terminal.id} onClose={() => setDialog(null)} onClosed={() => onSessionChange(null)} />

      <ResponsiveDialog open={dialog === 'held'} title={t('pos.held', { count: held.length })} onClose={() => setDialog(null)}>
        <List>
          {held.map((h) => (
            <ListItemButton key={h.id} onClick={() => resume(h)}>
              <ListItemText primary={h.lines.map((l) => l.name).join(', ')} secondary={new Date(h.at).toLocaleTimeString('pt-BR')} />
              <Typography fontWeight={600}>{formatMoney(localTotals(h.lines, h.discount).total)}</Typography>
            </ListItemButton>
          ))}
        </List>
      </ResponsiveDialog>

      <ResponsiveDialog open={Boolean(variantsOf)} title={variantsOf?.item.name ?? ''} onClose={() => setVariantsOf(null)}>
        <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(110px, 1fr))', gap: 1 }}>
          {sortVariants(variantsOf?.item.variants ?? []).map((v) => (
            <Button
              key={v.id}
              variant="outlined"
              onClick={() => {
                if (variantsOf) add(variantsOf.item, variantsOf.quantity, v.id, v.price);
                setVariantsOf(null);
              }}
              sx={{ flexDirection: 'column', py: 1.5 }}
            >
              <span>{v.label}</span>
              <Typography variant="caption">{formatMoney(v.price)}</Typography>
            </Button>
          ))}
        </Box>
      </ResponsiveDialog>

      <SupervisorAuthDialog
        open={Boolean(supervisorFor)}
        reason={supervisorFor?.reason}
        onClose={() => {
          supervisorFor?.resolve(null);
          setSupervisorFor(null);
        }}
        onSubmit={async (pin) => {
          const token = await authorizeSupervisor(pin);
          if (!token) return false;
          supervisorFor?.resolve(token);
          setSupervisorFor(null);
          return true;
        }}
      />

      <ResponsiveDialog open={Boolean(done)} title={done?.result ? t('pos.saleDone', { number: done.result.number }) : t('pos.saleOffline')} onClose={newSale}>
        <Stack spacing={2} alignItems="center" sx={{ py: 2, minWidth: { sm: 360 } }}>
          {(done?.change ?? 0) > 0 && (
            <Typography variant="h3" fontWeight={800} color="success.main" data-testid="pos-change">
              {t('pos.changeToGive', { value: formatMoney(done!.change) })}
            </Typography>
          )}
          {done?.result?.invoices.map((i) => (
            <Typography key={i.documentId} variant="body2" color="text.secondary">
              {t('pos.invoiceHomolog', { number: i.number })}
            </Typography>
          ))}
          {!done?.result && <Alert severity="info">{t('pos.saleOffline')}</Alert>}
          <Button variant="contained" size="large" autoFocus onClick={newSale} fullWidth>
            {t('pos.newSale')}
          </Button>
        </Stack>
      </ResponsiveDialog>

      <Snackbar open={Boolean(message)} autoHideDuration={4000} onClose={() => setMessage(null)} anchorOrigin={{ vertical: 'top', horizontal: 'center' }}>
        {message ? (
          <Alert severity={message.tone} onClose={() => setMessage(null)} variant="filled">
            {message.text}
          </Alert>
        ) : undefined}
      </Snackbar>
    </Box>
  );
}
