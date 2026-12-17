'use client';

import Avatar from '@mui/material/Avatar';
import Box from '@mui/material/Box';
import ClickAwayListener from '@mui/material/ClickAwayListener';
import InputBase from '@mui/material/InputBase';
import List from '@mui/material/List';
import ListItemAvatar from '@mui/material/ListItemAvatar';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import SearchIcon from '@mui/icons-material/Search';
import { okData, publicCatalogProducts, type PublicProductCardDto } from '@mawi/api-client';
import { formatMoney } from '@mawi/utils';
import { useRouter, useSearchParams } from 'next/navigation';
import { useEffect, useRef, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';

/**
 * Busca da loja com autocompletar (F4-FE-02): a partir de 2 letras mostra até 6 produtos com foto e preço;
 * setas escolhem, Enter abre o produto (ou a busca completa), Esc fecha. Sem JS continua um formulário GET /busca.
 */
export function SearchAutocomplete() {
  const params = useSearchParams();
  const router = useRouter();
  const [value, setValue] = useState(params.get('q') ?? '');
  const [items, setItems] = useState<PublicProductCardDto[]>([]);
  const [open, setOpen] = useState(false);
  const [index, setIndex] = useState(-1);
  const seq = useRef(0);

  useEffect(() => {
    const q = value.trim();
    if (q.length < 2) {
      setItems([]);
      return;
    }
    const id = ++seq.current;
    const timer = setTimeout(async () => {
      try {
        const page = okData(await publicCatalogProducts({ q, pageSize: 6 }));
        if (id === seq.current) {
          setItems(page?.items ?? []);
          setIndex(-1);
        }
      } catch {
        if (id === seq.current) setItems([]);
      }
    }, 250);
    return () => clearTimeout(timer);
  }, [value]);

  const showList = open && value.trim().length >= 2;
  const go = (href: string) => {
    setOpen(false);
    router.push(href);
  };

  return (
    <ClickAwayListener onClickAway={() => setOpen(false)}>
      <Box
        component="form"
        action="/busca"
        role="search"
        onSubmit={(e) => {
          if (index >= 0 && items[index]) {
            e.preventDefault();
            go(`/p/${items[index].slug}`);
          } else setOpen(false);
        }}
        sx={{
          position: 'relative',
          flex: 1,
          order: { xs: 3, md: 0 },
          minWidth: { xs: '100%', md: 240 },
          display: 'flex',
          alignItems: 'center',
          bgcolor: 'background.paper',
          color: 'text.primary',
          borderRadius: 1,
          px: 1.5,
        }}
      >
        <SearchIcon color="action" />
        <InputBase
          name="q"
          value={value}
          autoComplete="off"
          onChange={(e) => {
            setValue(e.target.value);
            setOpen(true);
          }}
          onFocus={() => setOpen(true)}
          onKeyDown={(e) => {
            if (!showList) return;
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
              e.preventDefault();
              const size = items.length;
              if (size > 0) setIndex((i) => (e.key === 'ArrowDown' ? (i + 1) % size : (i - 1 + size) % size));
            } else if (e.key === 'Escape') setOpen(false);
          }}
          placeholder={t('store.search')}
          inputProps={{
            'aria-label': t('store.search'),
            enterKeyHint: 'search',
            role: 'combobox',
            'aria-expanded': showList,
            'aria-controls': 'store-suggestions',
            'aria-autocomplete': 'list',
            'aria-activedescendant': index >= 0 ? `suggestion-${index}` : undefined,
          }}
          sx={{ flex: 1, ml: 1, py: 0.75, fontSize: 16 }}
        />
        {showList && (
          <Paper elevation={6} sx={{ position: 'absolute', top: '100%', left: 0, right: 0, mt: 0.5, zIndex: (theme) => theme.zIndex.modal, overflow: 'hidden' }}>
            {items.length === 0 ? (
              <Typography variant="body2" color="text.secondary" sx={{ p: 2 }}>
                {t('store.noSuggestions')}
              </Typography>
            ) : (
              <List id="store-suggestions" role="listbox" aria-label={t('store.suggestions')} dense disablePadding>
                {items.map((p, i) => (
                  <ListItemButton key={p.id} id={`suggestion-${i}`} role="option" aria-selected={i === index} selected={i === index} onMouseEnter={() => setIndex(i)} onClick={() => go(`/p/${p.slug}`)}>
                    <ListItemAvatar sx={{ minWidth: 48 }}>
                      <Avatar variant="rounded" src={p.thumb ?? undefined} alt="" sx={{ width: 36, height: 36 }} />
                    </ListItemAvatar>
                    <ListItemText primary={p.name} secondary={formatMoney(p.price)} slotProps={{ primary: { noWrap: true } }} />
                  </ListItemButton>
                ))}
              </List>
            )}
            <ListItemButton onClick={() => go(`/busca?${new URLSearchParams({ q: value.trim() }).toString()}`)} sx={{ borderTop: 1, borderColor: 'divider' }}>
              <Typography variant="body2" color="primary">
                {t('store.seeAllResults', { q: value.trim() })}
              </Typography>
            </ListItemButton>
          </Paper>
        )}
      </Box>
    </ClickAwayListener>
  );
}
