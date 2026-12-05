export default {
  // The page before the app runs, written in at build time (src/i18n/shell.ts):
  // the tab's title, the link preview, the name on a phone's home screen.
  meta: {
    title: 'Promoções',
    description: 'Confira as promoções da semana e monte seu pedido para retirada ou entrega.',
    appDescription: 'Vitrine de promoções com pedido por WhatsApp.',
  },

  common: {
    apply: 'Aplicar',
    back: 'Voltar',
    cancel: 'Cancelar',
    confirm: 'Confirmar',
    loading: 'Carregando...',
    remove: 'Remover',
    save: 'Salvar',
    saving: 'Salvando...',
    select: 'Selecione',
    total: 'Total',
  },

  nav: {
    home: 'Principal',
    menu: 'Menu',
    cart: 'Carrinho de Compras',
    cartCountOne: '1 item no carrinho',
    cartCount: '{count} itens no carrinho',
    contact: 'Contato',
    login: 'Login',
    admin: 'Administração',
    insights: 'Insights',
    settings: 'Configurações',
    nightMode: 'Modo noturno',
    toNight: 'Mudar para o modo noturno',
    toDay: 'Mudar para o modo diurno',
  },

  home: {
    loading: 'Carregando produtos...',
    loadingMore: 'Carregando mais...',

    // A primeira tela. As promessas são montadas a partir de store_settings,
    // então uma loja que não entrega nunca promete entrega.
    heroTitle: 'Promoções da semana',
    heroSubtitle: 'Peça pelo WhatsApp e retire hoje, ou receba em casa.',
    promisesLabel: 'O que esta loja oferece',
    promisePickup: 'Retirada no local',
    promiseDelivery: 'Entrega em casa',
    promiseDeliveryCity: 'Entrega em {city}',
    promiseDeliveryCities: 'Entrega em {count} cidades',
    promiseFreeDelivery: 'Entrega grátis',
    promiseMinOrder: 'Pedido mínimo {amount}',

    // Contagem de resultados. O total vem da API; o "terminam esta semana" só
    // aparece quando a lista inteira já foi carregada e pode ser contada.
    countOne: '1 promoção',
    count: '{count} promoções',
    countEndingSoonOne: '1 termina esta semana',
    countEndingSoon: '{count} terminam esta semana',

    // Estados da lista quando não há grade para mostrar. "Vazia" e "falhou"
    // precisam de textos diferentes: para o cliente, "a loja está sem ofertas"
    // e "o servidor não respondeu" pedem atitudes diferentes — esperar ou
    // tentar de novo. A falha nunca mostra a mensagem técnica do erro.
    emptyTitle: 'Nenhuma promoção no ar agora',
    emptyHint: 'Novas ofertas aparecem aqui assim que forem publicadas.',
    errorTitle: 'Não foi possível carregar as promoções',
    errorHint: 'Verifique sua conexão e tente de novo.',
    loadMoreFailed: 'Não foi possível carregar mais promoções.',
    retry: 'Tentar de novo',
  },

  product: {
    add: 'Adicionar',
    imageAlt: 'Imagem de {name}',

    // Só a data final. A de início não decide nada para quem está olhando:
    // a promoção está no ar, e o que importa é até quando.
    validity: 'Válida até {to}',
    saved: 'economize {amount}',
    requiresPrescription: 'Requer receita',

    // Countdown carried by a promotion in its final week. daysLeft is only ever
    // reached with two days or more, so it needs no singular form.
    endingToday: 'Último dia',
    endingTomorrow: 'Termina amanhã',
    daysLeft: 'Faltam {count} dias',
  },

  filters: {
    search: 'Buscar',
    searchPlaceholder: 'Nome do produto',
    category: 'Categoria',
    allCategories: 'Todas',
    minPrice: 'Preço mín.',
    maxPrice: 'Preço máx.',
    sort: 'Ordenar',
    more: 'Mais filtros',
    clear: 'Limpar',
    noResults: 'Nenhuma promoção encontrada com esses filtros.',
    sortOption: {
      endingSoon: 'Terminando',
      priceAsc: 'Menor preço',
      priceDesc: 'Maior preço',
      newest: 'Mais recentes',
      name: 'Nome',
    },
  },

  cart: {
    title: 'Meu Carrinho',
    empty: 'Seu carrinho está vazio.',
    backToStore: 'Voltar para a loja',
    summary: 'Resumo',
    fulfillment: 'Tipo de entrega',
    pickup: 'Retirada no local',
    delivery: 'Entrega',
    minimumForDelivery: 'Pedido mínimo para entrega: {amount}',
    products: 'Produtos',
    deliveryFee: 'Entrega',
    continue: 'Continuar',
    increase: 'Aumentar quantidade',
    decrease: 'Diminuir quantidade',
    prescriptionNotice:
      'Há itens que exigem receita. Tenha a receita em mãos na retirada ou na entrega.',
  },

  // O modelo nomeia estes campos de forma genérica — businessNumber guarda um
  // CNPJ aqui e um NZBN na Nova Zelândia. É aqui, na tradução, que o termo do
  // mercado aparece.
  footer: {
    businessNumber: 'CNPJ {value}',
    technicalManager: 'Farmacêutico(a) responsável: {name}',
    technicalManagerLicensed: 'Farmacêutico(a) responsável: {name} — {license}',
  },

  checkout: {
    title: 'Pagamento',
    paymentMethod: 'Forma de Pagamento',
    onDelivery: 'Na entrega',
    pix: 'Pix',
    creditCard: 'Cartão de Crédito',
    debitCard: 'Cartão de Débito',
    cash: 'Dinheiro',
    changeFor: 'Troco para quanto?',
    afterHoursNotice: 'Pedidos para entrega após as 18 horas serão realizadas no próximo dia.',
    customerData: 'Dados do Cliente',
    fullName: 'Nome completo',
    fullNamePlaceholder: 'Digite seu nome completo',
    taxId: 'CPF',
    taxIdPlaceholder: '000.000.000-00',
    deliveryAddress: 'Endereço de Entrega',
    street: 'Rua',
    number: 'Número',
    neighborhood: 'Bairro',
    postalCode: 'CEP',
    complement: 'Complemento',
    city: 'Cidade',
    paymentInvalid: 'Selecione corretamente a forma de pagamento.',
    orderSummary: 'Resumo do Pedido',
    confirmOrder: 'Confirmar Pedido',
    confirmBody:
      'Deseja confirmar o envio do pedido? (Confirme e envie a mensagem do WhatsApp que aparecerá)',
    nameInvalid: 'Informe um nome válido',
    taxIdInvalid: 'CPF inválido',
    cityNotServed: 'Não entregamos nesta cidade.',
    unavailable: 'Esta loja não tem WhatsApp configurado. Fale com o lojista.',
  },

  contact: {
    title: 'Contato',
    phone: 'Telefone',
    whatsapp: 'Falar no WhatsApp',
    whatsappGreeting: 'Olá, gostaria de mais informações',
    email: 'E-mail',
    address: 'Endereço',
    viewOnMap: '(Ver no mapa)',
    openingHours: 'Horário de funcionamento',
    status: 'Status',
    open: 'Aberto agora',
    closed: 'Fechado agora',
    closedAllDay: 'Fechado',
    noHours: 'Horários não informados.',
    holiday: 'Feriado ({name})',
    notProvided: 'Não informado',
    social: 'Redes sociais',
  },

  weekday: {
    1: 'Segunda',
    2: 'Terça',
    3: 'Quarta',
    4: 'Quinta',
    5: 'Sexta',
    6: 'Sábado',
    7: 'Domingo',
  },

  // A página "Sobre e Privacidade" (views/AboutView.vue), com o link do rodapé.
  about: {
    link: 'Sobre e Privacidade',
    title: 'Sobre e Privacidade',
    shopTitle: 'Sobre a loja',
    businessNumber: 'CNPJ',
    technicalManager: 'Farmacêutico(a) responsável',
    howTitle: 'Como comprar',
    steps: {
      choose: 'Escolha as promoções e adicione ao carrinho.',
      fulfilBoth: 'No carrinho, escolha entre retirar no local ou receber em casa.',
      fulfilPickup: 'No carrinho, confira os itens: a retirada é no local.',
      fulfilDelivery: 'No carrinho, confira os itens: a entrega é feita no seu endereço.',
      details: 'Informe seu nome e a forma de pagamento — e o endereço, se for entrega.',
      send: 'Confirme: o pedido segue pronto para a loja pelo WhatsApp, e o restante é combinado por lá.',
    },
  },

  privacy: {
    title: 'Privacidade',
    intro:
      'Esta loja foi construída para funcionar sem guardar dados pessoais de quem compra. Esta página descreve exatamente o que acontece com o que você digita.',
    browserTitle: 'O que fica apenas no seu navegador',
    browserBody:
      'Nome, telefone, CPF, CEP e endereço ficam somente neste dispositivo e na mensagem que você envia pelo WhatsApp. Nada disso é enviado ou armazenado no servidor da loja — não existe nem sequer um campo para esses dados no banco de dados.',
    serverTitle: 'O que a loja registra',
    serverBody:
      'Itens, quantidades, valores, tipo de entrega e a cidade de entrega, para que o lojista tenha histórico de vendas. Nenhum desses registros identifica você.',
    analyticsTitle: 'Medição de uso',
    analyticsBody:
      'Contamos ações anônimas — visualização de promoção, adição ao carrinho, início de checkout, clique no WhatsApp — usando uma chave aleatória guardada apenas na aba aberta, que desaparece quando você fecha o navegador. Não usamos cookies de rastreamento e não gravamos endereço IP.',
    cartTitle: 'Carrinho',
    cartBody: 'O carrinho é guardado neste navegador por 24 horas e depois descartado.',
    themeTitle: 'Modo noturno',
    themeBody:
      'Se você alternar entre os modos diurno e noturno, a escolha fica num cookie chamado "storefront_theme" neste navegador, por até 400 dias desde a última visita. Ele guarda só a palavra "light" ou "dark", não identifica você e só é lido por este site. Enquanto você não escolhe, nenhum cookie é criado.',
    contactTitle: 'Dúvidas',
    contactBody: 'Fale com a loja pelos contatos desta página.',
  },

  auth: {
    title: 'Acesso administrativo',
    username: 'Usuário',
    password: 'Senha',
    signIn: 'Entrar',
    signingIn: 'Entrando...',
    failed: 'Usuário ou senha incorretos.',
    tooManyAttempts: 'Muitas tentativas. Tente novamente em alguns minutos.',
    unavailable: 'Não foi possível entrar. Tente novamente.',
  },

  admin: {
    title: 'Administração de Promoções',
    settingsTitle: 'Configurações da loja',
    settingsIntro:
      'Tudo nesta tela era código antes: nome, cores, contato, moeda, taxas e horários. Alterar aqui muda a loja sem novo deploy.',
    identity: 'Identidade',
    location: 'Localização',
    contact: 'Contato',
    commerce: 'Comercial',
    checkoutFields: 'Checkout',
    operation: 'Operação',
    storeName: 'Nome da loja',
    tagline: 'Slogan',
    logoUrl: 'URL do logotipo',
    heroImageUrl: 'URL da imagem do topo',
    heroImageFormat: 'Comece com / ou com https://',
    heroImageHint:
      'Envie uma imagem, ou escreva um caminho deste site, como /topo.jpg, ou um endereço https completo. Em branco, o topo mostra uma imagem provisória.',
    heroImageUpload: 'Enviar imagem',
    heroImageUploading: 'Enviando…',
    heroImageUploaded: 'Imagem enviada. Salve para usá-la no topo.',
    heroImagePreview: 'Prévia da imagem do topo',
    primaryColor: 'Cor primária',
    secondaryColor: 'Cor secundária',
    address: 'Endereço',
    city: 'Cidade',
    countryCode: 'País (2 letras)',
    timeZone: 'Fuso horário',
    mapQuery: 'Busca no mapa',
    phone: 'Telefone',
    whatsAppNumber: 'WhatsApp (apenas dígitos, com DDI)',
    whatsAppManaged:
      'Definido por Store__WhatsAppNumber no ambiente; a edição aqui não tem efeito enquanto a variável estiver definida.',
    email: 'E-mail',
    instagramUrl: 'Instagram',
    facebookUrl: 'Facebook',
    currency: 'Moeda',
    locale: 'Idioma',
    deliveryEnabled: 'Aceita entrega',
    pickupEnabled: 'Aceita retirada',
    deliveryFee: 'Taxa de entrega',
    minDeliveryTotal: 'Mínimo para entrega',
    deliveryCities: 'Cidades atendidas (uma por linha)',
    collectTaxId: 'Pedir CPF no checkout',
    collectPostalCode: 'Pedir CEP no checkout',
    openingHours: 'Horário de funcionamento',
    addRange: 'Adicionar horário',
    opensAt: 'Abertura ({day})',
    closesAt: 'Fechamento ({day})',
    businessNumber: 'CNPJ',
    technicalManagerName: 'Farmacêutico(a) responsável',
    technicalManagerLicense: 'CRF',
    footerText: 'Texto do rodapé',
    saved: 'Configurações salvas.',
    saveFailed: 'Não foi possível salvar as configurações.',

    logout: 'Sair',
    newPromotion: 'Nova Promoção',
    editPromotion: 'Editar promoção #{id}',
    promotionName: 'Nome',
    category: 'Categoria',
    price: 'Preço',
    priceBefore: 'Preço antes',
    dateStart: 'Início',
    dateEnd: 'Fim',
    image: 'Imagem',
    imageHint: 'JPEG, PNG ou WebP, até {max} MB.',
    imageTooLarge: 'A imagem tem {size} MB; o limite é {max} MB. Escolha uma menor.',
    replaceImage: 'Trocar imagem',
    keepCurrentImage: 'Manter a atual',
    replaceImageHelp: 'Opcional, até {max} MB. Só esta promoção passa a usar a nova imagem.',
    replaceImagePending: 'A nova imagem será salva junto com as alterações.',
    imageMissingHint:
      'A imagem desta promoção sumiu do armazenamento. Envie o arquivo de novo para restaurá-la.',
    publish: 'Publicada',
    requiresPrescription: 'Requer receita',
    savePromotion: 'Salvar promoção',
    formInvalid: 'Preencha todos os campos corretamente. O preço deve ser menor que o preço antes.',
    registered: 'Promoções Cadastradas',

    // Divulgação. A mensagem é montada com estas linhas e aberta no WhatsApp
    // sem destinatário, para o lojista escolher o contato, grupo ou lista.
    broadcastEndingSoon: 'Divulgar {count} que terminam',
    broadcastHeading: 'Promoções terminando em {store}:',
    broadcastLine: '• {name} — {price} ({deadline})',
    broadcastLineDiscounted: 'de {was} por {now}, −{percent}%',

    validity: 'Vigência',
    status: 'Status',
    statusLabel: {
      Draft: 'Rascunho',
      Scheduled: 'Agendada',
      Active: 'Ativa',
      Expired: 'Expirada',
      Archived: 'Arquivada',
    },
    edit: 'Editar',
    duplicate: 'Duplicar',
    archive: 'Arquivar',
    noPromotions: 'Nenhuma promoção cadastrada',
    noImage: 'sem imagem',
    reactivatedFrom: 'reativada de #{id}',
    missingImages:
      '{count} promoção(ões) apontam para uma imagem que não está mais no armazenamento. Edite cada uma e use "Trocar imagem" para corrigir.',
    archivedTitle: 'Arquivadas',
    refresh: 'Atualizar',
    archivedIntro:
      'Promoções encerradas mantêm a imagem. Reativar cria uma nova promoção com a mesma arte e uma nova vigência, sem precisar subir a imagem de novo.',
    archivedAt: 'Arquivada em',
    reactivate: 'Reativar',
    noArchived: 'Nenhuma promoção arquivada',
    newDateStart: 'Nova data inicial',
    newDateEnd: 'Nova data final',
    windowRequired: 'Informe a vigência antes de reativar ou duplicar.',
    categoriesTitle: 'Categorias',
    categoriesIntro:
      'As categorias iniciais são de farmácia. Uma loja de outro tipo define as suas aqui, sem alterar código.',
    newCategory: 'Nova categoria',
    add: 'Adicionar',
    rename: 'Renomear',
    deleteCategory: 'Excluir',
    confirmDeleteCategory: 'Excluir a categoria "{name}"?',
    noCategories: 'Nenhuma categoria cadastrada',
  },

  insights: {
    title: 'Insights',
    back: 'Voltar para promoções',
    from: 'De',
    to: 'Até',
    apply: 'Aplicar',
    alertsTitle: 'Alertas operacionais',
    funnelTitle: 'Funil',
    funnelIntro:
      'Visitas em cada etapa — não ações, então quem adiciona o mesmo item três vezes conta uma. Antes disso não havia visibilidade alguma: o pedido existia só como mensagem no celular.',
    funnelCaveat:
      'Uma visita que vê duas promoções conta duas vezes em "viram promoção", e quem volta em outro dia conta nos dois — a chave de sessão morre com a aba, o que é justamente o que permite medir sem identificar ninguém.',
    funnel: {
      views: 'Viram promoção',
      addToCart: 'Adicionaram ao carrinho',
      checkout: 'Iniciaram checkout',
      whatsApp: 'Foram ao WhatsApp',
      orders: 'Pedidos registrados',
    },
    salesTitle: 'Vendas',
    salesIntro:
      'Pedidos registrados sem nenhum dado pessoal — só itens, valores e tipo de entrega.',
    orders: 'Pedidos',
    revenue: 'Receita',
    averageOrder: 'Ticket médio',
    pickupDelivery: 'Retirada / Entrega',
    performanceTitle: 'Desempenho por promoção',
    performanceIntro:
      'Muita visita com conversão baixa é o sinal que vale agir: o item é procurado, mas algo — preço ou foto — está impedindo. "Visitas" e "puseram no carrinho" contam visitas distintas, então a conversão compara coisas equivalentes; "qtd. vendida" conta unidades.',
    columns: {
      promotion: 'Promoção',
      views: 'Visitas',
      addToCart: 'Puseram no carrinho',
      conversion: 'Conversão',
      quantity: 'Qtd. vendida',
      revenue: 'Receita',
    },
    reactivated: 'reativada',
    noData: 'Sem dados no período',
    exportTitle: 'Exportar',
    exportIntro: 'CSV do período selecionado, para análise fora do sistema.',
    downloading: 'Baixando...',
    // One per dataset ExportService lists (backend/Services/ExportService.cs).
    datasets: {
      promotions: 'Promoções',
      'promotion-performance': 'Desempenho por promoção',
      'funnel-daily': 'Funil por dia',
      orders: 'Pedidos',
      'order-items': 'Itens dos pedidos',
      'audit-log': 'Histórico de alterações',
    },
  },

  // Fallbacks for when the API has no message of its own to show: it answered
  // with something that is not one, or did not answer at all.
  errors: {
    loadSettings: 'Não foi possível carregar as configurações da loja.',
    loadPromotions: 'Erro ao carregar promoções',
    loadArchived: 'Erro ao carregar promoções arquivadas',
    savePromotion: 'Erro ao salvar promoção',
    updatePromotion: 'Erro ao atualizar promoção',
    replaceImage: 'Erro ao trocar a imagem',
    uploadImage: 'Erro ao enviar a imagem',
    archivePromotion: 'Erro ao arquivar promoção',
    reactivatePromotion: 'Erro ao reativar promoção',
    duplicatePromotion: 'Erro ao duplicar promoção',
    loadInsights: 'Erro ao carregar os insights.',
    exportDataset: 'Erro ao exportar {dataset}.',
  },

  demo: {
    credentialsTitle: 'Conta de demonstração',
    credentialsHint:
      'Esta é uma demonstração pública: tudo o que você alterar volta ao original a cada poucas horas.',
    useCredentials: 'Entrar com a conta de demonstração',
    handoffTitle: 'Pedido registrado (demonstração)',
    handoffIntro:
      'Na loja real, esta mensagem abre no WhatsApp, endereçada à farmácia. A demonstração a mostra aqui e não envia nada.',
    close: 'Fechar',
  },
} as const
