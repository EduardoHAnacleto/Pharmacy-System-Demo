# Deploy: Cloudflare na frente, Lightsail com a API e o banco

O porquê de cada escolha está nos ADRs
[0009](../docs/adr/0009-cloudflare-na-frente-ec2-so-com-api-e-banco.md) (a divisão)
e [0010](../docs/adr/0010-lightsail-e-deploy-continuo.md) (o host e o deploy).
Aqui fica o como.

```
loja.<domínio>  → Cloudflare Pages   (o SPA; estático, servido da borda)
api.<domínio>   → cache da Cloudflare → Tunnel → Lightsail: API + MySQL 8.4
img.<domínio>   → Cloudflare R2      (imagens, imutáveis)

push na main → CI → imagens no GHCR → API na VPS (SSH) → SPA no Pages
```

Troque `<domínio>` pelo seu domínio, que precisa estar na Cloudflare (registrado
lá ou com os nameservers apontados para ela). Loja e API precisam ficar sob o
**mesmo** domínio: o cookie de login é `SameSite=Strict`, e uma loja em
`*.pages.dev` não manteria a sessão do admin.

A ordem é a destas seções: Cloudflare, VPS, GitHub, primeiro deploy. Cada uma
deixa pronto o que a próxima pede.

---

## Custo esperado

| Peça | Custo |
|---|---|
| Pages, cache da Cloudflare, Tunnel | gratuitos |
| R2 | 10 GB e as operações de leitura iniciais gratuitos; **sem cobrança de saída** |
| Lightsail, 2 GB / 2 vCPU / 60 GB SSD, **com IPv4** | US$ 12/mês na consulta de novembro de 2026, com 3 TB de tráfego no pacote ([preços](https://aws.amazon.com/lightsail/pricing)) |
| IP estático do Lightsail | gratuito enquanto estiver ligado a uma instância |
| Snapshots automáticos do Lightsail | cobrados por GB guardado; veja a página de preços |
| GitHub Actions e GHCR | gratuitos num repositório público |

**Não use o plano só IPv6**, mesmo mais barato: o GHCR e o GitHub ainda não
respondem por IPv6, então a VPS não conseguiria baixar as imagens nem receber
o deploy.

O Lightsail só tem instâncias x86, e as imagens saem `linux/amd64`. A latência
até a VPS pesa pouco, porque quase toda leitura sai da borda da Cloudflare:
escolha a região pelo preço.

---

## 1. Cloudflare

### 1.1 R2: imagens

1. **R2 › Create bucket**: `storefront-images` (ou o nome que preferir).
2. No bucket, **Settings › Custom Domains › Connect Domain**: `img.<domínio>`.
   É o domínio público das imagens, com o cache da Cloudflare na frente. Não use o
   endereço `r2.dev` em produção: ele é limitado e não passa pelo cache.
3. **R2 › Manage API tokens › Create API token**: permissão **Object Read &
   Write**, restrita a esse bucket. Guarde o *Access Key ID* e o *Secret Access
   Key* (aparecem uma vez só) e anote o **Account ID** da página do R2.

Imagens não precisam de Cache Rule: a extensão `.png/.jpg/.webp` já é cacheável
por padrão, e cada objeto sai da API com `Cache-Control: public, max-age=31536000,
immutable`.

### 1.2 R2: backups do banco (recomendado)

O banco mora só na VPS. Uma cópia fora dela é o que salva a loja se a instância
se perder.

1. **Create bucket**: `storefront-backups`. **Sem** domínio público.
2. Um token **só para ele**, também *Object Read & Write*. Não reaproveite o das
   imagens: quem tivesse um não deveria apagar o outro.
3. **Settings › Object lifecycle rules**: apagar objetos com mais de 30 dias (ou
   o prazo que quiser). Sem isso, os dumps diários se acumulam.

### 1.3 Tunnel: acesso à VPS sem porta HTTP aberta

1. **Networking › Tunnels › Create a tunnel** (tipo *cloudflared*), nome
   `storefront`. Copie o **token** do comando de instalação para Docker.
2. No tunnel, **Routes › Add route › Published application**:
   - Hostname: `api` · domínio `<domínio>`
   - Service URL: `http://api:80` (o nome do serviço no compose da VPS)

   O painel cria sozinho o registro DNS de `api.<domínio>`.

### 1.4 Cache Rule: leituras públicas da API

**Caching › Cache Rules › Create rule**:

- Expressão (*Edit expression*):

  ```
  (http.host eq "api.<domínio>" and starts_with(http.request.uri.path, "/api/v1/") and http.request.method eq "GET")
  ```

- **Cache eligibility:** *Eligible for cache*
- **Edge TTL:** *Use cache-control header if present, bypass cache if not*
- **Browser TTL:** *Respect origin*

A regra só torna as rotas *elegíveis*. Quem decide o que é guardado, e por
quanto tempo, é a API: as leituras públicas saem com
`Cache-Control: public, max-age=15, s-maxage=45`, e todo o resto — admin, login,
erros — sai `no-store`. Sem a regra, a Cloudflare não guarda JSON nenhum.

### 1.5 Pages: o projeto e o token do deploy

O GitHub Actions publica o SPA. O projeto só precisa existir, sem integração com o
Git, que construiria tudo uma segunda vez:

```powershell
cd frontend
npx --yes wrangler@4.168.0 login
npx --yes wrangler@4.168.0 pages project create storefront --production-branch main
```

Depois, no painel: **Workers & Pages › storefront › Custom domains**: `loja.<domínio>`.

O token que o workflow usa: **My Profile › API Tokens › Create Token › Custom
token**, permissão **Account › Cloudflare Pages › Edit**, só na sua conta. Ele
vai para o GitHub (seção 3), e não para a VPS, que não guarda nenhum token da
Cloudflare além do do Tunnel.

Rotas do SPA (`/cart`, `/admin`...) funcionam sem configuração: sem um `404.html`,
o Pages devolve o `index.html`. O `public/_headers` deixa os arquivos de
`/assets/` cacheáveis por um ano e aplica os cabeçalhos de segurança (HSTS,
`nosniff`, proibição de enquadrar a página, `Referrer-Policy`,
`Permissions-Policy`).

---

## 2. Lightsail

### 2.1 A chave do deploy

Uma chave **só para o CI**, sem senha, gerada na sua máquina:

```powershell
ssh-keygen -t ed25519 -N '""' -C github-actions-deploy -f "$HOME\.ssh\storefront-deploy"
```

A pública (`storefront-deploy.pub`) vai para o launch script abaixo; a privada
(`storefront-deploy`) vai para o GitHub (seção 3), e de nenhum outro lugar
precisa. Na VPS, ela fica presa a um comando: só consegue pedir "implante o commit
X", e só se a `main` contiver X.

### 2.2 A instância

**Create instance**:

- **Platform:** Linux/Unix · **Blueprint:** *OS Only* › **Ubuntu 24.04 LTS**
- **Launch script** (*Add launch script*), com a sua chave pública:

  ```bash
  #!/bin/bash
  export DEPLOY_PUBLIC_KEY='ssh-ed25519 AAAA... github-actions-deploy'
  curl -fsSL https://raw.githubusercontent.com/EduardoHAnacleto/Pharmacy-System/main/deploy/lightsail/host/bootstrap.sh | bash
  ```

  O `bootstrap.sh` precisa já estar na `main` nesse momento. Ele instala o Docker
  pelo repositório oficial, cria 2 GB de swap, liga as atualizações de segurança
  automáticas (com reboot às 06:00 UTC quando o kernel pede), deixa o SSH só com
  chave, cria o usuário `deploy` e a pasta `/opt/storefront`, e agenda o backup
  diário. Pode ser rodado de novo sem estragar nada.
- **Plan:** *Dual-stack* (com IPv4), **2 GB**. Não o só IPv6.

Depois que ela subir:

1. **Networking › Create static IP**, ligado à instância. É o endereço que o
   GitHub vai usar.
2. **Networking › IPv4 Firewall:** mantenha **SSH (22)** e apague **HTTP (80)**.
   A API não recebe nada de fora a não ser pelo Tunnel. A 22 fica aberta para
   qualquer IP porque os runners do GitHub não têm IP fixo; ela só aceita chave,
   e a do CI só roda o deploy. Faça o mesmo em **IPv6 Firewall**.
3. **Snapshots › Automatic snapshots:** ligue. A instância inteira, todo dia,
   sete dias guardados.

### 2.3 O `.env` da VPS

Conecte pelo botão **Connect using SSH** do painel. Primeiro confira que o
bootstrap terminou:

```bash
sudo tail -n 12 /var/log/cloud-init-output.log
```

O fim mostra a linha da chave do host, que o GitHub vai precisar (seção 3).
Depois preencha o `.env`:

```bash
sudo -u deploy nano /opt/storefront/.env
```

Gere cada segredo com `openssl rand -base64 48 | tr -d '/+=' | cut -c1-40`.

| Chave | O quê |
|---|---|
| `MYSQL_ROOT_PASSWORD`, `MYSQL_PASSWORD` | dois segredos diferentes |
| `JWT_SIGNING_KEY` | um segredo, 32 caracteres ou mais |
| `STOREFRONT_ORIGIN` | `https://loja.<domínio>` |
| `R2_ACCOUNT_ID` | da seção 1.1: só os 32 caracteres do Account ID, sem `https://` nem `.r2.cloudflarestorage.com` (a URL que a tela do token mostra é montada a partir dele) |
| `R2_JURISDICTION` | só se o bucket foi criado numa jurisdição: `eu`, `fedramp` ou `us`. Aparece no endereço do bucket no painel (`/r2/<jurisdição>/buckets/`) e ao lado do registro `img.` no DNS. Sem ela, todo envio de imagem a um bucket com jurisdição falha com *Access Denied* |
| `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY` | da seção 1.1 (32 e 64 caracteres) |
| `R2_PUBLIC_BASE_URL` | `https://img.<domínio>` |
| `CLOUDFLARE_TUNNEL_TOKEN` | da seção 1.3 |
| `ADMIN_SEED_PASSWORD` | a senha do primeiro admin; apague a linha depois do primeiro login |
| `STORE_NAME` e os outros `STORE_*` | a primeira configuração da loja, mudável depois pelo admin |
| `STORE_ADDRESS`, `STORE_CITY`, `STORE_PHONE`, `STORE_EMAIL` | como chegar e falar com a loja: página de contato, rodapé e "Sobre" |
| `STORE_MAP_QUERY` | o que o mapa procura; vazio usa endereço + cidade, e coordenadas (`-25.4372,-54.4167`) dão o ponto exato |
| `BACKUP_R2_BUCKET`, `BACKUP_R2_ACCESS_KEY_ID`, `BACKUP_R2_SECRET_ACCESS_KEY` | da seção 1.2 |
| `BACKUP_R2_JURISDICTION` | a jurisdição do bucket de backup, se ele tiver uma; independente da `R2_JURISDICTION` das imagens. Vazio para nenhuma |

O arquivo é do usuário `deploy`, com modo 600. Ele nunca vai para o git nem para
o GitHub.

---

## 3. GitHub

### 3.1 O ambiente `production` e os segredos

**Settings › Environments › New environment:** `production`. Nele, em
*Environment secrets*:

| Segredo | Valor |
|---|---|
| `LIGHTSAIL_SSH_KEY` | o conteúdo inteiro de `storefront-deploy` (a chave **privada**) |
| `CLOUDFLARE_API_TOKEN` | o token do Pages, da seção 1.5 |

Só os jobs de deploy abrem esse ambiente. Se quiser aprovar cada deploy antes de
ele rodar, ligue *Required reviewers* ali mesmo; e em *Deployment branches*,
deixe só a `main`.

### 3.2 As variáveis

**Settings › Secrets and variables › Actions › Variables**, no **repositório**,
não no ambiente: o workflow decide pelo valor delas se roda cada parte, e
nesse momento as do ambiente ainda não foram carregadas.

| Variável | Valor |
|---|---|
| `LIGHTSAIL_HOST` | o IP estático |
| `LIGHTSAIL_KNOWN_HOSTS` | `<IP estático> ssh-ed25519 AAAA...`: a linha do fim do `cloud-init-output.log`, com o IP no lugar de `<static IP>` |
| `API_BASE_URL` | `https://api.<domínio>` (sem barra no fim) |
| `STOREFRONT_URL` | `https://loja.<domínio>` |
| `PAGES_PROJECT` | `storefront` |
| `CLOUDFLARE_ACCOUNT_ID` | o Account ID |
| `ENABLED_LOCALES` | o mesmo valor do `.env` da VPS; não crie se ele estiver vazio |

Sem `LIGHTSAIL_HOST`, a parte da API é pulada; sem `PAGES_PROJECT`, a do Pages.
Pulada, não falha: dá para configurar uma de cada vez.

`LIGHTSAIL_KNOWN_HOSTS` fixa a identidade da VPS. O deploy recusa um servidor
que responda com outra chave, em vez de confiar no primeiro que atender.

### 3.3 As imagens

Ficam no GHCR do dono do repositório (`ghcr.io/eduardohanacleto/storefront-*`).
Nada a configurar: o deploy entrega à VPS o token do próprio job, que lê os
pacotes mesmo privados e expira com ele. A VPS não guarda credencial do GHCR.

---

## 4. O primeiro deploy

Faça merge na `main`. Em **Actions › Release**, a sequência é CI, imagens, depois
**Deploy**: API (Lightsail), depois Storefront (Cloudflare Pages).

Na VPS, cada deploy:

1. busca a `main` no GitHub e confere que ela contém o commit;
2. tira `deploy/lightsail/` daquele commit para `/opt/storefront/releases/<commit>`;
3. baixa as imagens `sha-<commit>` e faz o dump do banco, se ele já existir;
4. sobe banco, migrations e API, e espera `/health/ready` por até 5 minutos;
5. se a API não ficar saudável, **volta sozinho para a versão anterior** e o job
   fica vermelho; se ficar, sobe o Tunnel e aponta `/opt/storefront/current`
   para a nova versão.

Depois, o workflow confere `https://api.<domínio>/health/ready` de fora, pela
Cloudflare. É o que pega um Tunnel caído, e então publica o SPA no Pages.

No primeiro, o banco nasce vazio: as migrations criam o esquema, e a API cria o
admin (`ADMIN_SEED_*`) e a primeira configuração da loja (`STORE_*`). Entre em
`https://loja.<domínio>/login` e, em seguida, apague `ADMIN_SEED_PASSWORD` do
`.env`: ele só é lido com a tabela de usuários vazia, mas não precisa ficar ali.

### Conferir

```bash
# A leitura pública vem da borda depois da primeira vez:
curl -sI https://api.<domínio>/api/v1/store-settings | grep -i -E 'cf-cache-status|cache-control'
#   cache-control: public, max-age=15, s-maxage=45
#   cf-cache-status: MISS   (primeira)  →  HIT  (repetindo dentro de 45 s)

# O admin nunca:
curl -sI https://api.<domínio>/api/v1/categories | grep -i -E 'cf-cache-status|cache-control'
#   cache-control: no-store
#   cf-cache-status: DYNAMIC
```

Na VPS, o MySQL leu o `low-memory.cnf` se a resposta for `8.4.x 256 0 40`
(os padrões, `128 1 151`, querem dizer que o arquivo foi ignorado):

```bash
sudo -u deploy /opt/storefront/current/bin/storefront-compose exec -T db \
  sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot -N -e "SELECT VERSION(), @@innodb_buffer_pool_size DIV 1048576, @@performance_schema, @@max_connections"'
```

Depois, entre no admin, crie uma promoção com imagem e confirme que a URL da
imagem começa por `https://img.<domínio>/`.

### Se o deploy parar em `docker login ghcr.io` com `denied: denied`

A VPS foi preparada com um `storefront-deploy` anterior à correção do token JWT
do GitHub (veja o CHANGELOG). Ele tira os pontos do token, e o GHCR o recusa. O
deploy só troca o script depois de dar certo, então corrija a cópia da VPS uma
vez:

```bash
sudo -u deploy sed -i 's|A-Za-z0-9_]/}|A-Za-z0-9._-]/}|' /opt/storefront/bin/storefront-deploy
grep -n 'token=\${token' /opt/storefront/bin/storefront-deploy
#   67:token=${token//[^A-Za-z0-9._-]/}
```

Depois rode de novo **Actions › Deploy** com o commit mais recente da `main`.

---

## 5. No dia a dia

### Implantar

Merge na `main`. Não há passo manual.

### Voltar a uma versão anterior

**Actions › Deploy › Run workflow**, com o commit (os 40 caracteres) da versão
para a qual voltar; o histórico do **Release** mostra cada um. As imagens já
estão no GHCR: nada é reconstruído, e a API volta em cerca de um minuto. A vitrine
é reconstruída daquele commit.

Migrations **não** são desfeitas: a API antiga roda sobre o esquema novo. Isso é
seguro enquanto a migration só acrescenta, porque uma coluna ou tabela que a
versão antiga não conhece ela ignora. Uma migration que remove ou renomeia tem
de ir em duas versões: primeiro o código que para de usar, depois a migration que
remove. Fora disso, a volta é pelo dump feito antes do deploy (abaixo).

### Ver o que está rodando

Conectado como `ubuntu` (o usuário do painel):

```bash
sudo -u deploy /opt/storefront/current/bin/storefront-compose ps
sudo -u deploy /opt/storefront/current/bin/storefront-compose logs -f api
sudo -u deploy cat /opt/storefront/state/history   # cada deploy: data e commit
```

### Implantar pela própria VPS

Se o GitHub estiver fora do ar, mas o GHCR não:

```bash
sudo -u deploy /opt/storefront/bin/storefront-deploy deploy <commit>
```

Com os pacotes privados, faça antes um `docker login ghcr.io` como `deploy`, com
um token de leitura de pacotes.

### Backups

| Quando | Onde | Quanto tempo |
|---|---|---|
| antes de cada deploy | `/opt/storefront/backups/*-pre-<commit>.sql.gz` | `BACKUP_RETENTION_DAYS` (14) |
| todo dia, 03:30 UTC | o mesmo, `*-daily.sql.gz`, e uma cópia em `BACKUP_R2_BUCKET/db/` | 14 dias no disco; no R2, a regra da seção 1.2 |
| todo dia | snapshot da instância inteira, no Lightsail | 7 dias |

```bash
systemctl list-timers storefront-backup.timer     # quando roda o próximo
sudo systemctl start storefront-backup.service    # um agora
journalctl -u storefront-backup.service -n 20     # como foi o último
```

**Restaurar** um dump (por cima do banco atual). Os dumps são do usuário
`deploy`, com modo 600, daí o `sudo` na leitura:

```bash
sudo -u deploy ls /opt/storefront/backups
sudo -u deploy gunzip -c /opt/storefront/backups/<arquivo>.sql.gz \
  | sudo -u deploy /opt/storefront/current/bin/storefront-compose exec -T db \
      sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot "$MYSQL_DATABASE"'
```

Um dump do R2 se baixa pelo painel (o bucket › o objeto › *Download*) ou com
qualquer cliente S3. Teste a restauração antes de precisar dela.

**Uma imagem apagada do bucket** é percebida pela própria API: a cada 6 horas, e
sempre que ela sobe, cada arquivo é conferido (`Media__AuditIntervalHours` muda o
intervalo; zero desliga). O que sumiu ganha o selo "sem imagem" no admin e entra
no alerta, e o log diz qual arquivo foi. Para restaurar, edite a promoção e use
**Trocar imagem** com o mesmo arquivo: a API reconhece os bytes, grava o objeto
outra vez com uma chave nova e move para ela todas as promoções que usavam a
imagem. Na vitrine, a troca aparece em até ~1 minuto, o tempo do cache da borda.

### Atualizações do servidor

As de segurança do Ubuntu são automáticas, com reboot às 06:00 UTC quando o
kernel pede; os containers voltam sozinhos. O Docker vem de outro repositório e
**não** se atualiza sozinho: uma vez por mês, `sudo apt update && sudo apt upgrade`.
O `live-restore` do daemon mantém os containers de pé enquanto ele reinicia.

### Trocar a chave do deploy

Gere outra (seção 2.1), troque a linha da antiga em
`/home/deploy/.ssh/authorized_keys` mantendo o prefixo
`restrict,command="/opt/storefront/bin/storefront-deploy"`, e atualize o segredo
`LIGHTSAIL_SSH_KEY`.

---

## 6. Migrar uma instalação existente

**Banco.** No servidor antigo, faça um dump:
`docker compose exec db mysqldump -uroot -p --single-transaction <banco> > dump.sql`.
Depois do primeiro deploy na VPS, restaure com o comando da seção 5. Um dump do
MySQL 8.0 entra no 8.4 sem conversão.

**Uma instalação que já roda MySQL 8.0 com volume próprio** é atualizada no lugar
na primeira subida do 8.4, sem volta. O deploy faz o dump antes; numa instalação
fora deste fluxo, faça você.

**Imagens.** O caminho no banco não muda — o objeto no R2 usa a mesma chave
(`images/promotions/<arquivo>`). Copie a pasta do volume antigo para o bucket com
qualquer cliente S3, por exemplo:

```bash
aws s3 sync ./images/promotions s3://storefront-images/images/promotions \
  --endpoint-url https://<account-id>.r2.cloudflarestorage.com \
  --cache-control "public, max-age=31536000, immutable"
```

Num bucket com jurisdição, o endereço leva ela antes de `.r2`:
`https://<account-id>.us.r2.cloudflarestorage.com`.

---

## 7. Simular tudo isso na máquina

```powershell
.\scripts\cloud-local-up.ps1
```

`deploy/local-cloud/` sobe a mesma divisão sem conta na Cloudflare: API e MySQL
(com o mesmo `low-memory.cnf`), MinIO no lugar do R2 e o emulador oficial do
Pages servindo o SPA em outra origem.

| | Local | Produção |
|---|---|---|
| Vitrine | http://127.0.0.1:8788 | https://loja.&lt;domínio&gt; |
| API | http://127.0.0.1:5101 | https://api.&lt;domínio&gt; |
| Imagens | http://127.0.0.1:9100/storefront-images/... | https://img.&lt;domínio&gt;/... |

O que **não** dá para simular é o cache da borda em si; os testes de integração
(`EdgeCachingTests`) fixam os cabeçalhos que o dirigem.

Nem o login do admin no Safari ao recarregar a página: o cookie de sessão é
`Secure` e a simulação roda em http. O Chromium abre exceção para `127.0.0.1`
e manda o cookie; o WebKit o guarda, mas só o envia por HTTPS, então no
Safari (e no projeto `mobile-safari` do Playwright) recarregar o admin na
simulação volta para o login. Em produção, tudo é HTTPS.
