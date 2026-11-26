'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import {
  ApiError,
  createCustomField,
  getListCustomFieldsQueryKey,
  okData,
  updateCustomField,
  useListCustomFields,
  type CustomFieldDto,
} from '@orbe/api-client';
import { EmptyState, PageContainer, PageHeader, QuantityField, ResponsiveDialog, ResponsiveList, StatusChip } from '@orbe/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import {
  CUSTOM_FIELD_TARGETS,
  CUSTOM_FIELD_TYPES,
  isValidFieldKey,
  slugifyFieldKey,
} from '@/features/settings/organizationConfig';

/**
 * Campos personalizados por entidade (docs/20 §20.3 — F1-FE-07).
 * RN-ORG-03: desativar um campo oculta nos formulários, mas nunca apaga os dados existentes.
 */
export default function CamposPersonalizadosPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [targetFilter, setTargetFilter] = useState<string>('customer');
  const [editing, setEditing] = useState<CustomFieldDto | 'new' | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  const fieldsQuery = useListCustomFields({ target: targetFilter || undefined });
  const fields = okData(fieldsQuery.data) ?? [];
  const currentTarget = CUSTOM_FIELD_TARGETS.find((t) => t.code === targetFilter);

  const refresh = () => queryClient.invalidateQueries({ queryKey: getListCustomFieldsQueryKey() });

  const toggleActive = async (field: CustomFieldDto) => {
    try {
      await updateCustomField(field.id, {
        id: field.id,
        target: field.target,
        key: field.key,
        label: field.label,
        type: field.type,
        options: field.options,
        required: field.required,
        visibleToPublic: field.visibleToPublic,
        order: field.order,
        isActive: !field.isActive,
      });
      await refresh();
      setToast(field.isActive ? `Campo "${field.label}" ocultado (dados preservados).` : `Campo "${field.label}" reativado.`);
    } catch (e) {
      setToast(e instanceof ApiError ? e.message : 'Não foi possível alterar o campo.');
    }
  };

  return (
    <PageContainer>
      <PageHeader
        title="Campos personalizados"
        subtitle="Adicione informações específicas do seu segmento às fichas e formulários"
        onBack={() => router.push('/configuracoes')}
        actions={
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
            Novo campo
          </Button>
        }
      />

      <Stack spacing={1.5} sx={{ mb: 2.5 }}>
        <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
          {CUSTOM_FIELD_TARGETS.map((t) => (
            <Chip
              key={t.code}
              label={t.label}
              color={targetFilter === t.code ? 'primary' : 'default'}
              variant={targetFilter === t.code ? 'filled' : 'outlined'}
              onClick={() => setTargetFilter(t.code)}
            />
          ))}
        </Stack>
        {currentTarget && (
          <Typography variant="body2" color="text.secondary">
            {currentTarget.description}
          </Typography>
        )}
      </Stack>

      <ResponsiveList
        rows={fields}
        getRowId={(f) => f.id}
        loading={fieldsQuery.isLoading}
        error={fieldsQuery.isError}
        onRetry={() => fieldsQuery.refetch()}
        onRowClick={(f) => setEditing(f)}
        empty={
          <EmptyState
            title={`Nenhum campo personalizado em ${currentTarget?.label ?? 'cadastros'}`}
            description="Crie campos extras para registrar particularidades do seu negócio. Campos desativados apenas ficam ocultos sem apagar o histórico."
            action={
              <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
                Criar primeiro campo
              </Button>
            }
          />
        }
        columns={[
          { field: 'label', headerName: 'Rótulo', flex: 2, mobile: 'title' },
          {
            field: 'key',
            headerName: 'Chave',
            flex: 1.4,
            mobile: 'subtitle',
            render: (f) => f.key,
          },
          {
            field: 'type',
            headerName: 'Tipo',
            flex: 1.2,
            mobile: 'meta',
            render: (f) => {
              const typeLabel = CUSTOM_FIELD_TYPES.find((t) => t.code === f.type)?.label ?? f.type;
              return f.type === 'Select' && f.options.length > 0 ? `${typeLabel} (${f.options.length})` : typeLabel;
            },
          },
          {
            field: 'required',
            headerName: 'Regras',
            flex: 1.5,
            mobile: 'meta',
            render: (f) => (
              <Stack direction="row" spacing={0.5} sx={{ flexWrap: 'wrap', gap: 0.5 }}>
                {f.required && <StatusChip label="Obrigatório" tone="warning" />}
                {f.visibleToPublic && <StatusChip label="Visível no público" tone="info" />}
              </Stack>
            ),
          },
          {
            field: 'order',
            headerName: 'Ordem',
            flex: 0.7,
            mobile: 'hidden',
          },
          {
            field: 'isActive',
            headerName: 'Situação',
            flex: 1.2,
            mobile: 'trailing',
            render: (f) => (
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }} onClick={(e) => e.stopPropagation()}>
                <StatusChip label={f.isActive ? 'Ativo' : 'Oculto'} tone={f.isActive ? 'success' : 'neutral'} />
                <Switch
                  size="small"
                  checked={f.isActive}
                  onChange={() => toggleActive(f)}
                  slotProps={{ input: { 'aria-label': `Ativar ou ocultar ${f.label}` } }}
                />
              </Stack>
            ),
          },
        ]}
      />

      {editing && (
        <CustomFieldDialog
          field={editing === 'new' ? undefined : editing}
          defaultTarget={targetFilter || 'customer'}
          nextOrder={fields.length + 1}
          onClose={() => setEditing(null)}
          onSaved={async (msg) => {
            setEditing(null);
            setToast(msg);
            await refresh();
          }}
        />
      )}

      <Snackbar open={Boolean(toast)} autoHideDuration={3500} onClose={() => setToast(null)} message={toast} />
    </PageContainer>
  );
}

function CustomFieldDialog({
  field,
  defaultTarget,
  nextOrder,
  onClose,
  onSaved,
}: {
  field?: CustomFieldDto;
  defaultTarget: string;
  nextOrder: number;
  onClose: () => void;
  onSaved: (message: string) => void;
}) {
  const [target, setTarget] = useState(field?.target ?? defaultTarget);
  const [label, setLabel] = useState(field?.label ?? '');
  const [key, setKey] = useState(field?.key ?? '');
  const [keyEditedManually, setKeyEditedManually] = useState(Boolean(field));
  const [type, setType] = useState(field?.type ?? 'Text');
  const [optionsText, setOptionsText] = useState((field?.options ?? []).join(', '));
  const [required, setRequired] = useState(field?.required ?? false);
  const [visibleToPublic, setVisibleToPublic] = useState(field?.visibleToPublic ?? false);
  const [order, setOrder] = useState<number | null>(field?.order ?? nextOrder);
  const [isActive, setIsActive] = useState(field?.isActive ?? true);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const handleLabelChange = (nextLabel: string) => {
    setLabel(nextLabel);
    if (!field && !keyEditedManually) {
      setKey(slugifyFieldKey(nextLabel));
    }
  };

  const options =
    type === 'Select'
      ? optionsText
          .split(',')
          .map((o) => o.trim())
          .filter(Boolean)
      : [];

  const canSave =
    label.trim().length > 0 &&
    isValidFieldKey(key) &&
    (type !== 'Select' || options.length > 0);

  const save = async () => {
    setError(null);
    setSaving(true);
    const payload = {
      id: field?.id ?? null,
      target,
      key,
      label: label.trim(),
      type,
      options,
      required,
      visibleToPublic,
      order: order ?? 1,
      isActive,
    };
    try {
      if (field) {
        await updateCustomField(field.id, payload);
        onSaved('Campo personalizado atualizado.');
      } else {
        await createCustomField(payload);
        onSaved('Campo personalizado criado.');
      }
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar o campo.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <ResponsiveDialog
      open
      title={field ? `Editar campo — ${field.label}` : 'Novo campo personalizado'}
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="contained" onClick={save} disabled={!canSave || saving}>
            {saving ? 'Salvando…' : 'Salvar'}
          </Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1 }}>
        {error && <Alert severity="error">{error}</Alert>}

        <TextField
          select
          label="Onde este campo aparece"
          value={target}
          disabled={Boolean(field)}
          onChange={(e) => setTarget(e.target.value)}
        >
          {CUSTOM_FIELD_TARGETS.map((t) => (
            <MenuItem key={t.code} value={t.code}>
              {t.label}
            </MenuItem>
          ))}
        </TextField>

        <TextField
          label="Nome do campo (rótulo)"
          placeholder="Ex.: Espécie indicada, Grau OD, Convênio"
          value={label}
          onChange={(e) => handleLabelChange(e.target.value)}
          required
          autoFocus
        />

        <TextField
          label="Chave técnica"
          value={key}
          disabled={Boolean(field)}
          onChange={(e) => {
            setKeyEditedManually(true);
            setKey(e.target.value.toLowerCase().replace(/[^a-z0-9_]/g, '').slice(0, 40));
          }}
          error={key.length > 0 && !isValidFieldKey(key)}
          helperText="Identificador único com letras minúsculas, números e _ (ex.: especie_indicada)."
          required
        />

        <TextField
          select
          label="Tipo de resposta"
          value={type}
          disabled={Boolean(field)}
          onChange={(e) => setType(e.target.value)}
        >
          {CUSTOM_FIELD_TYPES.map((t) => (
            <MenuItem key={t.code} value={t.code}>
              {t.label}
            </MenuItem>
          ))}
        </TextField>

        {type === 'Select' && (
          <TextField
            label="Opções da lista (separadas por vírgula)"
            placeholder="Ex.: Cão, Gato, Ave, Roedor"
            value={optionsText}
            onChange={(e) => setOptionsText(e.target.value)}
            helperText={options.length > 0 ? `${options.length} opção(ões): ${options.join(' · ')}` : 'Informe pelo menos uma opção.'}
            required
          />
        )}

        <QuantityField label="Ordem de exibição" value={order} onChange={setOrder} decimals={0} />

        <FormControlLabel
          control={<Switch checked={required} onChange={(e) => setRequired(e.target.checked)} />}
          label="Preenchimento obrigatório"
        />

        <FormControlLabel
          control={<Switch checked={visibleToPublic} onChange={(e) => setVisibleToPublic(e.target.checked)} />}
          label="Visível para o cliente final (loja, cardápio, agenda ou link de OS)"
        />

        {field && (
          <FormControlLabel
            control={<Switch checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />}
            label="Campo ativo (desligar apenas oculta o campo sem apagar valores já preenchidos)"
          />
        )}
      </Stack>
    </ResponsiveDialog>
  );
}
