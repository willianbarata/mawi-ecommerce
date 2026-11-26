'use client';

import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import MoreVertIcon from '@mui/icons-material/MoreVert';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

const LINKS = [
  { label: 'Importar', href: '/catalogo/importar' },
  { label: 'Categorias', href: '/catalogo/categorias' },
  { label: 'Complementos', href: '/catalogo/complementos' },
  { label: 'Etiquetas', href: '/catalogo/etiquetas' },
  { label: 'Tabelas de preço', href: '/catalogo/precos' },
  { label: 'Promoções', href: '/catalogo/promocoes' },
];

/** Atalhos do catálogo: botões no desktop, menu "mais" no celular. */
export function CatalogMenu() {
  const router = useRouter();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  return (
    <>
      {LINKS.map((l) => (
        <Button key={l.href} onClick={() => router.push(l.href)} sx={{ display: { xs: 'none', lg: 'inline-flex' } }}>{l.label}</Button>
      ))}
      <IconButton aria-label="Mais opções do catálogo" onClick={(e) => setAnchor(e.currentTarget)} sx={{ display: { lg: 'none' } }}>
        <MoreVertIcon />
      </IconButton>
      <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)}>
        {LINKS.map((l) => (
          <MenuItem key={l.href} onClick={() => { setAnchor(null); router.push(l.href); }}>{l.label}</MenuItem>
        ))}
      </Menu>
    </>
  );
}
