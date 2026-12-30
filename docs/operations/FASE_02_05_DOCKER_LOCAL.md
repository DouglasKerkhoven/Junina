# Docker local — Fase 2.0.5

## Ambiente isolado no Windows

Use um checkout independente em WSL da branch `feature/fase-00-baseline`. Mantenha o laboratório existente e seus volumes, certificados e credenciais intactos. Prepare também um checkout do frontend no SHA `835cd533fc7fd28578564f7e62374ce64bd5ee41`.

São necessários Docker Compose, Git, Python 3, OpenSSL e Chromium do Playwright. As portas padrão de host são 7443, 7444, 7445, 7446 e 8443. As portas novas admitem `OFFLINE_EDGE_PORT` e `OFFLINE_CLOUD_PORT`. O issuer e os redirecionamentos existentes exigem consistência com 8443 e 7443. Se as portas base estiverem ocupadas, use um host ou VM isolado. A preparação recusa portas ocupadas.

## Inicialização

Na raiz do checkout exclusivo, siga também a configuração de confiança NSS do workflow. O nome `id.junina.test` deve resolver para o host local no navegador isolado. A CA descartável é gerada pela preparação. Não desabilite TLS e evite instalar a CA em um perfil compartilhado.

```bash
python3 homologation/prepare.py --frontend /caminho/Junina_Front
python3 -m venv homologation/.work/venv
homologation/.work/venv/bin/pip install playwright==1.57.0 requests==2.32.5
PLAYWRIGHT_BROWSERS_PATH="$PWD/homologation/.work/pw-browsers" homologation/.work/venv/bin/python -m playwright install chromium
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml up -d keycloak
homologation/.work/venv/bin/python homologation/configure_grants.py
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml -f homologation/.work/grants.yml up -d --build
```

Configure o perfil NSS isolado e as variáveis `HOME` e `PLAYWRIGHT_BROWSERS_PATH` conforme `.github/workflows/oidc-homolog.yml`. Os scripts verificam a CA gerada. O comando de preparação cria um nome Compose aleatório e um diretório `homologation/.work` exclusivo. Ele recusa um diretório de trabalho existente.

## Saúde e testes

Execute os testes anteriores na ordem do workflow. Depois, inicie os serviços offline.

```bash
docker compose --env-file homologation/.work/runtime.env \
  -f homologation/compose.yml -f homologation/.work/grants.yml \
  -f homologation/compose.offline.yml -f homologation/.work/offline-grants.yml \
  up -d --build --no-deps offline-cloud offline-edge offline-relay
homologation/.work/venv/bin/python homologation/offline_tests.py
homologation/.work/venv/bin/python homologation/security_audit_tests.py
python3 homologation/audit_logs.py
```

Os endpoints HTTPS `/health` dos serviços de laboratório verificam disponibilidade. O teste offline desconecta e reconecta somente o Edge do projeto descartável. O teste de auditoria recria a API desse mesmo projeto com exportação temporária. Os resultados sanitizados ficam em `homologation/.work/*-results.json` e `security-audit-counts.json`. Os eventos brutos não são publicados.

## SQLite no Windows

Os testes criam bancos temporários. A conexão SQLite com pooling pode manter handles após Dispose no Windows. As conexões de arquivos temporários dos testes afetados usam `Pooling=False`. A leitura de hash de uma fixture WAL permite compartilhamento de leitura e escrita durante a janela sem alterações. A limpeza continua limitada aos diretórios criados pelo teste. Não há exclusão global de arquivos SQLite.

## Encerramento controlado

Confira o marcador e o nome `COMPOSE_PROJECT_NAME` em `homologation/.work/runtime.env`. Inspecione os recursos desse projeto antes de qualquer remoção. O procedimento local não executa limpeza automática. O script `homologation/cleanup.py` remove containers, volumes e o diretório do projeto descartável quando executado explicitamente. Preserve todos os demais projetos e certificados.
