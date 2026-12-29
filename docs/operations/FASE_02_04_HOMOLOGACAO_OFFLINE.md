# Homologação offline — Fase 2.0.4

## Escopo

O laboratório usa Cloud emissora, Keycloak, Edge experimental e operadores sintéticos. Os serviços de laboratório exigem ambiente Homologation e habilitação explícita. A API comercial permanece separada. Não usar estes serviços ou credenciais em produção.

## Evidências exigidas

O workflow OIDC homologation inicia serviços HTTPS com certificados descartáveis. `homologation/offline_tests.py` autentica operadores reais do Keycloak descartável, sincroniza o estado pelo cliente OAuth do dispositivo e solicita a concessão na Cloud. Um encaminhador TCP exclusivo permite acesso do host ao TLS do Edge pela rede interna, sem terminar TLS. O teste desconecta o container Edge da rede padrão do projeto e verifica via Docker que resta somente a rede interna. As sondagens feitas pelo próprio Edge devem falhar para Cloud e OIDC. O teste então cria e consome um desafio assinado, verifica operação permitida e nega outra operação, replay, adulteração e uso na API comercial.

Na reconexão, o teste verifica a recuperação da conectividade, entrega uma revogação, exige invalidação da sessão e rejeição de estado antigo. Também verifica transição e remoção de chave, negação explícita do dispositivo e expiração por relógio simulado. O relógio simulado é exclusivo do laboratório. O teste restaura a conexão de rede em bloco de finalização.

O resultado sanitizado fica em `homologation/.work/offline-results.json` e no artefato do workflow. Falha ou cenário não executado reprova a etapa. Os testes anteriores OIDC, Edge, autorização e Playwright continuam no workflow. O CI Backend executa a suíte .NET, incluindo testes determinísticos com relógio controlado.

## Execução isolada

Use um checkout exclusivo e o procedimento Windows em `FASE_02_04_DOCKER_LOCAL.md`. A sequência de referência está em `.github/workflows/oidc-homolog.yml`. Os scripts geram material descartável em `homologation/.work`, com um nome de projeto Compose aleatório. Não reutilize o diretório de trabalho de outro laboratório.

## Limitações

A prova RSA usa uma credencial sintética fora do navegador. As chaves de emissão e o estado do Edge são voláteis. A proteção contra rollback de estado e relógio é experimental e perde a memória ao reiniciar. O laboratório exige sincronização após reinício. Revogações desconhecidas não podem ser aplicadas durante a desconexão. Os resultados da desconexão são evidência somente após execução real do workflow.

## Evidências observadas

Na revisão `bdce6058f7af145eabef27a8ea7362f26c67b02b`, os seguintes workflows concluíram com sucesso.

| Validação | Resultado |
| --- | --- |
| [Backend CI](https://github.com/DouglasKerkhoven/Junina/actions/runs/52599115474) | 136 testes aprovados, zero falhas, incluindo 33 casos de segurança offline. |
| [OIDC homologation](https://github.com/DouglasKerkhoven/Junina/actions/runs/52599115461) | 40 cenários offline, 15 OIDC, 9 Edge, 11 de autorização, 15 Playwright e 2 smoke aprovados. Auditoria de logs aprovada. |
| [Frontend CI](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/52532685610) | 48 testes aprovados no SHA fixado do frontend. |

O teste offline confirmou a perda de conectividade Cloud e OIDC no Edge após desconexão da rede padrão, autenticação por prova local, negação de permissão, expiração simulada, reconexão, revogação e rotação. A execução anterior `52598490587` revelou um erro de permissão no arquivo sintético de credencial durante o teste de negação. A correção foi validada na execução acima.

O encaminhador TCP preserva o acesso do host ao Edge durante o isolamento. O teste verifica também as redes reais do container. Os resultados de CI não comprovam segurança contra controle administrativo do host.
