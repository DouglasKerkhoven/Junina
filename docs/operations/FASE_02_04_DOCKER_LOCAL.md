# Docker local — Fase 2.0.4

## Preparação no Windows

Use um checkout separado da branch `feature/fase-00-baseline` e um checkout do frontend no SHA `835cd533fc7fd28578564f7e62374ce64bd5ee41`. Execute os comandos em uma distribuição WSL com Docker Compose, Git, Python 3 e OpenSSL. O laboratório existente deve permanecer intacto.

A preparação usa as portas locais 7443, 7444, 7445, 7446 e 8443 e recusa portas ocupadas. O issuer é `https://id.junina.test:8443/realms/junina-homolog`. Os novos serviços permitem mapear as portas de host com `OFFLINE_EDGE_PORT` e `OFFLINE_CLOUD_PORT`. Os testes automatizados usam as portas padrão. O issuer, as URIs de redirecionamento e os certificados do laboratório existente precisam permanecer consistentes. Se as portas base estiverem ocupadas pelo laboratório anterior, use um host ou VM isolado com portas próprias. Não pare containers existentes.

## Execução

Na raiz do checkout exclusivo, com o frontend fixado em outro diretório, siga a preparação do workflow. O caminho abaixo é um exemplo e deve apontar para o checkout fixado.

```bash
python3 homologation/prepare.py --frontend /caminho/Junina_Front
python3 -m venv homologation/.work/venv
homologation/.work/venv/bin/pip install playwright==1.57.0 requests==2.32.5
PLAYWRIGHT_BROWSERS_PATH="$PWD/homologation/.work/pw-browsers" homologation/.work/venv/bin/python -m playwright install chromium
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml up -d keycloak
homologation/.work/venv/bin/python homologation/configure_grants.py
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml -f homologation/.work/grants.yml -f homologation/compose.offline.yml -f homologation/.work/offline-grants.yml up -d --build
PLAYWRIGHT_BROWSERS_PATH="$PWD/homologation/.work/pw-browsers" homologation/.work/venv/bin/python homologation/offline_tests.py
```

Para login pelo navegador, configure a resolução de `id.junina.test` para o host local e confie na CA descartável somente em um perfil de navegador isolado. Consulte o workflow para a configuração NSS usada no CI. Os scripts HTTP verificam a CA gerada e resolvem o nome localmente. Não desative validação TLS. A preparação cria certificados e segredos novos no diretório exclusivo. Não copie credenciais para o repositório.

## Encerramento controlado

O procedimento não executa limpeza automática no ambiente local. Antes de qualquer remoção, confira o nome `COMPOSE_PROJECT_NAME` em `homologation/.work/runtime.env`, o marcador `junina-homolog-v1` e os recursos associados ao projeto. O script `homologation/cleanup.py` remove containers, volumes e diretório apenas do projeto descartável identificado. Execute-o somente após confirmar que esse laboratório pode ser apagado. Preserve os demais projetos, volumes e certificados.

## Limitações

A homologação utiliza portas locais e rede Docker. O teste de desconexão altera apenas a conexão de rede do container Edge do projeto descartável. Em Docker Desktop, execute em um ambiente em que o usuário WSL tenha acesso ao daemon. O laboratório não provisiona credenciais humanas de produção nem comprova resistência a administradores do host.
