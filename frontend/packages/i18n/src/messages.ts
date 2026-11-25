/**
 * Mensagens pt-BR da plataforma. Chaves aninhadas por área; `{term.customer}` é trocado pela
 * terminologia do perfil. Nenhum texto fixo em componentes (docs/50 §10).
 */
export const ptBR = {
  common: {
    save: 'Salvar',
    cancel: 'Cancelar',
    delete: 'Excluir',
    edit: 'Editar',
    create: 'Criar',
    search: 'Buscar',
    filters: 'Filtros',
    clearFilters: 'Limpar filtros',
    loading: 'Carregando…',
    tryAgain: 'Tentar de novo',
    back: 'Voltar',
    more: 'Mais',
    undo: 'Desfazer',
    yes: 'Sim',
    no: 'Não',
    confirm: 'Confirmar',
    close: 'Fechar',
    required: 'Obrigatório',
    actions: 'Ações',
  },
  states: {
    emptyTitle: 'Nada por aqui ainda',
    errorTitle: 'Não foi possível carregar',
    errorDescription: 'Verifique sua conexão e tente de novo.',
    forbiddenTitle: 'Você não tem permissão para ver isto',
    forbiddenDescription: 'Peça acesso ao responsável pela conta.',
    moduleTitle: 'Este módulo não está ativo',
    moduleDescription: 'Conheça o módulo e ative quando quiser.',
    offline: 'Você está sem internet. As alterações serão enviadas quando a conexão voltar.',
    syncing: 'Sincronizando…',
  },
  validation: {
    required: 'Preencha este campo.',
    cpf: 'CPF inválido.',
    cnpj: 'CNPJ inválido.',
    cpfCnpj: 'CPF ou CNPJ inválido.',
    cep: 'CEP inválido.',
    phone: 'Telefone inválido.',
    email: 'E-mail inválido.',
    min: 'O valor mínimo é {min}.',
    maxLength: 'Use até {max} caracteres.',
  },
  nav: {
    home: 'Início',
    sales: 'Vendas',
    catalog: '{term.products}',
    customers: '{term.customers}',
    schedule: '{term.appointments}',
    serviceOrders: '{term.serviceOrders}',
    finance: 'Financeiro',
    reports: 'Relatórios',
    settings: 'Configurações',
  },
} as const;

export type Messages = typeof ptBR;
