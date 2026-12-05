# Changelog

Formato baseado em [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/).

## [Não lançado]

### Defeitos achados pelos testes de ponta a ponta do portfólio

- **O carrinho fica vazio depois do pedido.** `clearCart()` esvaziava só a
  memória: a cópia no `localStorage` ficava, e o carrinho a recarregava ao
  abrir. O pedido recém-enviado voltava, pronto para ser mandado de novo, por
  até 24 horas. Agora a cópia salva também é apagada.
- **Feriado de outra região não fecha a loja.** A página de contato tratava
  todo feriado do país como dia fechado, os regionais inclusive. A Nova
  Zelândia tem 11 aniversários de província por ano; no da Westland, uma loja
  em Wellington aparecia "Fechado" o dia inteiro. Só os feriados nacionais
  (`global`, no Nager.Date) contam agora: as configurações da loja não dizem
  em que região ela fica.
- **O status das ofertas no idioma da loja.** "Ativa", "Agendada", "Rascunho",
  "Expirada" e "Arquivada" vinham de uma tabela fixa em português
  (`STATUS_LABELS`), fora do vue-i18n, e o admin em inglês mostrava a coluna
  Status em português. Agora são as chaves `admin.statusLabel.*`.
- **O admin continua logado depois de recarregar a página.** Só a guarda das
  rotas do admin restaurava a sessão. Na vitrine, a barra oferecia "Entrar" a
  um admin com o cookie de refresh ainda válido, e o link levava a outro
  login, num endpoint com limite de tentativas. A inicialização agora restaura
  a sessão quando este navegador tinha uma: um sinal no `localStorage`
  (`auth-session`), nunca o token. O visitante anônimo não faz chamada
  nenhuma. Pedidos de refresh simultâneos dividem uma única troca, porque o
  token rotaciona e uma segunda troca do mesmo cookie seria recusada.
- **As listas que o admin edita não vêm de cache.** `GET /item-promotions/all`,
  a tabela de ofertas, era uma leitura cacheável (15 s no navegador, 45 s na
  borda). Reaberta logo depois de arquivar, a tela mostrava a oferta de volta,
  ainda "Ativa". Ela saiu do `[EdgeCacheable]` e responde `no-store`. As
  categorias do admin vêm de `GET /categories` (só admin, `no-store`): uma
  categoria recém-criada faltava na lista e no select da oferta.
- **A busca ignora maiúsculas em qualquer banco.** O MySQL já ignorava, pela
  collation, mas o EF Core InMemory do perfil Portfolio compara letra a letra:
  "vitamin" não achava nada, e "Vitamin" achava duas ofertas. O filtro compara
  em minúsculas agora; no MySQL nada muda, acentos inclusive.

### Imagens inteiras na vitrine: o topo e as promoções

- **As fotos das promoções aparecem inteiras** (`contain`) no quadrado do card.
  Antes eram cortadas para preencher (`cover`): a primeira enviada em produção,
  de 1774 × 887, perdia as duas pontas. A sobra fica na cor do card, e os cards
  continuam todos da mesma altura. O mesmo vale para as miniaturas do carrinho.
- **A prévia da imagem do topo no admin** usa o mesmo espaço 20:9 e o mesmo
  `contain` da vitrine: o que o admin vê é o que o visitante vê.
- **O espaço da imagem ao lado do título ficou largo:** 2,5 vezes a largura e
  1,5 vez a altura de antes, em proporção 20:9. São 27,5 × 12,4 rem a partir de
  768px e 10 × 4,5 rem no celular, nunca mais que cerca de 40% da tela.
- **A imagem aparece inteira** (`contain`). Antes o espaço era 4:3 e cortava
  (`cover`): de uma arte larga como a da FarmaVilmo (3,4:1) sobrava só o meio do
  nome. O que o espaço tem a mais fica na cor da faixa.
- A primeira oferta continua pelo menos metade visível sem rolar: 69% num
  iPhone 14, 70% em 1280×720.

### Imagens num bucket R2 com jurisdição

- **`R2_JURISDICTION`** (`eu`, `fedramp` ou `us`) no `.env` da VPS, para um
  bucket criado numa jurisdição do R2. Um bucket assim só responde no endereço
  dela (`<id>.us.r2.cloudflarestorage.com`), e o compose montava sempre o
  endereço padrão. O R2 respondia *Access Denied* a todo envio de imagem, e o
  admin via só "Erro ao enviar a imagem", com chaves, bucket e domínio certos.
  O bucket de backup declara a dele à parte, em `BACKUP_R2_JURISDICTION`: os
  dois buckets são criados separadamente, e um pode ter jurisdição sem o outro.
- **`R2_ACCOUNT_ID`** leva só os 32 caracteres do ID. A tela do token do R2 mostra
  a URL do endpoint ao lado das chaves, e com a URL inteira o endereço saía
  dobrado (`https://https://…`).

### O ícone da farmácia

- **A aba do navegador e a tela inicial do celular** mostram o ícone da farmácia
  (o almofariz dourado com a folha), no lugar do logo do Vue que veio com o
  projeto. Do mesmo desenho quadrado saem o `favicon.ico` (16, 32 e 48 px), o
  ícone de 180 px do iPhone e os de 192 e 512 px do manifest, para o Android.
- O manifest apontava para `logoFarma.png` dizendo que ele era um quadrado de
  512 px. É uma faixa larga, que a tela inicial espremeria num quadrado.

### Deploy: o login no GHCR com o token novo do GitHub

- **O deploy parava em `docker login ghcr.io` com `denied: denied`.** Desde a
  mudança de formato de 2026, o `GITHUB_TOKEN` dos jobs é um JWT
  (`ghs_<app>_<header>.<payload>.<assinatura>`, uns 520 caracteres). O
  `storefront-deploy` limpava o token deixando só letras, dígitos e `_`, para
  tirar o BOM e o `\r` de um cliente Windows, e com isso tirava também os pontos
  e hífens do JWT. Agora `.` e `-` ficam.
  - Uma VPS já preparada guarda a cópia antiga do script, e o deploy só troca a
    cópia depois de dar certo. Por isso, corrija-a uma vez à mão (o comando está
    em `deploy/README.md`, seção 4).

### Contato da loja no `.env`

- **Endereço, cidade, telefone, e-mail e o local do mapa** também entram pelo
  `.env` (`STORE_ADDRESS`, `STORE_CITY`, `STORE_PHONE`, `STORE_EMAIL`,
  `STORE_MAP_QUERY`), como o nome e a moeda. Antes, só o admin os preenchia, e uma
  loja nova subia sem contato nenhum, sem mapa e sem a cidade de entrega padrão.
  - Valem só na primeira subida, com a tabela de configurações vazia; depois o
    admin manda nelas. Numa instalação que já tem configuração, edite pelo admin.
  - As mesmas regras do admin: um valor longo demais ou um e-mail inválido é
    ignorado, com um aviso no log. A linha de configuração é criada mesmo assim,
    em vez de a gravação inteira falhar e a loja subir com os padrões.
  - `STORE_MAP_QUERY` vazio usa endereço + cidade; coordenadas
    (`-25.4372,-54.4167`) dão o ponto exato no mapa e no link "Ver no mapa".

### Produção: Lightsail, MySQL 8.4 e deploy contínuo ([ADR 0010](docs/adr/0010-lightsail-e-deploy-continuo.md))

- **A API sai de uma VPS Lightsail** (Ubuntu 24.04, 2 GB, x86), no lugar da EC2
  da ADR 0009. `deploy/ec2/` virou `deploy/lightsail/`, e o passo a passo em
  `deploy/README.md` cobre Cloudflare, VPS e GitHub, na ordem em que se faz.
- **MySQL 8.4 LTS** em produção, nos testes (Testcontainers) e nas stacks locais.
  O 8.0 chegou ao fim da vida em abril de 2026. Um volume do 8.0 é atualizado no
  lugar na primeira subida, sem volta.
- **Deploy a cada push na `main`.** `release.yml`: CI, depois as imagens no GHCR
  (`sha-<commit>`, `linux/amd64`), depois `deploy.yml`: a API na VPS e, em
  seguida, a vitrine no Pages (`wrangler pages deploy`). O Trivy roda num job à
  parte, só com leitura. `docker.yml` saiu: o `release.yml` faz o que ele fazia.
- **Rollback de um clique:** *Actions › Deploy › Run workflow* com um commit
  anterior da `main`. As imagens já existem, e a API volta em cerca de um minuto.
- **Na VPS, cada release** (`deploy/lightsail/bin/release`) faz o dump do banco
  antes das migrations, sobe tudo com `docker compose up --wait` e, se a API
  não ficar saudável, volta sozinho para a versão anterior. Depois, o workflow
  confere `/health/ready` pela Cloudflare, o que pega um Tunnel caído.
- **A chave SSH do CI só roda o deploy.** No `authorized_keys`, ela fica presa a
  `storefront-deploy` (`restrict,command=`), que aceita só `deploy <commit>`,
  só de um commit que a `main` contém, e tira os arquivos do deploy do próprio
  repositório. O token do GHCR é o do job, enviado pelo stdin, e expira com ele.
- **Backups:** dump antes de cada deploy e todo dia às 03:30 UTC (timer do
  systemd), com cópia num bucket do R2 só para eles (`BACKUP_R2_*`, enviada por
  stdin com o rclone), além dos snapshots automáticos do Lightsail.
- **`host/bootstrap.sh` prepara uma instância nova** e pode ir como launch script
  do Lightsail. Ele instala o Docker do repositório oficial (com `live-restore`),
  cria 2 GB de swap, liga as atualizações de segurança automáticas com reboot às
  06:00 UTC, deixa o SSH só com chave, cria o usuário `deploy` e agenda o backup.
  Pode ser rodado de novo sem estragar nada.
- A API tem teto de 768 MB e o `cloudflared` de 256 MB: num host de 2 GB, quem
  passa do limite é reiniciado, em vez de o kernel escolher o MySQL para matar.
- **Toda action é fixada pelo SHA do commit**, com a versão no comentário, e
  todas foram atualizadas para as versões em Node 24.
- **Cabeçalhos de segurança no Pages** (`_headers`): HSTS, `nosniff`,
  `frame-ancestors 'none'` + `X-Frame-Options`, `Referrer-Policy` e
  `Permissions-Policy`.
- **CI:** o job `Compose` valida também a stack da VPS (e exige o `IMAGE_TAG`);
  um job novo, `Deploy scripts`, roda o ShellCheck e confere o bit de execução
  dos scripts, que o `git archive` da VPS preserva. Um `.gitattributes` mantém
  esses arquivos com LF mesmo num checkout do Windows.
- Testado de ponta a ponta numa VPS falsa: um container Ubuntu 24.04 com `sshd`,
  o `bootstrap.sh` de verdade, um registry e um repositório git locais. Passaram
  o deploy inicial; o segundo deploy, com o dump; o rollback de uma release
  quebrada; o backup externo, idêntico byte a byte; a restauração; e seis
  tentativas de usar a chave para outra coisa.
- Os testes que criam um banco do zero tinham timeouts de conexão justos demais e
  falhavam de vez em quando numa máquina carregada. Ganharam folga.

### Arquitetura: Cloudflare na frente, EC2 só com a API e o banco ([ADR 0009](docs/adr/0009-cloudflare-na-frente-ec2-so-com-api-e-banco.md))

- **Frontend pronto para o Cloudflare Pages.** O endereço da API entra no build
  (`VITE_API_BASE_URL`); `public/_headers` deixa `/assets/` imutáveis;
  `wrangler.toml` para `pages dev`/`pages deploy`.
- **Imagens no Cloudflare R2** (`Storage:Provider=S3`), servidas de um domínio
  próprio com `Cache-Control: immutable`. O banco guarda o mesmo caminho neutro;
  só `Storage:PublicBaseUrl` conhece o host. O armazenamento ficou assíncrono.
- **Leituras públicas cacheáveis na borda** por até ~1 minuto
  (`[EdgeCacheable]`: `public, max-age=15, s-maxage=45`, só em 2xx, com CORS `*`
  mesmo sem `Origin`); todo o resto de `/api` sai `no-store` por padrão.
- **IP real atrás do Tunnel** (`Proxy:ClientIpHeader=CF-Connecting-IP`), sem o
  qual o limite de login por IP viraria um limite único para todos.
- **Analytics como `text/plain`**: sem preflight por lote e aceito pelo
  `sendBeacon` entre origens. A API aceita esse tipo só no endpoint de eventos.
- **Sem Redis:** cache de leitura em memória (`MemoryVersionedCache`), mesmo
  esquema versionado da ADR 0006.
- **Sem SignalR:** cada aba aberta era uma conexão permanente com a origem.
  O bundle principal caiu de 374 kB para 355 kB.
- Deploy da EC2 em `deploy/ec2/` (API, MySQL com `low-memory.cnf`, `cloudflared`,
  nenhuma porta publicada) e passo a passo em `deploy/README.md`. Depois movido
  para o Lightsail (acima).
- Imagens do backend construíveis para ARM (Graviton): o bundle de migrations
  deixou de ser fixo em `linux-x64`.
- `scripts/cloud-local-up.ps1` simula a divisão na máquina: MinIO no lugar do R2
  e o emulador do Pages servindo o SPA em outra origem.
- **Checagem periódica das imagens** (`MediaAuditService`): a cada 6 h e na
  subida, a API confere se o arquivo de cada imagem ainda está no bucket. O que
  sumiu ganha o selo "sem imagem" e entra no alerta do admin; o que voltou perde
  o selo. Um bucket que para de responder no meio da checagem não muda nada, e
  uma imagem restaurada por reenvio durante a checagem não é marcada.
  `Media:AuditIntervalHours` muda o intervalo; zero desliga.
- **Trocar imagem na edição da promoção** (`PUT /api/v1/item-promotions/{id}/image`).
  Antes, mudar a arte exigia criar outra promoção. A troca é aplicada no
  Salvar e descartada no Cancelar, como os outros campos; só a promoção
  editada muda, e as que compartilhavam a imagem antiga ficam com ela. Uma
  promoção com a imagem perdida mostra, na edição, como restaurá-la, e o aviso
  de "imagens ausentes" deixou de mandar reativar com uma imagem nova (a
  reativação nunca aceitou imagem).

### Vitrine: navegação e botões flutuantes

- **Os links da barra viraram caixas** com borda, ícone e 44 px de altura (o
  tamanho de um toque sem acertar o vizinho); a página atual fica preenchida com
  a cor da loja, e o contador do carrinho é invertido dentro dela.
- **Botão de Login fixo no canto direito da barra**, fora do menu que recolhe:
  no celular aparece sem abrir nada, ao lado do nome da loja (um nome longo é
  cortado com reticências antes de empurrar o botão para outra linha). Com o
  admin já autenticado, o botão vira "Administração" e leva direto ao painel.
  O link do rodapé continua.
- **Carrinho e WhatsApp flutuando no canto inferior direito**, sempre na tela
  e respeitando a área segura do iPhone. O carrinho mostra quantos itens tem e
  some na própria página do carrinho, onde só cobriria os totais; o WhatsApp só
  aparece se a loja tem número. Nenhum dos dois aparece nas telas do admin. `FloatingActions.vue` substitui `WhatsappFloating.vue`, e o
  contador vem de um só lugar (`useCartCount`), usado também pela barra.

### Vitrine: modo noturno

- **Botão de modo diurno/noturno na barra**, ao lado do Login (uma lua de dia,
  um sol de noite). Vale para o site inteiro, admin incluído. O padrão é o
  modo diurno, mesmo num sistema configurado para escuro; o `prefers-color-scheme`
  que sobrou do modelo do Vue em `base.css` saiu.
- **A escolha fica num cookie `storefront_theme`** (`light`/`dark`, `Max-Age` de
  400 dias — o máximo que o Chrome aceita —, `Path=/`, `SameSite=Lax`, `Secure`
  em https), renovado a cada visita. Nenhum cookie é criado antes de o visitante
  escolher. A página de Privacidade diz isso. Não `theme`, que outro app no mesmo
  domínio poderia usar; e onde cookies não podem ser lidos (um iframe isolado) o
  site abre de dia em vez de não abrir. No Safari e no iOS, cookies gravados por
  JavaScript duram no máximo 7 dias sem visita.
- **Sem clarão branco:** um script em linha no `index.html` aplica o tema salvo
  antes da primeira pintura, antes mesmo de o app carregar.
- O modo noturno usa o do Bootstrap 5.3 (`data-bs-theme`), com ajustes no que
  ele não cobre: a barra (`bg-light` → `bg-body-tertiary`), os botões contornados
  (o "Adicionar" de cada cartão sumia no fundo escuro), `text-danger`/`text-success`/
  `text-primary`, o vermelho de "Válida até", o verde de "economize", o selo de
  receita, o rodapé e o selo "Arquivada". Todo texto testado fica acima de 4,5:1.

### Vitrine: página "Sobre e Privacidade"

- **O link "Privacidade" do rodapé virou "Sobre e Privacidade"** e leva a
  `/about`: quem é a loja — nome, slogan, texto do rodapé, endereço, telefone,
  e-mail, CNPJ e farmacêutico(a) responsável, cada um só se preenchido —, como
  comprar nela (o passo de entrega diz retirada, entrega ou as duas, conforme o
  que a loja oferece) e, em seguida, a política de privacidade de antes. Em
  português e em inglês. `/privacy` continua levando à mesma página.
- **E2E de compra completa**, nos cinco navegadores: da vitrine ao carrinho pelo
  botão flutuante, checkout e confirmação, uma vez com retirada no local (Pix) e
  outra com entrega (dinheiro com troco, endereço, taxa). Cada uma confere a
  mensagem aberta no WhatsApp, o pedido registrado na API — com a cidade e nada
  pessoal — e a volta à vitrine com o carrinho vazio.

### Vitrine: a marca da loja no topo

- **O topo da vitrine ganhou uma imagem da loja**, ao lado do título e não acima
  dele, nas cores da loja. Por enquanto é um placeholder
  (`src/assets/hero-placeholder.svg`, sem texto, em branco translúcido, que pega
  a cor de qualquer loja); a arte real entra pela configuração (abaixo).
- **A partir de 768 px, o nome da loja tem linha própria** acima do título, por
  mais longo que seja. No celular, não: medido num iPhone 14, essa linha deixava
  menos da metade da primeira oferta na tela (47%), e é com metade visível que a
  vitrine conta a oferta como vista — as visualizações nos Insights cairiam
  junto. Ali o nome continua na barra de cima, e o topo tem a mesma altura de
  antes (183 px), agora com a imagem.
- Um E2E nos cinco navegadores, com o nome mais longo da suíte, exige a imagem
  carregada, nada vazando para o lado e metade da primeira oferta na tela.
- **A imagem do topo é uma configuração da loja**, como o logotipo: campo "URL da
  imagem do topo" em `/admin/settings`, coluna `store_settings.hero_image_url`
  (migration `AddHeroImageUrl`, só adiciona uma coluna anulável). Trocar a imagem
  não pede mais um build.
  - Aceita um caminho do próprio site (`/topo.jpg`, de `frontend/public/`) ou um
    endereço http(s) completo. A API recusa `topo.jpg` sem a barra (o navegador
    resolveria contra a página aberta: funcionaria numa e quebraria na outra),
    `//outro-site/x.jpg` e qualquer outro esquema; o campo do admin aplica a
    mesma regra antes de enviar, com a mensagem no próprio campo.
  - Em branco, aparece o placeholder. Se a imagem não carregar (apagada,
    renomeada, digitada errado), também: nunca o ícone de imagem quebrada no
    topo da loja.
  - Enquanto as configurações não chegam, a imagem fica invisível no próprio
    espaço, sem deslocar nada; mostrar o placeholder nesse meio tempo faria ele
    piscar antes da imagem real a cada carregamento.
- **Enviar a imagem do topo pelo admin**, em vez de digitar o endereço: botão
  "Enviar imagem" ao lado do campo, com prévia no mesmo corte 4:3 da vitrine.
  - O arquivo entra na biblioteca de mídia, a mesma das promoções, por
    `POST /api/v1/item-promotions/media-assets`, que só guarda a imagem e devolve
    a URL. Valem as regras das promoções: só JPEG, PNG ou WebP, conferidos pelos
    bytes e não pelo nome; o limite de `Uploads:MaxFileSizeBytes`, também
    conferido no navegador antes de enviar; o mesmo arquivo enviado duas vezes
    vira uma imagem só; e a checagem periódica que marca arquivo sumido.
  - O envio só escreve a URL no campo. Quem grava é o Salvar, junto dos outros
    campos: uma imagem enviada e depois descartada não muda a vitrine, e o que
    estava digitado nos outros campos não se perde. O Salvar espera o envio
    terminar.
  - O banco guarda o caminho neutro (`/images/promotions/<id>.webp`), como nas
    promoções, e não a URL do bucket. A API tira o `Storage:PublicBaseUrl` ao
    gravar e o põe de volta ao ler, então mudar o domínio do bucket continua
    sendo só configuração. Um caminho do próprio site (`/topo.jpg`) não ganha o
    domínio do bucket: lá não existe esse arquivo.
  - A prévia acompanha o que foi enviado, ou o endereço digitado depois que o
    campo perde o foco. Nunca a cada tecla: cada endereço pela metade seria uma
    requisição a um arquivo que não existe.

### Revisão de código (correções)

- **Uma loja salva como `en`, `en-AU` ou `en-US` virava português.** A API só
  aceitava o código exato da lista; agora casa pela língua quando a região não
  está habilitada (`en-AU` → `en-NZ`), e o `STORE_LOCALE` do primeiro boot é
  gravado como o deploy escreve, só entre os idiomas habilitados.
- **Esvaziar "Taxa de entrega" mostrava "Campo obrigatório." sem dizer qual
  campo** (ou o texto do System.Text.Json, em inglês). O admin agora aponta o
  campo ("Taxa de entrega: Valor inválido."), o navegador já barra o campo vazio,
  e a API não expõe mais a mensagem interna do JSON. As frases do model binding do
  .NET ("The value 'abc' is not valid for Price.") e o erro 500 também passaram
  pelas traduções.
- O Login na barra estava com 4,27:1 de contraste na cor padrão; o botão ganhou o
  fundo da página e passa de 4,5:1 para qualquer cor da loja.
- Os botões flutuantes apareciam por um instante sobre o admin numa carga direta
  da página; agora esperam a primeira rota, e o admin é reconhecido pela rota,
  não pelo prefixo do endereço.
- "Administração" só para administradores; outra conta logada via o botão e era
  mandada ao login.
- Num build em inglês, os padrões do frontend eram português ("Loja", `pt-BR`), e
  uma falha ao carregar as configurações trocava o título da aba por "Loja".
- Os testes do frontend não dependem mais de um `VITE_ENABLED_LOCALES` deixado na
  sessão; a leitura do `.env.cloudsim` aceita aspas e comentários, como o compose.

### Idiomas: tudo traduzido, e o `.env` escolhe quais existem

- **`ENABLED_LOCALES` no `.env`** (`Localization__EnabledLocales` na API):
  idiomas oferecidos pelo deploy, separados por vírgula, o primeiro é o padrão;
  vazio = todos com tradução (`pt-BR`, `en-NZ`). O admin escolhe o idioma da
  loja só entre eles (a lista mostra cada um no próprio idioma: "English (New
  Zealand)"), a API recusa outro, e uma loja num idioma que saiu da lista passa
  ao padrão. Um idioma sem tradução impede a API de subir, com o motivo. Nos
  três compose, nos dois `.env.example`, nos scripts de teste e em
  `docs/OPERACOES.md`.
- **A tela de Insights era toda em português fixo** — títulos, colunas, funil,
  textos de ajuda, erros —, e as exportações apareciam pelo nome interno
  ("order-items"). Agora passa pelo i18n como o resto.
- **As mensagens da API eram português fixo**, mesmo para uma loja em inglês:
  recusas (imagem, categoria, promoção arquivada), validações, alertas
  operacionais, limite de upload. Agora vêm no idioma da página: o frontend
  envia `Accept-Language`, e a API traduz com `IStringLocalizer`
  (`Resources/SharedResource.en.resx`), mexendo só na `UICulture` — a cultura
  que lê preços de formulário continua invariante. Validações escritas sem
  mensagem respondiam com a frase padrão do .NET, em inglês; agora têm uma
  traduzível.
- **O admin passou a mostrar a mensagem de validação da API**, com o nome do
  campo ("Nome da loja: Use no máximo 100 caracteres."), em vez de "Não foi
  possível salvar". E deixou de mostrar o texto técnico do axios em inglês
  ("Request failed with status code 500", "timeout of 120000ms exceeded").
- **A página já nasce no idioma do deploy.** Antes da resposta da API, a
  primeira pintura e a primeira requisição eram sempre em português — uma loja só
  em inglês piscava português a cada visita. O build agora recebe a mesma lista
  (`VITE_ENABLED_LOCALES`: build arg da imagem a partir do `ENABLED_LOCALES` do
  `.env`, variável do build no Cloudflare Pages, lida do `.env.cloudsim` pela
  simulação) e começa no primeiro idioma dela; a API continua com a palavra final
  quando responde. O `index.html` (`lang`, título, descrição, Open Graph) e o
  `manifest.webmanifest` são escritos no build nesse idioma — as prévias de link
  do WhatsApp e o nome do app instalado eram português fixo. Um idioma sem
  tradução faz o build falhar, como já fazia a API.
- Salvar um novo idioma nas configurações troca o idioma do admin na hora.
- Os rótulos de abertura/fechamento dos horários eram montados juntando palavras
  ("Segunda Aberto"); viraram uma frase com marcador.

### Corrigido

- **As cores da loja não chegavam a boa parte do site.** As regras que pintam o
  Bootstrap com a cor primária e a secundária ficavam num CSS carregado *antes*
  do Bootstrap e perdiam o desempate para as dele: links, botões contornados
  (Login, "Voltar para a loja", os do admin), `.text-primary` e `.bg-primary`
  saíam sempre no azul do Bootstrap, qualquer que fosse a cor escolhida. Só o
  preenchimento de `.btn-primary`/`.btn-success` passava, por `!important`, que
  também congelava o botão: sem tom mais escuro ao passar o mouse ou clicar.
  Agora vivem em `bootstrap-theme.css`, carregado depois do Bootstrap, e mudam
  as variáveis dele em vez das propriedades, então todos os estados do botão
  seguem a loja. **Uma loja com cor própria passa a vê-la nesses lugares.**
- **Cor clara não some mais.** A cor é livre (seletor de cor), e um amarelo
  como texto num fundo branco não se lê. `utils/brandPalette.ts` calcula, para
  cada cor, a versão de texto que lê no branco de dia (escurecida só o
  necessário) e no escuro de noite (clareada só o necessário), e se o texto
  *sobre* a cor é branco ou preto — barra, filtros, carrinho flutuante e botões
  usam isso. Para o azul e o verde padrão, o resultado é exatamente a paleta do
  Bootstrap: lojas que não trocaram de cor não veem diferença.
- `.text-success`/`.bg-success` continuam verdes de propósito: todo uso é um
  status ("Aberto agora" ao lado de "Fechado agora" em vermelho, "Ativa", taxas
  boas, o ícone do WhatsApp), e uma cor secundária vermelha mostraria "aberto" e
  "fechado" na mesma cor.
- **Espera de 20–35 s antes do estado de erro** quando a API cai: o cliente
  passou a ter limite de 15 s (uploads, 120 s) e o nginx, `proxy_connect_timeout 5s`.
- **Configurações e categorias que falhavam sozinhas não se recuperavam** — não
  havia botão "Tentar de novo" porque a grade tinha carregado. Agora as duas
  tentam de novo sozinhas (2 s, 5 s, 15 s) e desistem depois disso.
- **O filtro por faixa de preço nunca era aplicado.** O `v-model` de um campo
  numérico entrega número, e o código chamava `.trim()` nele; o erro acontecia
  dentro do timer da busca e o filtro simplesmente não saía.
- **O complemento do endereço não chegava à farmácia.** Era pedido no checkout,
  guardado e limpo, mas não entrava na mensagem do WhatsApp — "apto 12, bloco B"
  ficava no navegador do cliente.
- **A página de contato deixava um relógio rodando** depois de fechada, quando o
  visitante saía antes de a lista de feriados chegar.
- **Uma imagem apagada do bucket não voltava quando reenviada.** O upload
  reconhecia os mesmos bytes, reaproveitava o registro e devolvia o caminho do
  arquivo que já não existia. Agora cada reaproveitamento confere se o arquivo
  está lá; se não está, grava de novo com uma chave nova e move para ela todas
  as promoções que usam a imagem.
- **Editar uma promoção a leste de Greenwich recuava a vigência um dia.** As
  datas de uma promoção são hora local "flutuante", sem fuso; o formulário de
  edição as convertia para UTC ao preencher os campos, e na Nova Zelândia
  01/01 abria como 31/12 — e era gravado assim ao salvar. Agora o formulário lê
  e envia a data como está escrita (`utils/floatingDate.ts`), e a API devolve
  numa escrita exatamente o que devolve numa leitura: antes, uma edição salva
  voltava com um `Z` que fazia a lista do admin, no Brasil, mostrar o dia
  anterior até recarregar.
- **O último dia de uma promoção nunca ia ao ar.** O formulário grava o fim como
  a meia-noite do dia escolhido, e essa meia-noite era lida como o fim: uma
  promoção com "Fim" hoje nascia Expirada e fora da vitrine, e o selo "Último
  dia" nunca aparecia. Agora a promoção vale até o fim do seu último dia, por
  uma regra só (`PromotionWindow`) na vitrine, no status, na varredura e nos
  alertas. Status, varredura e alertas passaram a usar o relógio da loja
  (`StoreSettings.TimeZone`) em vez de UTC, então concordam com a vitrine. As
  promoções que a regra antiga encerrou com o último dia ainda pela frente são
  reabertas pela varredura.
- **O limite de 5 MB por imagem não era aplicado.** `Uploads:MaxFileSizeBytes`
  estava no `appsettings.json` sem que nada o lesse; o único limite era o do
  Kestrel, fixo em 30 MB. Agora criar promoção e trocar imagem recusam um arquivo
  maior com 413 e o motivo ("A imagem tem 5,1 MB; o limite é 5 MB."), sem ler o
  corpo quando o tamanho declarado já passa; o limite do Kestrel é derivado da
  mesma opção (5 MB + 64 KB), e um valor zero ou negativo impede a API de subir.
  O admin mostra o limite ao lado do campo e recusa o arquivo ao ser escolhido,
  antes de enviar qualquer byte.
- **O MySQL ignorava o `low-memory.cnf`.** Montado a partir de um checkout no
  Windows, o arquivo chegava com permissão 777, e o MySQL descarta em silêncio
  (um aviso no próprio log) uma configuração que qualquer um pode alterar: a
  simulação rodava com Performance Schema ligado, 128 MB de pool e 151
  conexões. O `.cnf` agora é copiado para uma imagem (`deploy/ec2/mysql/`).
- **No celular, o carrinho com itens e o cabeçalho do admin passavam da largura
  da tela** (até 84 px num iPhone 14); as linhas agora quebram.
- **O menu do celular não fechava ao trocar de página** — o colapso do Bootstrap
  não percebe a navegação de uma SPA. O Vue controla o menu agora, o botão se
  anuncia como "Menu" (era "Principal"), e o JavaScript do Bootstrap saiu do
  bundle: 80 KB a menos (347 → 268 KB).
- **Nenhuma visualização de promoção era registrada** numa loja com até 12
  ofertas. A grade pedia para observar seus cards durante o setup, antes de eles
  existirem, e depois só quando o número de produtos mudava — o que, com uma
  página só, nunca acontece. O funil dos insights começava em zero sem erro
  nenhum. O teste unitário passava porque o `IntersectionObserver` falso não
  observava nada e o teste disparava o retorno à mão; agora ele se comporta como
  o navegador, e um teste E2E confere o envio num navegador real.
- **Um lote de analytics em voo ao sair da página se perdia**: já tinha saído
  da fila do beacon e era abortado com a página. Enviado com `fetch` e
  `keepalive`, sobrevive à navegação.
- **Logs**: um visitante que desiste da requisição (499) era registrado como
  erro 500 com stack trace; os health checks eram a maior parte do log (15 mil
  linhas em 16 h) e agora só aparecem quando falham; sumiram o aviso do EF Core
  sobre `First` sem `OrderBy` e o de portas do ASP.NET; os containers da EC2
  têm rotação de log.

### Testes

- O E2E reprova qualquer teste com erro silencioso: exceção não tratada, erro
  ou aviso do Vue no console, chamada de API não simulada ou requisição para a
  internet. Antes, a suíte passava enquanto o servidor de desenvolvimento
  registrava um erro de proxy por teste. Um backend dublê (`e2e/stub-backend.mjs`)
  responde ao que escapa da interceptação do navegador (os beacons).
- O E2E roda também num Pixel 7 e num iPhone 14, e confere que nenhuma página
  — vitrine, carrinho com itens, checkout, contato, login e as três do admin —
  rola para o lado.
- O E2E sobe o app e navega em `127.0.0.1`, não em `localhost`: no Windows o
  Vite escutava só em `[::1]`, e o Firefox de vez em quando resolvia `localhost`
  para IPv4 e tinha a conexão recusada — um teste diferente falhando a cada
  rodada. As páginas são esperadas pelo conteúdo, não por `networkidle`.
- **Guardas de i18n.** No frontend, um teste lê cada template com o parser do
  Vue e reprova texto visível fora do i18n; outro reprova chave faltando, vazia
  ou com marcadores diferentes entre os idiomas. No backend, um teste lê o
  código e reprova frase sem tradução em inglês, tradução órfã, chave
  interpolada e mensagem escrita direto na resposta sem passar pelo tradutor.
- O E2E mede o contraste (WCAG) dos textos no modo noturno, confere o cookie de
  400 dias após recarregar a página e que o tema salvo já está no `<html>` com
  o app ainda retido — e falha, com a medida, quando qualquer um desses some.
- O E2E roda sem abrir janelas (`--headed` ou `--ui` para assistir) e sem o
  botão do Vue DevTools, que flutuava sobre o rodapé e foi o que um teste
  encontrou ao tentar tocar no link "Privacidade".

- Cobertura mínima de 95% em linhas, ramos e funções/métodos, nos dois lados:
  `npm run test:coverage` reprova abaixo disso no frontend, e
  `scripts/coverage.ps1` roda as duas suítes e reprova se qualquer número cair.
- `CurrentUserId`/`CurrentUserName`, repetidos em três controllers, viraram
  `ClaimsPrincipalExtensions`, com testes para um token sem esses claims.

Transformação de uma vitrine de farmácia com dados fixos no código numa vitrine
configurável para qualquer loja. Implementado em fases; ver
[`docs/PLANO_DE_MELHORIAS.md`](docs/PLANO_DE_MELHORIAS.md).

### Segurança

- **A API de escrita passou a exigir autenticação.** `POST` e `DELETE` de promoções
  eram públicos: qualquer pessoa criava, apagava e fazia upload de arquivo.
- **Senha de admin saiu do bundle JavaScript.** O login comparava com a constante
  `'1234'` e gravava `localStorage.admin_authenticated = 'true'`; o lockout de três
  tentativas também morava em `localStorage`, onde o visitante o apagava.
- JWT em memória + refresh token rotativo em cookie `HttpOnly`/`Secure`/`SameSite=Strict`,
  com `Path` restrito a `/api/v1/auth`. Só o digest SHA-256 do refresh vai ao banco.
- Senhas com PBKDF2-HMAC-SHA256, 600 000 iterações, em formato auto-descritivo.
- Rate limit de login por IP, no servidor.
- **CORS deixou de aceitar qualquer origem.** Havia `SetIsOriginAllowed(_ => true)`
  depois da allowlist, junto com `AllowCredentials()`.
- **Path traversal no delete de imagem eliminado** — junto com o próprio delete.
  Upload passou a ser validado por magic bytes, não pelo `Content-Type` do cliente,
  e a extensão vem do tipo detectado, não do `FileName`.
- `CreatedByUserId`/`CreatedByUserName` deixaram de vir do cliente. O admin enviava
  `0`/`'Admin'` fixos: a trilha de auditoria era o que o chamador quisesse escrever.
- **Produção deixou de rodar como Development** (Swagger exposto, stack trace em
  página de erro, `EnableDetailedErrors` no SignalR).
- MySQL deixou de publicar `3306` no host; Redis passou a exigir senha.
- Guardas de configuração: a API não sobe sem connection string ou com
  `Jwt:SigningKey` menor que 32 caracteres.
- `.env` e `.env.development` **com senhas** deixaram de ser rastreados — o
  `.gitignore` existia com o nome errado (`.git.ignore`) e o git nunca o leu.
  **As credenciais que estiveram versionadas precisam ser rotacionadas.**

### Corrigido

- **Imagens não somem mais a cada deploy.** Uploads iam para dentro do container sem
  volume; toda linha do banco apontava para URL morta depois de cada `docker compose up`.
- **O schema passou a ser aplicado em Linux.** O compose montava `./Database/schema.sql`
  e o diretório em disco é `database/`: o Docker criava um dir vazio e a API subia
  contra um banco sem tabelas.
- **`docker compose up --build` deixou de ser no-op.** Nenhum serviço tinha `build:`.
- **Cache deixou de servir o resultado do timezone errado.** `GetActivePaged`
  filtrava por timezone, mas a chave o omitia: o primeiro visitante definia o
  resultado de todos por cinco minutos.
- Invalidação de cache deixou de varrer o keyspace (`KEYS`) em toda escrita
  ([ADR 0006](docs/adr/0006-cache-versionado-em-vez-de-varredura.md)).
- URLs de API unificadas num caminho relativo. Havia três diferentes hardcoded
  (`localhost:80/api`, `localhost:8080/api`, `localhost:5000/promotionsHub`), então
  admin e SignalR quebravam fora do host Docker.
- CPF tinha **duas implementações com algoritmos diferentes**; sobrou a do store.
- `/contact` versus `/Contact`: o link do menu não resolvia.
- `PUT /item-promotions/{id}` passou a existir — o front já o chamava.
- **`PriceBefore` voltou a ser de fato opcional.** O campo é opcional no schema,
  mas era um `decimal` não anulável com `[Range(0.01, ...)]`: omiti-lo o fazia
  chegar como `0`, reprovado pelo range, e o `POST` respondia 400. Não havia como
  cadastrar um item sem preço anterior — e por isso o ramo `v-else` do
  `ProductGrid`, que mostra preço único sem tachado, era código morto.
- `try/catch` no `JSON.parse` do carrinho: um `localStorage` truncado derrubava a
  aplicação na montagem.
- Feedback visível de erro nas ações do admin, que usavam `try/finally` sem `catch`.
- `<title>` deixou de ser "Vite App".

### Adicionado

- **`store_settings`**: identidade, marca, localização, contato, moeda, locale,
  regras de entrega, campos do checkout e horários — com tela de administração.
  Saíram do código: mapa apontando para a **Torre de Pisa**, `EMAIL@MAIL.com`,
  `ADDRESS ADDRESS ADDRESS`, dois números de WhatsApp diferentes, `deliveryFee: 8`,
  `minDeliveryTotal: 30`, `allowedCity: 'Santa Terezinha de Itaipu'`, feriados
  fixos em `/BR`.
- **i18n** (`vue-i18n`) com pt-BR e en-NZ; moeda e datas por `Intl`, seguindo o
  locale da loja. CPF e CEP passaram a ser opcionais controlados por configuração.
- **Ciclo de vida de promoção**: `status` no lugar de `is_active`, arquivar,
  reativar, duplicar, editar, com histórico de transições e linhagem
  ([ADR 0007](docs/adr/0007-arquivar-em-vez-de-apagar.md)).
- **`media_assets`**: deduplicação por SHA-256; reativar reaproveita a imagem.
  `MediaBackfillService` marca as imagens perdidas antes do volume existir.
- **Analytics sem PII** e dashboard de insights: funil, desempenho por promoção,
  resumo de vendas, alertas operacionais, séries temporais.
- **Pedidos anônimos** (`orders`, `order_items`) — itens, valores, tipo de entrega e
  cidade, nunca a pessoa ([ADR 0002](docs/adr/0002-nenhum-dado-pessoal-no-servidor.md)).
- **Exportação CSV** com guarda contra injeção de fórmula.
- **`audit_log`** de toda ação administrativa.
- Busca por nome, filtro por categoria e faixa de preço, cinco ordenações.
- CRUD de categorias.
- **EF Core Migrations** como dono do schema, aplicadas por um serviço `migrator`
  separado ([ADR 0004](docs/adr/0004-migrations-como-dono-do-schema.md)).
- Health checks `/health` e `/health/ready`, usados pelo compose.
- **GitHub Actions**: backend (build, format, pending-model-changes, test), frontend
  (type-check, lint, prettier, vitest, build), E2E e validação do compose.
  `docker.yml` publica no GHCR com scan Trivy.
- **Suíte de testes** onde havia zero: 74 unitários e 52 de integração com
  Testcontainers ([ADR 0008](docs/adr/0008-testcontainers-com-skip.md)).
- Página `/privacy` explicando ao visitante o que acontece com o que ele digita.
- SEO e PWA: dados estruturados `Product`/`Offer`, Open Graph, `robots.txt`,
  `sitemap.xml`, manifest.
- Acessibilidade: `alt` descritivo, `label` associado a cada campo, ARIA nos modais.
- Serilog estruturado, `ProblemDetails`, e OpenTelemetry (traces e métricas, export
  OTLP quando configurado).
- Documentação: README honesto, `docs/OPERACOES.md`, oito ADRs,
  `docs/MODELO_DE_DADOS.md`, `CONTRIBUTING.md`, `LICENSE`, e XML docs alimentando o
  Swagger.

### Alterado

- **Projeto renomeado de `PharmacyWorkerAPI` para `Storefront.Api`** — namespaces,
  csproj, solução, projeto de testes, containers, rede e imagens do GHCR
  (`storefront-backend`, `storefront-migrator`, `storefront-frontend`).
  **Consequência de deploy:** as tags antigas do GHCR não existem mais, então o
  primeiro deploy precisa de `docker compose up --build`.
  `name: pharmacy-system` no compose **não** mudou: ele prefixa os volumes, e
  trocá-lo sem migrar os dados subiria a stack vazia (procedimento em
  `docs/OPERACOES.md` §9).
- **`STORE_WHATSAPP_NUMBER` virou override de runtime.** Antes era semente
  write-once e silenciosamente inerte — mudá-la depois da primeira subida não fazia
  nada, porque a linha já existia. Agora, quando definida, vence sobre o banco em
  toda leitura; vazia, o número é gerenciado em `/admin/settings`. Continua sendo
  runtime: nada entra no bundle, e trocar exige só reiniciar o backend. Um valor
  fora de 8–20 dígitos é ignorado com aviso, em vez de gerar um `wa.me` quebrado
  que perderia todos os pedidos em silêncio.
- Retenção do bruto de `analytics_events` fixada em **90 dias**, em
  `ANALYTICS_RAW_RETENTION_DAYS`.
- Camada de serviço: o controller ficou só com HTTP. As **seis projeções duplicadas**
  do DTO viraram um mapeamento único — a do `POST` era a única que não prefixava a
  URL da imagem, então o create devolvia formato diferente de todos os gets.
- API versionada em `/api/v1`.
- `ImageUrl` passou a ser relativo; `PublicBaseUrl` saiu.
- Índice composto `ix_item_promotions_window` na query quente da vitrine.
- `.editorconfig`, `TreatWarningsAsErrors` e analyzers no backend; husky e
  lint-staged no frontend.
- `SiteFooter.vue` passou a ser renderizado — existia e nunca era usado.
- Componentes renomeados para nomes multi-palavra (`Contact.vue` → `ContactInfo.vue`,
  `Footer.vue` → `SiteFooter.vue`, `Hero.vue` → `HeroBanner.vue`).

### Removido

- `DELETE /item-promotions/{id}`. Apagava a linha **e** o arquivo de imagem, então
  uma campanha encerrada nunca podia ser repetida e corrigir um preço exigia
  recriar, perdendo a arte.
- Código morto: `LoginView.vue` (segunda tela de login sem rota), `PromotionList.vue`
  (segunda grade infinita completa), `stores/products.ts`, `productService.ts`,
  `promotionService.ts`, `models/ItemPromotion.ts`, `Models/ProductType.cs`, a
  propriedade `ProductType` solta no `AppDbContext`, ícones de scaffold.
- Dependências não usadas: `AWSSDK.Core`, `AWSSDK.Extensions.NETCore.Setup`,
  `Newtonsoft.Json`; `multer` e `cors` (pacotes de servidor Express num SPA); e
  `"boostrap": "^2.0.0"` — **typo-squat** do `bootstrap`.
- 57 artefatos de build rastreados (`backend/obj/`, `backend/.vs/`, `.csproj.user`) e
  um arquivo de 0 byte chamado
  `frontend/console.log(r.headers.get(access-control-allow-origin)))`.
