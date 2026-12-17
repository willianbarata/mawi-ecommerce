'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import { ApiError, importCustomers, okData, type CustomerImportResult } from '@mawi/api-client';
import { PageContainer, PageHeader, StickyActionBar } from '@mawi/ui';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

const TEMPLATE =
  'nome;tipo;documento;celular;email;nascimento;etiquetas;cep;rua;numero;complemento;bairro;cidade;uf;observacoes\n' +
  'Maria Silva;pf;529.982.247-25;(11) 98765-4321;maria@exemplo.com;15/03/1990;vip|revenda;01001-000;Praça da Sé;1;;Sé;São Paulo;SP;\n' +
  'Oficina do Zé Ltda;pj;11.222.333/0001-81;;contato@oficina.com;;;;;;;;;;\n';

/** Importação de clientes (F2-FE-11): pré-visualiza sem gravar, mostra o relatório por linha e só então importa. */
export default function ImportarClientesPage() {
  const router = useRouter();
  const [csv, setCsv] = useState('');
  const [allowDuplicates, setAllowDuplicates] = useState(false);
  const [preview, setPreview] = useState<CustomerImportResult | null>(null);
  const [done, setDone] = useState<CustomerImportResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const send = async (dryRun: boolean) => {
    setLoading(true);
    setError(null);
    try {
      const result = okData(await importCustomers({ csv, dryRun, allowDuplicates })) ?? null;
      if (dryRun) setPreview(result);
      else {
        setDone(result);
        setPreview(null);
      }
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível ler a planilha.');
    } finally {
      setLoading(false);
    }
  };

  const changeCsv = (text: string) => {
    setCsv(text);
    setPreview(null);
    setDone(null);
  };

  const downloadTemplate = () => {
    const url = URL.createObjectURL(new Blob(['﻿' + TEMPLATE], { type: 'text/csv;charset=utf-8' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = 'modelo-clientes.csv';
    a.click();
    URL.revokeObjectURL(url);
  };

  const report = done ?? preview;

  return (
    <PageContainer maxWidth="md">
      <PageHeader title="Importar clientes" onBack={() => router.push('/clientes')} />
      <Stack spacing={2}>
        <Typography variant="body2" color="text.secondary">
          Planilha CSV com cabeçalho (separada por ponto e vírgula ou vírgula). Só a coluna <b>nome</b> é obrigatória. Também são aceitas: tipo (pf/pj), documento, celular, telefone, email, nascimento (dd/mm/aaaa), apelido, etiquetas (separadas por |), observacoes e endereço (cep, rua, numero, complemento, bairro, cidade, uf).
        </Typography>
        <Stack direction="row" spacing={1}>
          <Button onClick={downloadTemplate}>Baixar modelo</Button>
          <Button component="label" startIcon={<UploadFileIcon />}>
            Escolher arquivo
            <input hidden type="file" accept=".csv,text/csv" onChange={async (e) => { const f = e.target.files?.[0]; if (f) changeCsv(await f.text()); }} />
          </Button>
        </Stack>
        <TextField label="Conteúdo do CSV" value={csv} onChange={(e) => changeCsv(e.target.value)} multiline minRows={8} slotProps={{ htmlInput: { style: { fontFamily: 'monospace' } } }} />
        <FormControlLabel
          control={<Checkbox checked={allowDuplicates} onChange={(e) => { setAllowDuplicates(e.target.checked); setPreview(null); }} />}
          label="Importar mesmo quando o celular ou e-mail já existir (documento repetido continua bloqueado)"
        />
        <Alert severity="info">A importação não marca consentimento para marketing (LGPD): ele é registrado pelo próprio cliente.</Alert>
        {error && <Alert severity="error">{error}</Alert>}

        {report && (
          <>
            <Alert severity={done ? 'success' : report.errors.length ? 'warning' : 'info'}>
              {done
                ? `${done.created} cliente${done.created === 1 ? '' : 's'} importado${done.created === 1 ? '' : 's'}.`
                : `${report.total} linha${report.total === 1 ? '' : 's'}: ${report.created} pronta${report.created === 1 ? '' : 's'} para importar`}
              {report.skipped > 0 && `, ${report.skipped} possível${report.skipped === 1 ? '' : 'is'} duplicado${report.skipped === 1 ? '' : 's'} pulado${report.skipped === 1 ? '' : 's'}`}
              {report.errors.length - report.skipped > 0 && `, ${report.errors.length - report.skipped} com erro`}.
            </Alert>
            {report.errors.length > 0 && (
              <List dense>
                {report.errors.map((e) => <ListItem key={e.line}><ListItemText primary={`Linha ${e.line}`} secondary={e.message} /></ListItem>)}
              </List>
            )}
          </>
        )}
      </Stack>

      <StickyActionBar>
        {done ? (
          <Button variant="contained" onClick={() => router.push('/clientes')}>Ver clientes</Button>
        ) : preview ? (
          <>
            <Button onClick={() => setPreview(null)}>Voltar</Button>
            <Button variant="contained" onClick={() => send(false)} disabled={loading || preview.created === 0}>
              {loading ? 'Importando…' : `Importar ${preview.created} cliente${preview.created === 1 ? '' : 's'}`}
            </Button>
          </>
        ) : (
          <Button variant="contained" onClick={() => send(true)} disabled={!csv.trim() || loading}>{loading ? 'Lendo…' : 'Pré-visualizar'}</Button>
        )}
      </StickyActionBar>
    </PageContainer>
  );
}
