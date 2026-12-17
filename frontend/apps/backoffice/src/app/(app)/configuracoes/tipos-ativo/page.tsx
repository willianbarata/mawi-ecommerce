'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import Grid from '@mui/material/Grid';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import CheckCircleOutlineIcon from '@mui/icons-material/CheckCircleOutline';
import LockOutlinedIcon from '@mui/icons-material/LockOutlined';
import {
  ApiError,
  addAssetTypePreset,
  getListAssetTypesQueryKey,
  okData,
  useListAssetTypes,
} from '@mawi/api-client';
import { EmptyState, LoadingSkeleton, PageContainer, PageHeader, StatusChip } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { ASSET_TYPE_PRESETS, CUSTOM_FIELD_TYPES } from '@/features/settings/organizationConfig';

/**
 * Tipos de ativo do cliente (docs/20 §20.3 e docs/01 §5 — F1-FE-07):
 * Veículo, Moto/Bicicleta, Aparelho eletrônico, Pet, Imóvel, Equipamento, Dependente e Item genérico.
 */
export default function TiposAtivoPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const assetTypesQuery = useListAssetTypes();
  const assetTypes = okData(assetTypesQuery.data) ?? [];
  const [busyCode, setBusyCode] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  const enabledCodes = new Set(assetTypes.map((a) => a.code));
  const availablePresets = ASSET_TYPE_PRESETS.filter((p) => !enabledCodes.has(p.code));

  const handleEnablePreset = async (code: string, name: string) => {
    setBusyCode(code);
    setError(null);
    try {
      await addAssetTypePreset(code);
      await queryClient.invalidateQueries({ queryKey: getListAssetTypesQueryKey() });
      setToast(`Tipo de ativo "${name}" habilitado com seus campos padrão.`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível habilitar o tipo de ativo.');
    } finally {
      setBusyCode(null);
    }
  };

  return (
    <PageContainer>
      <PageHeader
        title="Tipos de ativo do cliente"
        subtitle="O que você atende ou cuida para o seu cliente (veículo, aparelho, pet, equipamento, imóvel)"
        onBack={() => router.push('/configuracoes')}
        actions={
          <Button component={NextLink} href="/configuracoes/campos-personalizados" variant="outlined">
            Campos personalizados
          </Button>
        }
      />

      {error && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {error}
        </Alert>
      )}

      <Typography variant="h6" sx={{ mb: 1.5 }}>
        Tipos ativos na sua conta ({assetTypes.length})
      </Typography>

      {assetTypesQuery.isLoading ? (
        <LoadingSkeleton variant="cards" rows={3} />
      ) : assetTypes.length === 0 ? (
        <Card variant="outlined" sx={{ mb: 3 }}>
          <CardContent>
            <EmptyState
              title="Nenhum tipo de ativo habilitado ainda"
              description="Escolha um dos modelos abaixo (ex.: Veículo, Aparelho, Pet ou Equipamento) para liberar a aba de itens na ficha do cliente."
            />
          </CardContent>
        </Card>
      ) : (
        <Grid container spacing={2} sx={{ mb: 4 }}>
          {assetTypes.map((type) => (
            <Grid key={type.id} size={{ xs: 12, md: 6 }}>
              <Card sx={{ height: '100%' }}>
                <CardContent>
                  <Stack spacing={1.5}>
                    <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
                      <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                        <Typography variant="h6">{type.name}</Typography>
                        <Chip size="small" label={type.code} variant="outlined" />
                      </Stack>
                      <StatusChip label={type.isActive ? 'Ativo' : 'Inativo'} tone={type.isActive ? 'success' : 'neutral'} />
                    </Stack>

                    <Divider />

                    <Typography variant="caption" color="text.secondary">
                      Campos da ficha ({type.fields.length}):
                    </Typography>
                    <Stack direction="row" spacing={0.75} sx={{ flexWrap: 'wrap', gap: 0.75 }}>
                      {type.fields.map((f) => {
                        const typeName = CUSTOM_FIELD_TYPES.find((t) => t.code === String(f.type))?.label ?? String(f.type);
                        return (
                          <Chip
                            key={f.key}
                            size="small"
                            icon={f.sensitive ? <LockOutlinedIcon fontSize="small" /> : undefined}
                            label={`${f.label}${f.required ? ' *' : ''} (${typeName})`}
                            color={f.sensitive ? 'warning' : f.required ? 'primary' : 'default'}
                            variant="outlined"
                          />
                        );
                      })}
                    </Stack>
                    {type.fields.some((f) => f.sensitive) && (
                      <Typography variant="caption" color="text.secondary">
                        Campos com cadeado (ex.: senha/padrão de desbloqueio) são gravados com criptografia.
                      </Typography>
                    )}
                  </Stack>
                </CardContent>
              </Card>
            </Grid>
          ))}
        </Grid>
      )}

      <Typography variant="h6" sx={{ mb: 0.5 }}>
        Modelos prontos para adicionar ({availablePresets.length})
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        Habilite novos tipos de ativo com um clique. Você também pode complementar com campos extras em Campos personalizados.
      </Typography>

      {availablePresets.length === 0 ? (
        <Alert severity="success" icon={<CheckCircleOutlineIcon />}>
          Todos os modelos de ativo disponíveis já estão habilitados na sua conta.
        </Alert>
      ) : (
        <Grid container spacing={2}>
          {availablePresets.map((preset) => (
            <Grid key={preset.code} size={{ xs: 12, sm: 6, md: 4 }}>
              <Card variant="outlined" sx={{ height: '100%' }}>
                <CardContent sx={{ display: 'flex', flexDirection: 'column', height: '100%', justifyContent: 'space-between', gap: 2 }}>
                  <Stack spacing={1}>
                    <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
                      <Typography variant="subtitle1">{preset.name}</Typography>
                      <Chip size="small" label={preset.code} variant="outlined" />
                    </Stack>
                    <Typography variant="body2" color="text.secondary">
                      {preset.description}
                    </Typography>
                    <Stack direction="row" spacing={0.5} sx={{ flexWrap: 'wrap', gap: 0.5, pt: 0.5 }}>
                      {preset.sampleFields.map((label) => (
                        <Chip key={label} size="small" label={label} />
                      ))}
                    </Stack>
                  </Stack>
                  <Button
                    variant="contained"
                    startIcon={<AddIcon />}
                    disabled={busyCode !== null}
                    onClick={() => handleEnablePreset(preset.code, preset.name)}
                  >
                    {busyCode === preset.code ? 'Habilitando…' : `Habilitar ${preset.name}`}
                  </Button>
                </CardContent>
              </Card>
            </Grid>
          ))}
        </Grid>
      )}

      <Snackbar open={Boolean(toast)} autoHideDuration={3500} onClose={() => setToast(null)} message={toast} />
    </PageContainer>
  );
}
