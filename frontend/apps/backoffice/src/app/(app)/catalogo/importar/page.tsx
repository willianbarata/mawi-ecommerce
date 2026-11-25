'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import { ApiError, importCatalogItems, okData, type ImportResult } from '@orbe/api-client';
import { PageContainer, PageHeader } from '@orbe/ui';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

const TEMPLATE = 'nome;sku;preco;unidade;categoria;codigo_barras;ncm\nCoca-Cola 2L;COCA2L;12,90;UN;Bebidas;7894900011517;22021000\n';

/** Importação de planilha CSV (CA-CAT-04): válidas são gravadas, inválidas voltam com o motivo. */
export default function ImportarPage() {
  const router = useRouter();
  const [csv, setCsv] = useState('');
  const [result, setResult] = useState<ImportResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const run = async () => {
    setLoading(true);
    setError(null);
    setResult(null);
    try {
      setResult(okData(await importCatalogItems({ csv })) ?? null);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível importar.');
    } finally {
      setLoading(false);
    }
  };

  const downloadTemplate = () => {
    const url = URL.createObjectURL(new Blob([TEMPLATE], { type: 'text/csv;charset=utf-8' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = 'modelo-catalogo.csv';
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <PageContainer maxWidth="md">
      <PageHeader title="Importar planilha" onBack={() => router.push('/catalogo')} />
      <Stack spacing={2}>
        <Typography variant="body2" color="text.secondary">
          CSV separado por ponto e vírgula, com cabeçalho. Colunas aceitas: nome, sku, preco, unidade, categoria, codigo_barras, ncm, tipo.
          Itens com SKU já cadastrado são atualizados.
        </Typography>
        <Stack direction="row" spacing={1}>
          <Button onClick={downloadTemplate}>Baixar modelo</Button>
          <Button component="label" startIcon={<UploadFileIcon />}>
            Escolher arquivo
            <input hidden type="file" accept=".csv,text/csv" onChange={async (e) => { const f = e.target.files?.[0]; if (f) setCsv(await f.text()); }} />
          </Button>
        </Stack>
        <TextField label="Conteúdo do CSV" value={csv} onChange={(e) => setCsv(e.target.value)} multiline minRows={8} slotProps={{ htmlInput: { style: { fontFamily: 'monospace' } } }} />
        {error && <Alert severity="error">{error}</Alert>}
        <Button variant="contained" onClick={run} disabled={!csv || loading} sx={{ alignSelf: 'flex-start' }}>{loading ? 'Importando…' : 'Importar'}</Button>
        {result && (
          <>
            <Alert severity={result.errors.length ? 'warning' : 'success'}>
              {result.created} criados, {result.updated} atualizados{result.errors.length ? `, ${result.errors.length} com erro` : ''}.
            </Alert>
            {result.errors.length > 0 && (
              <List dense>
                {result.errors.map((e) => <ListItem key={e.line}><ListItemText primary={`Linha ${e.line}`} secondary={e.message} /></ListItem>)}
              </List>
            )}
          </>
        )}
      </Stack>
    </PageContainer>
  );
}
