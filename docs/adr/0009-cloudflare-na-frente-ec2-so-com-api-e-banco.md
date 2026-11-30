# 0009 — Cloudflare na frente; a EC2 só com a API e o banco

**Estado:** Aceita
**Data:** 2026-11-27
**Substitui em parte:** o Redis da [0006](0006-cache-versionado-em-vez-de-varredura.md)
(o esquema de chave versionada continua valendo) e o "nginx como único host
público" do README.

> **Atualização (2026-11-30, [ADR 0010](0010-lightsail-e-deploy-continuo.md)):**
> o host da API passou da EC2 para uma VPS Lightsail (x86, 2 GB), o MySQL para
> o 8.4 LTS, e o deploy deixou de ser manual: um push na `main` testa, publica
> as imagens e implanta. `deploy/ec2/` virou `deploy/lightsail/`. O resto desta
> decisão vale como está.

## Contexto

O objetivo é rodar a loja pelo menor custo possível, com o menor número de
requisições chegando ao servidor. Até aqui tudo morava num host só: nginx
servindo o SPA e as imagens, a API, o MySQL e o Redis, e cada visitante abria
um WebSocket (SignalR) direto com a API para a grade se atualizar sozinha.

Quase todo o tráfego de uma vitrine é leitura pública e igual para todos — a
lista de promoções, as categorias, as configurações da loja, as imagens. Servir
isso de uma CDN em vez da instância é o que mais reduz custo e carga.

## Decisão

**Frontend no Cloudflare Pages.** O SPA é estático; o Pages serve arquivos
estáticos da borda sem cobrar por requisição. O endereço da API entra no build
(`VITE_API_BASE_URL`) — a única variável `VITE_*` do projeto, porque é a única
configuração que não pode vir da própria API.

**Imagens no Cloudflare R2**, num domínio próprio (`img.<domínio>`) com cache da
Cloudflare. A API grava pela API S3 (`S3PromotionImageStorage`); o banco guarda
o mesmo caminho neutro de antes (`/images/promotions/<guid>.ext`) e só
`Storage:PublicBaseUrl` conhece o host. Cada objeto sai com
`Cache-Control: public, max-age=31536000, immutable` — o nome é um GUID que
nunca é reescrito. O R2 não cobra saída de dados.

**API e MySQL numa EC2 ARM (t4g.small)**, sem nenhuma porta de entrada. O acesso
é por **Cloudflare Tunnel**: o `cloudflared` disca para fora e traz as
requisições de `api.<domínio>`. O IP real do visitante vem em `CF-Connecting-IP`
(`Proxy:ClientIpHeader`), senão todo limite por IP — o de login incluso — viraria
um limite único para todos.

**Leituras públicas cacheadas na borda por até ~1 minuto.** `[EdgeCacheable]`
emite `Cache-Control: public, max-age=15, s-maxage=45` só em respostas 2xx; todo o
resto de `/api` sai `no-store` por padrão. Uma Cache Rule marca
`api.<domínio>/api/v1/*` (GET) como elegível e respeita esses cabeçalhos. Por
decisão do dono, **não há purge**: até um minuto de atraso é aceitável, e assim a
EC2 não guarda nenhum token da Cloudflare.

**CORS curinga nas leituras cacheáveis.** A borda guarda uma cópia por URL para
todos e ignora `Vary: Origin`; uma resposta cacheada a partir de uma requisição
sem `Origin` (robô, health check) não teria `Access-Control-Allow-Origin` e seria
recusada a todo navegador seguinte. Essas rotas respondem sempre `*`, sem
credenciais — e o SPA as chama sem cookie. Só `/auth/*` envia o cookie de refresh.

**Sem SignalR.** Cada aba aberta mantinha uma conexão permanente com a origem,
justamente a carga que a borda existe para absorver. Quem abre ou recarrega a
loja vê a mudança em até um minuto.

**Sem Redis.** Com a borda absorvendo as leituras e uma única instância da API, o
cache compartilhado entre processos não tem com quem ser compartilhado.
`MemoryVersionedCache` mantém o contrato da 0006 (contador por escopo,
invalidação O(1), cópia nova a cada acerto) dentro do processo.

**Analytics como `text/plain`.** Entre origens diferentes, `application/json`
custa um preflight por lote e o `sendBeacon` recusa o envio. `text/plain` é
CORS-safelisted; a API aceita esse tipo só no endpoint de eventos.

## Consequências

**A favor**

- A EC2 recebe escritas, o admin e, no máximo, uma requisição por URL por minuto
  em cada ponto da Cloudflare. Imagens e arquivos do SPA nunca chegam a ela.
- Custo: Pages e cache são gratuitos; R2 cobra armazenamento (10 GB grátis) e
  operações, não saída; a instância pode ser pequena porque não há Redis nem
  nginx, e o MySQL foi dimensionado para 2 GB (`deploy/ec2/mysql/low-memory.cnf`).
- Nenhuma porta aberta na instância.

**Contra, e assumido**

- Até ~1 minuto entre salvar no admin e o visitante ver. Quem quiser imediato
  precisa de purge por tag e de um token da Cloudflare na EC2.
- Quem está com a página aberta não vê a mudança sem recarregar.
- O cache da borda não é reproduzível localmente. Os testes de integração fixam
  os cabeçalhos que o dirigem (`EdgeCachingTests`), e `deploy/local-cloud`
  reproduz todo o resto da divisão.
- Um único host de API: sem redundância. Aceitável para o porte da loja; se um
  dia houver duas instâncias, o cache em memória deixa de ser coerente entre
  elas e o Redis (ou purge) volta à mesa.
- Sem CI, as imagens são construídas à mão (`deploy/README.md`, "Imagens").
