'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import FileUploadOutlinedIcon from '@mui/icons-material/FileUploadOutlined';
import { ApiError, okData, uploadFile } from '@mawi/api-client';
import { useTranslations } from 'next-intl';
import { useState } from 'react';

const ACCEPT = 'image/jpeg,image/png,image/webp,image/gif';

interface Props {
  label: string;
  hint?: string;
  value: string | null | undefined;
  onChange: (url: string | null) => void;
  /** `thumb` (200 px) para o ícone da aba; `medium` (600 px) para o logo; `large` (1200 px, prévia larga) para banners. */
  size?: 'large' | 'medium' | 'thumb';
}

const PUBLIC_FILES = '/api/v1/public/files/';

/** A imagem veio de um envio de arquivo (e não de um link colado). */
export const isUploadedImage = (url: string | null | undefined) => Boolean(url?.startsWith(PUBLIC_FILES));

/**
 * Logo, ícone ou banner da loja: envia o arquivo ao storage e guarda o endereço permanente
 * (/api/v1/public/files/{id}). O link assinado do storage não serve: vence em 1 hora.
 */
export function BrandImageField({ label, hint, value, onChange, size = 'medium' }: Props) {
  const t = useTranslations('storeAdmin.brandImage');
  const [uploading, setUploading] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);

  const upload = async (file: File) => {
    setUploading(true);
    setFailure(null);
    try {
      const stored = okData(await uploadFile({ file }, { purpose: 'logo' }));
      if (!stored) throw new Error('upload sem resposta');
      onChange(`${PUBLIC_FILES}${stored.id}?size=${size}`);
    } catch (e) {
      setFailure(e instanceof ApiError ? (e.problem.detail ?? e.message) : t('error'));
    } finally {
      setUploading(false);
    }
  };

  return (
    <Stack spacing={1}>
      <Typography variant="body2" color="text.secondary">{label}</Typography>
      {value && size === 'large' && (
        <Box component="img" src={value} alt={label} sx={{ width: '100%', maxHeight: 160, objectFit: 'cover', borderRadius: 1 }} />
      )}
      <Stack direction="row" spacing={2} sx={{ alignItems: 'center' }}>
        {value && size !== 'large' && (
          <Box component="img" src={value} alt={label} sx={{ width: 72, height: 72, objectFit: 'contain', border: 1, borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper' }} />
        )}
        <Button component="label" variant="outlined" startIcon={<FileUploadOutlinedIcon />} disabled={uploading}>
          {uploading ? t('uploading') : value ? t('replace') : t('upload')}
          <input
            type="file"
            accept={ACCEPT}
            hidden
            aria-label={label}
            onChange={(e) => {
              const file = e.target.files?.[0];
              e.target.value = '';
              if (file) void upload(file);
            }}
          />
        </Button>
        {value && !uploading && (
          <Button color="inherit" startIcon={<DeleteOutlineIcon />} onClick={() => onChange(null)}>{t('remove')}</Button>
        )}
      </Stack>
      {hint && <Typography variant="caption" color="text.secondary">{hint}</Typography>}
      {failure && <Alert severity="error">{failure}</Alert>}
    </Stack>
  );
}
