'use client';

import Button from '@mui/material/Button';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import CheckIcon from '@mui/icons-material/Check';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import StoreOutlinedIcon from '@mui/icons-material/StoreOutlined';
import { okData, useListEstablishments } from '@orbe/api-client';
import { useTranslations } from 'next-intl';
import { useEffect, useState } from 'react';
import { readEstablishment, writeEstablishment } from './palette';

/**
 * Seletor de unidade ativa (F1-FE-10): só aparece com 2+ unidades ativas. A escolha fica no aparelho
 * e vai em toda chamada como X-Establishment-Id; trocar recarrega os dados da tela.
 */
export function EstablishmentSelector() {
  const t = useTranslations('palette');
  const all = okData(useListEstablishments({ query: { retry: false, staleTime: 300_000 } }).data) ?? [];
  const units = all.filter((u) => u.isActive);
  const [current, setCurrent] = useState<string | undefined>(undefined);
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);

  useEffect(() => {
    if (units.length === 0) return;
    if (units.length < 2) {
      // Uma unidade só: nada a escolher e nenhum cabeçalho enviado.
      if (readEstablishment()) writeEstablishment(null);
      return;
    }
    const stored = readEstablishment();
    const valid = units.find((u) => u.id === stored) ?? units.find((u) => u.isHeadquarters) ?? units[0];
    if (!valid) return;
    if (valid.id !== stored) writeEstablishment(valid.id);
    setCurrent(valid.id);
  }, [units.map((u) => u.id).join()]); // eslint-disable-line react-hooks/exhaustive-deps

  if (units.length < 2) return null;
  const active = units.find((u) => u.id === current);

  const choose = (id: string) => {
    setAnchor(null);
    if (id === current) return;
    writeEstablishment(id);
    setCurrent(id);
    // Recarrega a tela inteira: dados, rascunhos e caches passam a ser da unidade escolhida.
    window.location.reload();
  };

  return (
    <>
      <Button
        color="inherit"
        size="small"
        startIcon={<StoreOutlinedIcon />}
        endIcon={<ExpandMoreIcon />}
        aria-label={t('unit')}
        onClick={(e) => setAnchor(e.currentTarget)}
        sx={{ textTransform: 'none', maxWidth: { xs: 120, sm: 220 }, '& .label': { overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' } }}
      >
        <span className="label">{active?.name ?? t('unit')}</span>
      </Button>
      <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)}>
        {units.map((u) => (
          <MenuItem key={u.id} selected={u.id === current} onClick={() => choose(u.id)}>
            <ListItemIcon>{u.id === current && <CheckIcon fontSize="small" />}</ListItemIcon>
            <ListItemText primary={u.name} secondary={u.isHeadquarters ? t('headquarters') : undefined} />
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
