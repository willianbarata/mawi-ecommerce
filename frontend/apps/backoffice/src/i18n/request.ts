import { applyTerminology, ptBR } from '@mawi/i18n';
import { getRequestConfig } from 'next-intl/server';
import { getTenantBranding } from '@/lib/tenant';

// Locale único (pt-BR). Os termos ("Cliente", "Paciente", "Tutor"...) vêm do perfil + sobrescritas do tenant.
export default getRequestConfig(async () => {
  const { terminology } = await getTenantBranding();
  return {
    locale: 'pt-BR',
    timeZone: 'America/Sao_Paulo',
    messages: applyTerminology(ptBR, terminology),
  };
});
