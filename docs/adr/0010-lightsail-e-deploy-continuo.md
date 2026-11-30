# 0010 — Lightsail no lugar da EC2, e deploy contínuo pelo GitHub Actions

**Estado:** Aceita
**Data:** 2026-11-30
**Substitui em parte:** a [0009](0009-cloudflare-na-frente-ec2-so-com-api-e-banco.md)
no host da API (EC2 t4g.small → Lightsail) e no "sem CI, as imagens são
construídas à mão". O resto da 0009 continua valendo: Pages, R2, Tunnel, cache
da borda.

## Contexto

A loja vai para produção com o frontend no Cloudflare Pages e a API numa VPS
Lightsail. Até aqui o deploy era manual: imagens construídas na máquina do
dono, copiadas em `.tar`, `docker compose up` no servidor. Faltavam um caminho
repetível do commit à produção, um jeito de voltar atrás e um backup do banco,
que mora só nessa VPS.

## Decisão

**Lightsail, plano de 2 GB com IPv4** (US$ 12/mês na consulta de novembro de
2026). Preço fixo, com disco e tráfego no pacote, sem a cobrança à parte de
IPv4, EBS e saída de dados da EC2. Não há instâncias ARM no Lightsail, então as
imagens saem `linux/amd64`; o Dockerfile continua pronto para ARM. O plano só
IPv6 não serve: o GHCR e o GitHub ainda não respondem por IPv6, e a VPS não
conseguiria baixar as imagens nem receber o deploy.

**MySQL 8.4 LTS.** O 8.0 chegou ao fim da vida em abril de 2026 e não recebe
mais correções de segurança. Produção, testes de integração (Testcontainers) e
as stacks locais usam a mesma versão. Um volume do 8.0 é atualizado no lugar na
primeira subida do 8.4, sem volta: por isso o deploy faz um dump antes.

**Pipeline em três workflows**, cada job só com o acesso de que precisa:

- `ci.yml` — os testes de sempre, nos pull requests e chamado pelo release.
- `release.yml` — a cada push na `main`: CI, depois as imagens no GHCR
  (`sha-<commit>`), depois o deploy. O scanner (Trivy) roda num job à parte,
  só com leitura, e não bloqueia.
- `deploy.yml` — API na VPS, depois o SPA no Pages. Chamado pelo release, ou
  à mão com um commit antigo para voltar a ele.

Toda action é fixada pelo SHA do commit, não pela tag: uma tag pode ser movida
para outro código depois; o SHA não. Os segredos de deploy ficam no ambiente
`production` do GitHub, que só os jobs de deploy abrem.

**Deploy por SSH, com a chave presa a um comando.** A linha da chave do CI no
`authorized_keys` do usuário `deploy` força `storefront-deploy`, com
`restrict`. Esse comando só aceita `deploy <commit>`, só se a `main` contém o
commit, e tira os arquivos do deploy do próprio repositório naquele commit
(`git archive`), nunca do que o cliente manda. Quem roubar a chave consegue,
no máximo, reimplantar uma versão que já passou pelo pipeline. O token do
registry vai pelo stdin, é o `GITHUB_TOKEN` do job e expira com ele: a VPS não
guarda credencial nenhuma do GHCR.

**O release espera a API e volta sozinho.** `bin/release` baixa as imagens,
faz o dump, sobe banco, migrations e API com `docker compose up --wait`, e só
então troca o `current`. Se a API não ficar saudável em cinco minutos, a
versão anterior volta e o job fica vermelho. Depois, o workflow confere
`/health/ready` de fora, pela Cloudflare: é o que pega um tunnel caído.

**Backup em três camadas:** dump antes de cada deploy (no disco), dump diário
às 03:30 UTC (no disco e, se configurado, num bucket do R2 só para isso) e os
snapshots automáticos do Lightsail (a instância inteira, sete dias).

## Alternativas descartadas

- **Runner do GitHub na própria VPS.** Dispensaria o SSH, mas o repositório é
  público: um pull request de fork pode pedir aquele runner e rodar código no
  servidor.
- **SSH pelo Cloudflare Tunnel** (Access + token de serviço), para não abrir
  nem a porta 22. Mais uma peça que precisa estar de pé para o deploy
  funcionar, e o `cloudflared` reiniciado no meio de um deploy derrubaria a
  própria sessão que o está fazendo. A porta 22 aberta só aceita chave, e a do
  CI só roda um comando.
- **A VPS puxando sozinha a imagem nova** (Watchtower e afins). Nenhum
  segredo no GitHub, mas também nenhum retorno: o deploy aconteceria sem o
  pipeline saber se deu certo.
- **O CI mandando um tarball com o compose.** Quem tivesse a chave mandaria
  um compose qualquer, e o Docker na VPS é root.

## Consequências

**A favor**

- Do merge à produção sem passo manual, com o teste antes e o rollback de um
  clique depois (Actions › Deploy › Run workflow, com o commit antigo).
- Nenhuma porta HTTP aberta na VPS; a 22 só aceita chave.
- A VPS não guarda credencial do GitHub nem da Cloudflare (o token do Tunnel
  é dele e só serve para o Tunnel).

**Contra, e assumido**

- A porta 22 fica aberta para a internet: os IPs dos runners do GitHub não
  são fixos. Mitigado por senha desligada, `PermitRootLogin no` e a chave do
  CI presa ao comando.
- Um rollback não desfaz migrations. A API anterior roda sobre o esquema novo,
  o que é seguro enquanto a migration só acrescenta (uma coluna ou tabela que a
  versão antiga não conhece, ela ignora). Uma que remova ou renomeie precisa ir
  em duas versões: primeiro o código que para de usar, depois a migration que
  remove. Fora disso, a volta é pelo dump feito antes do deploy.
- Atualizações de segurança automáticas, com reboot às 06:00 UTC quando o
  kernel pede: um minuto fora do ar, de madrugada no Brasil.
- Um só host, como na 0009: sem redundância.
