'use client';

import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import Grid from '@mui/material/Grid';
import IconButton from '@mui/material/IconButton';
import ImageList from '@mui/material/ImageList';
import ImageListItem from '@mui/material/ImageListItem';
import InputAdornment from '@mui/material/InputAdornment';
import Stack from '@mui/material/Stack';
import TextField, { type TextFieldProps } from '@mui/material/TextField';
import AddPhotoAlternateIcon from '@mui/icons-material/AddPhotoAlternate';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import { ptBR } from '@orbe/i18n';
import {
  formatCep,
  formatCpfCnpj,
  formatMoney,
  formatPhone,
  isValidCep,
  isValidCpfOrCnpj,
  isValidPhone,
  normalizeCnpj,
  normalizePhone,
  onlyDigits,
} from '@orbe/utils';
import { forwardRef, useEffect, useId, useState } from 'react';

type BaseProps = Omit<TextFieldProps, 'value' | 'onChange' | 'type'>;

export interface MoneyFieldProps extends BaseProps {
  /** Valor em reais (number). */
  value: number | null;
  onChange: (value: number) => void;
}

/**
 * Dinheiro digitado da direita para a esquerda, como em maquininhas:
 * "1" → R$ 0,01; "1234" → R$ 12,34. Teclado numérico no celular.
 */
export const MoneyField = forwardRef<HTMLDivElement, MoneyFieldProps>(function MoneyField({ value, onChange, slotProps, ...rest }, ref) {
  const display = formatMoney(value ?? 0);
  return (
    <TextField
      ref={ref}
      {...rest}
      value={display}
      onChange={(e) => {
        const cents = Number(onlyDigits(e.target.value).slice(0, 13) || '0');
        onChange(cents / 100);
      }}
      slotProps={{ ...slotProps, htmlInput: { inputMode: 'numeric', ...(slotProps?.htmlInput as object) } }}
    />
  );
});

export interface QuantityFieldProps extends BaseProps {
  value: number | null;
  onChange: (value: number | null) => void;
  unit?: string;
  /** Casas decimais permitidas (0 para unidades, 3 para kg/m/L). */
  decimals?: 0 | 1 | 2 | 3;
}

export function QuantityField({ value, onChange, unit, decimals = 0, slotProps, ...rest }: QuantityFieldProps) {
  const [text, setText] = useState(value === null ? '' : String(value).replace('.', ','));
  useEffect(() => setText(value === null ? '' : String(value).replace('.', ',')), [value]);
  const pattern = decimals > 0 ? new RegExp(`^\\d*(,\\d{0,${decimals}})?$`) : /^\d*$/;

  return (
    <TextField
      {...rest}
      value={text}
      onChange={(e) => {
        const next = e.target.value.replace('.', ',');
        if (!pattern.test(next)) return;
        setText(next);
        onChange(next === '' || next === ',' ? null : Number(next.replace(',', '.')));
      }}
      slotProps={{
        ...slotProps,
        input: unit ? { endAdornment: <InputAdornment position="end">{unit}</InputAdornment> } : undefined,
        htmlInput: { inputMode: decimals > 0 ? 'decimal' : 'numeric' },
      }}
    />
  );
}

interface MaskedFieldProps extends BaseProps {
  value: string;
  /** Recebe o valor normalizado (só dígitos/letras). */
  onChange: (value: string) => void;
  /** Valida ao sair do campo (docs/50 §4, item 4). */
  validateOnBlur?: boolean;
}

function useBlurValidation(value: string, isValid: (v: string) => boolean, message: string, enabled: boolean) {
  const [touched, setTouched] = useState(false);
  const invalid = enabled && touched && value.length > 0 && !isValid(value);
  return { invalid, message: invalid ? message : undefined, onBlur: () => setTouched(true) };
}

export function CpfCnpjField({ value, onChange, validateOnBlur = true, helperText, error, ...rest }: MaskedFieldProps) {
  const v = useBlurValidation(value, isValidCpfOrCnpj, ptBR.validation.cpfCnpj, validateOnBlur);
  return (
    <TextField
      label="CPF/CNPJ"
      {...rest}
      value={formatCpfCnpj(value)}
      onChange={(e) => onChange(normalizeCnpj(e.target.value).slice(0, 14))}
      onBlur={v.onBlur}
      error={error ?? v.invalid}
      helperText={v.message ?? helperText}
      autoComplete="off"
    />
  );
}

export function PhoneField({ value, onChange, validateOnBlur = true, helperText, error, ...rest }: MaskedFieldProps) {
  const v = useBlurValidation(value, isValidPhone, ptBR.validation.phone, validateOnBlur);
  return (
    <TextField
      label="Celular (WhatsApp)"
      {...rest}
      value={formatPhone(value)}
      onChange={(e) => onChange(normalizePhone(e.target.value).slice(0, 11))}
      onBlur={v.onBlur}
      error={error ?? v.invalid}
      helperText={v.message ?? helperText}
      type="tel"
      autoComplete="tel-national"
      slotProps={{ htmlInput: { inputMode: 'tel' } }}
    />
  );
}

export interface AddressLookup {
  street: string;
  district: string;
  city: string;
  state: string;
  cityIbgeCode?: string;
}

export interface CepFieldProps extends MaskedFieldProps {
  /** Busca do endereço (ex.: chamada ao backend que consulta ViaCEP/BrasilAPI). */
  lookup?: (cep: string) => Promise<AddressLookup | null>;
  onAddressFound?: (address: AddressLookup) => void;
}

/** CEP que preenche o endereço automaticamente ao completar 8 dígitos. */
export function CepField({ value, onChange, lookup, onAddressFound, validateOnBlur = true, helperText, error, ...rest }: CepFieldProps) {
  const v = useBlurValidation(value, isValidCep, ptBR.validation.cep, validateOnBlur);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (!lookup || !isValidCep(value)) return;
    let cancelled = false;
    setLoading(true);
    lookup(value)
      .then((address) => {
        if (!cancelled && address) onAddressFound?.(address);
      })
      .finally(() => !cancelled && setLoading(false));
    return () => {
      cancelled = true;
    };
  }, [value, lookup, onAddressFound]);

  return (
    <TextField
      label="CEP"
      {...rest}
      value={formatCep(value)}
      onChange={(e) => onChange(onlyDigits(e.target.value).slice(0, 8))}
      onBlur={v.onBlur}
      error={error ?? v.invalid}
      helperText={v.message ?? helperText}
      autoComplete="postal-code"
      slotProps={{
        htmlInput: { inputMode: 'numeric' },
        input: loading ? { endAdornment: <InputAdornment position="end"><CircularProgress size={20} /></InputAdornment> } : undefined,
      }}
    />
  );
}

export interface AddressValue {
  zipCode: string;
  street: string;
  number: string;
  complement: string;
  district: string;
  city: string;
  state: string;
  reference: string;
}

export const emptyAddress: AddressValue = { zipCode: '', street: '', number: '', complement: '', district: '', city: '', state: '', reference: '' };

/** Formulário de endereço completo (uma coluna no celular). */
export function AddressForm({ value, onChange, lookup }: { value: AddressValue; onChange: (v: AddressValue) => void; lookup?: CepFieldProps['lookup'] }) {
  const set = (patch: Partial<AddressValue>) => onChange({ ...value, ...patch });
  return (
    <Grid container spacing={2}>
      <Grid size={{ xs: 12, sm: 4 }}>
        <CepField value={value.zipCode} onChange={(zipCode) => set({ zipCode })} lookup={lookup} onAddressFound={(a) => set({ ...a, zipCode: value.zipCode })} required />
      </Grid>
      <Grid size={{ xs: 12, sm: 8 }}>
        <TextField label="Rua" value={value.street} onChange={(e) => set({ street: e.target.value })} required autoComplete="address-line1" />
      </Grid>
      <Grid size={{ xs: 5, sm: 3 }}>
        <TextField label="Número" value={value.number} onChange={(e) => set({ number: e.target.value })} required />
      </Grid>
      <Grid size={{ xs: 7, sm: 9 }}>
        <TextField label="Complemento" value={value.complement} onChange={(e) => set({ complement: e.target.value })} autoComplete="address-line2" />
      </Grid>
      <Grid size={{ xs: 12, sm: 5 }}>
        <TextField label="Bairro" value={value.district} onChange={(e) => set({ district: e.target.value })} required />
      </Grid>
      <Grid size={{ xs: 9, sm: 5 }}>
        <TextField label="Cidade" value={value.city} onChange={(e) => set({ city: e.target.value })} required autoComplete="address-level2" />
      </Grid>
      <Grid size={{ xs: 3, sm: 2 }}>
        <TextField label="UF" value={value.state} onChange={(e) => set({ state: e.target.value.toUpperCase().slice(0, 2) })} required />
      </Grid>
      <Grid size={12}>
        <TextField label="Ponto de referência" value={value.reference} onChange={(e) => set({ reference: e.target.value })} />
      </Grid>
    </Grid>
  );
}

/** Data nativa (abre o seletor do sistema no celular). Valor em ISO "AAAA-MM-DD". */
export function DateField({ value, onChange, ...rest }: Omit<BaseProps, 'onChange'> & { value: string; onChange: (value: string) => void }) {
  return <TextField {...rest} type="date" value={value} onChange={(e) => onChange(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />;
}

export interface ImageUploaderProps {
  images: { id: string; url: string }[];
  onAdd: (files: File[]) => void;
  onRemove: (id: string) => void;
  max?: number;
  label?: string;
}

/** Envio de imagens pela galeria ou câmera do celular; o upload real usa URL pré-assinada (docs/20 §20.12). */
export function ImageUploader({ images, onAdd, onRemove, max = 10, label = 'Adicionar fotos' }: ImageUploaderProps) {
  const inputId = useId();
  return (
    <Stack spacing={1}>
      {images.length > 0 && (
        <ImageList cols={3} gap={8} sx={{ m: 0 }}>
          {images.map((img) => (
            <ImageListItem key={img.id} sx={{ position: 'relative', aspectRatio: '1', overflow: 'hidden', borderRadius: 1 }}>
              <img src={img.url} alt="" loading="lazy" style={{ objectFit: 'cover', width: '100%', height: '100%' }} />
              <IconButton
                aria-label={ptBR.common.delete}
                onClick={() => onRemove(img.id)}
                size="small"
                sx={{ position: 'absolute', top: 4, right: 4, bgcolor: 'background.paper' }}
              >
                <DeleteOutlineIcon fontSize="small" />
              </IconButton>
            </ImageListItem>
          ))}
        </ImageList>
      )}
      {images.length < max && (
        <Button component="label" htmlFor={inputId} variant="outlined" startIcon={<AddPhotoAlternateIcon />}>
          {label}
          <input
            id={inputId}
            hidden
            type="file"
            accept="image/*"
            multiple
            onChange={(e) => {
              const files = Array.from(e.target.files ?? []).slice(0, max - images.length);
              if (files.length) onAdd(files);
              e.target.value = '';
            }}
          />
        </Button>
      )}
    </Stack>
  );
}
