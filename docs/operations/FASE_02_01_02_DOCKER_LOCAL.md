# Docker local de homologação

Use um ambiente Linux com Docker Compose, Python, OpenSSL e os pré-requisitos do laboratório OIDC. Execute os comandos a partir do backend. O frontend deve estar no commit fixado pelo workflow.

```sh
python3 homologation/prepare.py --frontend /caminho/Junina_Front
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml up -d keycloak
python3 homologation/configure_grants.py
docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml -f homologation/.work/grants.yml up -d --build
python3 homologation/tenant_tests.py
python3 homologation/cleanup.py
```

Use o ambiente virtual e os certificados de confiança descritos no workflow antes dos testes de navegador. A preparação recusa diretório .work existente. Não reutilize containers, volumes ou bancos operacionais. O arquivo de vínculos não deve ser copiado para produção. A aplicação rejeita habilitação fora de Homologation.

