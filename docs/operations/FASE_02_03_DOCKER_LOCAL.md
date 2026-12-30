# Fase 2.0.3 — Laboratório Docker local

## Preparação no Windows

Use uma VM ou ambiente WSL separado com Docker Desktop integrado, Git, Python 3, venv, OpenSSL e dependências do Playwright Chromium. Em PowerShell, confira `docker context show`, `docker ps --format "table {{.Names}}\\t{{.Ports}}"`, `docker volume ls` e `Get-NetTCPConnection -State Listen`. Identifique o laboratório existente e seus volumes. Não pare serviços nem reutilize volumes. As portas 7443, 7444 e 8443 devem estar livres no host e no ambiente WSL. Se estiverem ocupadas, use uma VM ou host separado com Docker próprio. O laboratório usa portas fixas.

Abra um ambiente WSL com `wsl -d Ubuntu`. Os comandos abaixo são executados no shell Linux desse ambiente isolado. Use um diretório novo e mantenha o laboratório anterior intacto.

```bash
mkdir -p "$HOME/junina-labs"
cd "$HOME/junina-labs"
git clone --branch feature/fase-00-baseline --single-branch https://github.com/DouglasKerkhoven/Junina.git junina-edge-203
git clone --no-checkout https://github.com/DouglasKerkhoven/Junina_Front.git junina-front-edge-203
git -C junina-front-edge-203 checkout --detach 835cd533fc7fd28578564f7e62374ce64bd5ee41
git -C junina-edge-203 rev-parse HEAD
cd junina-edge-203
python3 homologation/prepare.py --frontend "$HOME/junina-labs/junina-front-edge-203"
python3 -m venv homologation/.work/venv
homologation/.work/venv/bin/pip install playwright==1.57.0 requests==2.32.5
PLAYWRIGHT_BROWSERS_PATH="$PWD/homologation/.work/pw-browsers" homologation/.work/venv/bin/python -m playwright install --with-deps chromium
mkdir -p homologation/.work/browser-home/.pki/nssdb
certutil -N --empty-password -d "sql:$PWD/homologation/.work/browser-home/.pki/nssdb"
certutil -A -d "sql:$PWD/homologation/.work/browser-home/.pki/nssdb" -n junina-edge-local -t "C,," -i homologation/.work/tls/ca.crt
```

Instale o pacote `libnss3-tools` se necessário. O preparo gera certificados e credenciais exclusivamente no diretório novo. Ele recusa diretório de trabalho existente e portas ocupadas. Não execute `docker compose config` ou comandos que imprimam variáveis de ambiente. Não desabilite TLS ou validação de tokens.

## Inicialização e testes

```bash
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml up -d keycloak
homologation/.work/venv/bin/python homologation/configure_grants.py
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml -f homologation/.work/grants.yml up -d --build
export DOCKER_CONFIG="$HOME/.docker"
export HOME="$PWD/homologation/.work/browser-home"
export PLAYWRIGHT_BROWSERS_PATH="$PWD/homologation/.work/pw-browsers"
homologation/.work/venv/bin/python homologation/browser_tests.py --smoke
homologation/.work/venv/bin/python homologation/authorization_tests.py
homologation/.work/venv/bin/python homologation/edge_tests.py
homologation/.work/venv/bin/python homologation/browser_tests.py
homologation/.work/venv/bin/python homologation/oidc_tests.py
python3 homologation/audit_logs.py
```

O caminho DOCKER_CONFIG preserva a configuração do Docker durante os testes de navegador. O nome de projeto é aleatório e consta no arquivo privado runtime.env. Os volumes são exclusivos desse projeto. Verifique a saída sanitizada e o resultado de cada comando. O teste OIDC inclui espera pela expiração e atualização de chaves.

## Encerramento controlado

Nenhuma limpeza é executada automaticamente por este procedimento local. Preserve os recursos se precisar investigar. Antes de remover, confira o nome do projeto em runtime.env sem exibir o restante e confirme que corresponde somente ao laboratório novo. O script abaixo remove o projeto e seus volumes, além do diretório temporário marcado. Execute apenas se esses dados descartáveis puderem ser eliminados.

```bash
python3 homologation/cleanup.py
```

O script recusa diretórios sem o marcador e nomes de projeto fora do padrão. Nunca use `docker system prune` ou `docker volume prune` para este procedimento.
