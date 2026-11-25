'use client';

import { zodResolver } from '@hookform/resolvers/zod';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { ApiError } from '@orbe/api-client';
import { MoneyField, ResponsiveDialog } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { Controller, useForm } from 'react-hook-form';
import { z } from 'zod';

/** Mesmas regras do validador do backend (CreateTemplateItemValidator). */
export const templateItemSchema = z.object({
  name: z.string().trim().min(1, 'Informe o nome.').max(120, 'Use até 120 caracteres.'),
  description: z.string().max(2000, 'Use até 2000 caracteres.').optional(),
  price: z.number().min(0, 'O preço não pode ser negativo.'),
});

export type TemplateItemFormValues = z.infer<typeof templateItemSchema>;

export interface TemplateItemFormProps {
  open: boolean;
  title: string;
  initial?: TemplateItemFormValues;
  onClose: () => void;
  onSubmit: (values: TemplateItemFormValues) => Promise<void>;
}

/** Formulário modelo: validação no cliente + erros de campo vindos do ProblemDetails da API. */
export function TemplateItemForm({ open, title, initial, onClose, onSubmit }: TemplateItemFormProps) {
  const t = useTranslations('common');
  const { control, handleSubmit, setError, formState } = useForm<TemplateItemFormValues>({
    resolver: zodResolver(templateItemSchema),
    defaultValues: initial ?? { name: '', description: '', price: 0 },
    mode: 'onBlur',
  });

  const submit = handleSubmit(async (values) => {
    try {
      await onSubmit(values);
    } catch (error) {
      if (error instanceof ApiError) {
        const fields = error.fieldErrors;
        if (Object.keys(fields).length) {
          Object.entries(fields).forEach(([field, message]) => setError(field as keyof TemplateItemFormValues, { message }));
        } else {
          setError('name', { message: error.message });
        }
        return;
      }
      throw error;
    }
  });

  return (
    <ResponsiveDialog
      open={open}
      title={title}
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>{t('cancel')}</Button>
          <Button variant="contained" onClick={submit} disabled={formState.isSubmitting}>
            {t('save')}
          </Button>
        </>
      }
    >
      <Stack component="form" spacing={2} sx={{ pt: 1 }} onSubmit={submit} noValidate>
        <Controller
          name="name"
          control={control}
          render={({ field, fieldState }) => (
            <TextField {...field} label="Nome" required autoFocus error={!!fieldState.error} helperText={fieldState.error?.message} />
          )}
        />
        <Controller
          name="price"
          control={control}
          render={({ field, fieldState }) => (
            <MoneyField label="Preço" value={field.value} onChange={field.onChange} onBlur={field.onBlur} error={!!fieldState.error} helperText={fieldState.error?.message} />
          )}
        />
        <Controller
          name="description"
          control={control}
          render={({ field, fieldState }) => (
            <TextField {...field} label="Descrição" multiline minRows={2} error={!!fieldState.error} helperText={fieldState.error?.message} />
          )}
        />
        <button type="submit" hidden />
      </Stack>
    </ResponsiveDialog>
  );
}
