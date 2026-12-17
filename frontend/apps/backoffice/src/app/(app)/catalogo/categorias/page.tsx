'use client';

import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { createCategory, getListCategoriesQueryKey, okData, useListCategories } from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

/** Categorias em árvore (até 3 níveis). Arrastar e soltar fica para a próxima iteração. */
export default function CategoriasPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const categories = okData(useListCategories().data) ?? [];
  const [name, setName] = useState('');
  const [parentId, setParentId] = useState('');
  const roots = categories.filter((c) => !c.parentId);
  const children = (id: string) => categories.filter((c) => c.parentId === id);

  const add = async () => {
    await createCategory({ id: null, name, parentId: parentId || null, order: categories.length, isActive: true, imageUrl: null });
    setName('');
    await queryClient.invalidateQueries({ queryKey: getListCategoriesQueryKey() });
  };

  return (
    <PageContainer maxWidth="sm">
      <PageHeader title="Categorias" onBack={() => router.push('/catalogo')} />
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mb: 2 }}>
        <TextField label="Nova categoria" value={name} onChange={(e) => setName(e.target.value)} />
        <TextField select label="Dentro de" value={parentId} onChange={(e) => setParentId(e.target.value)} sx={{ minWidth: 180 }}>
          <MenuItem value="">(nível principal)</MenuItem>
          {roots.map((c) => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}
        </TextField>
        <Button variant="contained" onClick={add} disabled={!name}>Adicionar</Button>
      </Stack>
      {categories.length === 0 ? (
        <EmptyState title="Nenhuma categoria" description="Organize o catálogo por categorias (ex.: Bebidas, Pizzas, Camisetas)." />
      ) : (
        <Card>
          <List>
            {roots.map((c) => (
              <Stack key={c.id}>
                <ListItem><ListItemText primary={c.name} /></ListItem>
                {children(c.id).map((child) => (
                  <ListItem key={child.id} sx={{ pl: 4 }}><ListItemText primary={child.name} secondary={`em ${c.name}`} /></ListItem>
                ))}
              </Stack>
            ))}
          </List>
        </Card>
      )}
    </PageContainer>
  );
}
