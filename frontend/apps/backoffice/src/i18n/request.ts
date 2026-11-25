import { applyTerminology, ptBR, resolveTerminology } from '@orbe/i18n';
import { getRequestConfig } from 'next-intl/server';

// Locale único (pt-BR). A terminologia virá do perfil do tenant (GET /me/context) a partir da F1.
export default getRequestConfig(async () => ({
  locale: 'pt-BR',
  timeZone: 'America/Sao_Paulo',
  messages: applyTerminology(ptBR, resolveTerminology(undefined)),
}));
