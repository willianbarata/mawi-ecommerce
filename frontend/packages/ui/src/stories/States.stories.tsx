import type { Meta, StoryObj } from '@storybook/react-vite';
import Button from '@mui/material/Button';
import { EmptyState, ErrorState, ForbiddenState, LoadingSkeleton, ModuleNotEnabledState } from '../components/feedback/States';

const meta: Meta = { title: 'Feedback/Estados de tela' };
export default meta;

export const Vazio: StoryObj = {
  render: () => <EmptyState title="Cadastre seu primeiro produto" description="Os produtos aparecem aqui." action={<Button variant="contained">Novo produto</Button>} />,
};
export const Erro: StoryObj = { render: () => <ErrorState onRetry={() => undefined} /> };
export const SemPermissao: StoryObj = { name: 'Sem permissão', render: () => <ForbiddenState /> };
export const ModuloInativo: StoryObj = { name: 'Módulo não contratado', render: () => <ModuleNotEnabledState /> };
export const Carregando: StoryObj = { render: () => <LoadingSkeleton variant="cards" rows={3} /> };
