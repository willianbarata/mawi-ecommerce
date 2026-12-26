// @vitest-environment jsdom
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@mawi/api-client';
import { createElement } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { BrandImageField, isUploadedImage } from './BrandImageField';

const api = vi.hoisted(() => ({ upload: vi.fn() }));
vi.mock('@mawi/api-client', async (original) => ({ ...(await original<typeof import('@mawi/api-client')>()), uploadFile: api.upload }));
vi.mock('next-intl', () => ({ useTranslations: () => (key: string) => key }));

const photo = new File(['x'], 'banner.png', { type: 'image/png' });
const field = (onChange: (url: string | null) => void, value: string | null = null) =>
  render(createElement(BrandImageField, { label: 'Imagem', size: 'large', value, onChange }));

beforeEach(() => vi.clearAllMocks());
afterEach(cleanup);

describe('BrandImageField no banner', () => {
  it('envia o arquivo e devolve o endereço permanente no tamanho grande', async () => {
    const onChange = vi.fn();
    api.upload.mockResolvedValue({ status: 201, data: { id: 'f1' }, headers: new Headers() });
    field(onChange);
    await userEvent.upload(screen.getByLabelText('Imagem'), photo);
    await waitFor(() => expect(onChange).toHaveBeenCalledWith('/api/v1/public/files/f1?size=large'));
  });

  it('falha no envio mostra o erro e mantém a imagem anterior', async () => {
    const onChange = vi.fn();
    api.upload.mockRejectedValue(new ApiError(400, { status: 400, detail: 'Arquivo muito grande.' }));
    field(onChange, 'https://exemplo.com/a.jpg');
    await userEvent.upload(screen.getByLabelText('Imagem', { selector: 'input' }), photo);
    expect(await screen.findByText('Arquivo muito grande.')).toBeTruthy();
    expect(onChange).not.toHaveBeenCalled();
  });

  it('distingue arquivo enviado de link colado', () => {
    expect(isUploadedImage('/api/v1/public/files/f1?size=large')).toBe(true);
    expect(isUploadedImage('https://exemplo.com/a.jpg')).toBe(false);
    expect(isUploadedImage(null)).toBe(false);
  });
});
