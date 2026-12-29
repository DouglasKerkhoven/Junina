# Fase 2.0.3 — Homologação Edge

## Ambiente e execução

O workflow OIDC homologation utiliza Keycloak 26.6.4, HTTPS com CA temporária, SQLite sintético e containers isolados. O frontend é fixado por SHA. O laboratório provisiona quatro usuários humanos, clientes Edge A e B ativos, C suspenso e U sem registro. Os segredos são gerados aleatoriamente no ambiente descartável. O provisionamento consulta o identificador real de cada service account e atribui permissões explícitas no registro do servidor.

Executar o workflow na branch de trabalho. Os testes edge_tests.py verificam emissão client credentials, audiência exclusiva, separação humana e Edge, permissões mínimas, negação de clientes desconhecidos, suspensão, rotação e revogação com tokens ainda válidos. Os testes anteriores de autorização, OIDC e navegador continuam habilitados. A auditoria de logs verifica JWT, códigos, chaves e segredos, inclusive o segredo rotacionado.

## Resultados

O commit [d5584df](https://github.com/DouglasKerkhoven/Junina/commit/d5584dfe66bed295678b5c966389ea75eda91944) concluiu o [CI backend](https://github.com/DouglasKerkhoven/Junina/actions/runs/52580858232) e a [homologação OIDC](https://github.com/DouglasKerkhoven/Junina/actions/runs/52580858074). O frontend fixado em [835cd53](https://github.com/DouglasKerkhoven/Junina_Front/commit/835cd533fc7fd28578564f7e62374ce64bd5ee41) tem [CI aprovado](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/52532685610).

| Verificação | Aprovados | Falhos | Não executados |
|---|---:|---:|---:|
| Backend | 103 | 0 | 0 |
| Frontend | 48 | 0 | 0 |
| Smoke login | 2 | 0 | 0 |
| Autorização comercial | 11 | 0 | 0 |
| Edge | 9 | 0 | 0 |
| Playwright | 15 | 0 | 0 |
| OIDC e API | 15 | 0 | 0 |
| Auditoria de logs | 4 | 0 | 0 |

A limpeza do projeto Compose e do diretório temporário foi confirmada. O CI executou restore, build Release, testes, listagem de migrations sem conexão e geração e validação do script SQL. O commit de documentação repete a validação. Os logs registraram avisos de nulabilidade no build.

A rotação rejeitou o segredo antigo para novas emissões e aceitou o novo. O token antigo permaneceu aceito enquanto o dispositivo estava ativo. Após mudança do registro, os tokens anteriores foram negados para o dispositivo revogado e o suspenso. O teste invalida eventual segredo secundário retido pelo provedor. O primeiro ensaio de rotação falhou e a verificação foi ajustada para considerar essa invalidação explícita.

## Limitações

O registro temporário é um snapshot de configuração. Alterações são aplicadas por recriação da API descartável. A rotação do segredo não revoga tokens existentes. O teste altera o estado do registro e verifica a negação desses tokens. Não há sincronização comercial, licenciamento ou validação de integridade de hardware. Nenhum banco operacional participa do laboratório.
