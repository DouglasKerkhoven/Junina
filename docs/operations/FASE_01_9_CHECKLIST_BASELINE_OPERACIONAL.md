# Fase 1.9 — Checklist de baseline operacional SQLite

## Objetivo e restrições

Este checklist organiza a coleta de evidência para determinar qual SQLite a aplicação operacional realmente utiliza e se há backup/restauração confiáveis. Ele não é prova de que qualquer banco esteja ativo e não autoriza acesso, cópia, backup, DatabaseTools ou migration.

Não acessar banco operacional nesta fase. Não solicitar credenciais. Não executar comandos operacionais. Não abrir ou copiar itens.db, itens.db-wal, itens.db-shm ou qualquer arquivo de produção. O responsável pelo ambiente deverá preencher as colunas de declaração e evidência em processo autorizado, redigindo segredos e dados pessoais.

Branch backend de referência feature/fase-00-baseline, HEAD esperado 847cb52e8043754391bc466fca4ec5b008be94c8.

## Categorias de evidência

- **Evidência encontrada no repositório:** configuração declarativa/código observado; não comprova runtime.
- **Informação declarada pelo responsável:** resposta identificada de operador/owner, ainda sem confirmação técnica independente.
- **Evidência obtida no ambiente:** saída/referência observada pelo operador autorizado no ambiente real, com timestamp e origem; ocultar segredos.
- **Desconhecido / pendente:** não foi fornecida confirmação.

Nenhuma linha abaixo está confirmada no ambiente. É possível que uma linha tenha evidência de código e, ao mesmo tempo, estado de ambiente desconhecido. Não substituir um estado por outro.

## Evidências encontradas no repositório

A revisão do branch mostra:

- Program.cs usa Data Source=itens.db, string relativa ao CWD do processo.
- curitibano.microservico.junina.csproj inclui itens.db com CopyToOutputDirectory=PreserveNewest.
- Dockerfile final usa WORKDIR /app e inicia a DLL por ENTRYPOINT.
- Manifest/docker-compose.yml declara bind literal ./Junina/itens.db:/app/itens.db. O source absoluto depende do compose file, project directory e argumentos de execução reais.
- Compose não declara mount explícito para itens.db-wal ou itens.db-shm.
- O inventário do Git mostra nomes versionados itens.db, itens.db-wal e itens.db-shm na raiz. Nenhum conteúdo foi aberto e sua presença não identifica banco operacional.
- appsettings não tem connection string para JuninaDbContext; o código usa literal na configuração observada.
- Não há manifesto Kubernetes/Helm presente na árvore backend revisada.
- Junina.DatabaseTools possui inspect, verify, backup e restore-test para uso autorizado com path explícito. A existência dos comandos não confirma backup operacional. restore-test cria artefato temporário; backup grava destino.

## Checklist de confirmação

| # | Item | Evidência encontrada no repositório | Informação do responsável (preencher) | Evidência obtida no ambiente (referência/timestamp; sem segredos) | Categoria/status atual |
|---:|---|---|---|---|---|
| 1 | Processo/serviço que usa o banco; host/container e imagem/digest | API inicia a DLL conforme Dockerfile; runtime não observado | A preencher | A preencher | Evidência no repo; ambiente: Desconhecido / pendente |
| 2 | Diretório de trabalho efetivo | Dockerfile define /app; processo real não observado | A preencher | A preencher | Evidência no repo; ambiente: Desconhecido / pendente |
| 3 | Connection string efetiva | Código usa Data Source=itens.db; wrapper/imagem implantada não confirmados | A preencher, redigir segredo se houver | A preencher | Evidência no repo; ambiente: Desconhecido / pendente |
| 4 | Caminho absoluto real dentro do processo/container e path host | Relativo ao CWD; Compose declara bind literal | A preencher | A preencher | Evidência no repo; ambiente: Desconhecido / pendente |
| 5 | Volume/bind mount usado e persistência | Mount declarado em Compose; não prova mount ativo nem host source correto | A preencher | A preencher | Evidência no repo; ambiente: Desconhecido / pendente |
| 6 | Existência e localização de -wal/-shm, journal mode e escritor ativo | Sidecars versionados no repo; Compose não os declara | A preencher | A preencher | Evidência no repo; ambiente: Desconhecido / pendente |
| 7 | Quantidade real de instâncias e política de escala | Manifest declara um serviço sem réplica explícita | A preencher | A preencher | Evidência no repo; ambiente: Desconhecido / pendente |
| 8 | Responsável/custodiante técnico e responsável de negócio | Nenhum identificado no código/documentação | A preencher | A preencher | Desconhecido / pendente |
| 9 | Rotina de backup, método SQLite e última execução bem-sucedida | DatabaseTools está disponível; execução operacional não ocorreu | A preencher | A preencher | Desconhecido / pendente |
| 10 | Retenção, frequência e política de expiração | Nenhuma política operacional confirmada | A preencher | A preencher | Desconhecido / pendente |
| 11 | Localização independente do backup e controle de acesso | Nenhuma cópia operacional identificada | A preencher | A preencher | Desconhecido / pendente |
| 12 | Teste de restauração, resultado e data | Testes automatizados sintéticos existem; não são restore de backup operacional | A preencher | A preencher | Desconhecido / pendente |
| 13 | Procedimento de recuperação, RPO/RTO, fencing e aprovação | Fase 1.8 contém propostas, não valores aprovados | A preencher | A preencher | Desconhecido / pendente |

## Critérios para fechar cada linha

1. Identificar o sistema/ambiente de forma inequívoca: desenvolvimento, homologação ou produção; organização/conta e região; data/hora UTC e pessoa responsável.
2. Preservar caminho do processo e host do bind em evidência protegida; em saída compartilhada redigir nomes internos sensíveis sem perder correspondência.
3. Confirmar que a imagem/código usado no processo corresponde à versão declarada; não inferir pelo branch do repositório.
4. Confirmar que mount target real aponta para o arquivo que o processo resolve após CWD e configuração efetivos.
5. Identificar WAL/SHM e conexões escritoras sem remover ou copiar arquivos sidecar.
6. Separar “responsável declarou” de “operador observou”; guardar origem da evidência e responsável por sua integridade.
7. Para backup existente, registrar metadata/location, método, data, tamanho e SHA-256 sob política de acesso. A coleta desta evidência não foi executada por esta fase.
8. Para restauração, registrar ambiente isolado, versão, hash de entrada/saída, integrity/FK check, dados/contagens reconciliados, resultado, duração e responsável. Não rodar restore-test contra arquivo ativo.
9. Definir janela de restauração, fonte autoritativa, plano de rollback e condições para retomar escritores. Não fazer migration como parte da coleta.
10. Obter autorização específica antes de qualquer futura inspeção que abra o arquivo SQLite, mesmo que a ferramenta use modo somente leitura.

## Condição de baseline

O baseline só pode ser chamado de confirmado operacionalmente após as evidências de ambiente das linhas 1–13 serem registradas/revisadas pelo owner designado. A existência do arquivo no Git, string Data Source, configuração Compose, CI verde ou DatabaseTools não fecha o checklist. Até lá, status geral: **Desconhecido / pendente**.

Este checklist não executou comandos de shell/container/SQLite no ambiente operacional, não leu/copied database files e não aplicou migrations.
