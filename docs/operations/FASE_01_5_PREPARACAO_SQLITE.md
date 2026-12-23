# Fase 1.5 — Preparação operacional SQLite

## Ferramenta

O projeto independente `Junina.DatabaseTools` não é registrado no startup da API e não expõe endpoints. Todos os comandos exigem caminho(s) absoluto(s) explícito(s); não há autodetecção do banco. Inspect/verify abrem em modo SQLite somente leitura. Backup usa `SqliteConnection.BackupDatabase`, compatível com WAL, recusa sobrescrita e recusa destino sob diretório de repositório.

## Comandos

Executar a partir da raiz do repositório:

```sh
dotnet run --project Junina.DatabaseTools -- inspect /absolute/path/to/database.db
dotnet run --project Junina.DatabaseTools -- verify /absolute/path/to/backup.db
dotnet run --project Junina.DatabaseTools -- backup /absolute/path/to/source.db /absolute/path/to/backup.db
dotnet run --project Junina.DatabaseTools -- restore-test /absolute/path/to/backup.db
```

A saída é JSON com caminho, tamanho, modificação UTC, versão SQLite, integrity_check, foreign_key_check, tabelas ausentes, contagens e migrations. Backup informa SHA-256 e falha se integridade ou referências falharem. restore-test cria uma cópia temporária isolada, compara integridade, migrations e contagens e remove somente a pasta temporária criada pela execução.

## Identificação do banco operacional

O operador autorizado deve identificar o arquivo ativo usando evidências do ambiente implantado: configuração efetiva, diretório de trabalho do processo/container e mounts/volumes em execução. A string relativa `Data Source=itens.db` não identifica por si só o arquivo operacional. Não usar automaticamente cópias do repositório, publicação ou container.

## Procedimento

1. Obter autorização e janela sem escritores.
2. Resolver o caminho absoluto do banco ativo via evidência do ambiente; registrar essa evidência.
3. Inspecionar o caminho explicitamente e guardar relatório.
4. Criar backup em diretório seguro externo ao repositório, com nome novo.
5. Guardar SHA-256, tamanho, timestamp e relatórios.
6. Executar verify e restore-test no backup.
7. Comparar contagens e migrations; revisar PRAGMAs e registrar aprovação.
8. Antes de qualquer migration futura, exigir backup restaurável e janela autorizada.

Checklist pré-migration: banco ativo identificado; janela sem escritores; backup consistente; hash registrado; integrity_check aprovado; foreign_key_check vazio; restore isolado aprovado; contagens e migrations registradas; plano de rollback revisado.

## Segurança e limites

Esta fase não acessou nenhum arquivo SQLite do repositório ou banco operacional, não executa migrations, não modifica configuração da API e não altera o csproj da API. A ferramenta relata falhas sem tentar reparar bancos. O relatório não lista linhas de negócio, apenas metadados e contagens. WAL é capturado pela API de backup SQLite, não por cópia do arquivo principal.


## Códigos de saída e exemplos

Todos os comandos retornam `0` quando concluem a ação/verificação, e `1` quando há erro de argumento, acesso, integridade, FK ou validação. Uso inválido sem argumentos retorna `2`. `verify` também retorna `1` se faltar tabela esperada, houver integrity_check diferente de `ok` ou qualquer linha em foreign_key_check.

Exemplo de saída (valores ilustrativos, não evidência operacional):

```json
{
  "Integrity": "ok",
  "ForeignKeyViolations": 0,
  "ItemCount": 12,
  "SaleCount": 34,
  "IdempotencyCount": 34,
  "MissingTables": []
}
```

O comando `backup` registra SHA-256 do arquivo final. A criação usa uma reserva exclusiva de destino com `FileMode.CreateNew`; um caminho existente provoca falha, inclusive em corrida concorrente. O backup em si usa `SqliteConnection.BackupDatabase`, que inclui páginas confirmadas mantidas em WAL.

## Cobertura de testes

Os testes usam somente bancos temporários sintéticos e executam o CLI como processo real. Cobrem inspect/verify, backup/restore-test, hash inalterado da origem, tabela ausente, destino preexistente e origem igual ao destino. O pipeline também compila a ferramenta como projeto da solução, executa todos os testes em Release e mantém validação de migrations.

Limitações: os testes não identificam o banco ativo do ambiente, não comprovam backup operacional e não cobrem uma falha física de disco durante a escrita do backup. O operador autorizado ainda precisa identificar o arquivo ativo com evidência ambiental, executar os comandos em caminho explícito e guardar os relatórios e hash.
