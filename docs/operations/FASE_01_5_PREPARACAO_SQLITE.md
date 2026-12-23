# Fase 1.5 — Preparação operacional SQLite

## Ferramenta

`Junina.DatabaseTools` é um projeto CLI independente. Não é registrado no startup da API, não inicia a API e não expõe endpoints. Nenhum comando aplica migrations. Todos exigem caminho absoluto explícito; não há autodetecção de banco.

`inspect` e `verify` abrem a origem em modo SQLite somente leitura. Ambos executam `PRAGMA integrity_check` e `PRAGMA foreign_key_check`, relatam tabelas esperadas ausentes, esquema e hashes de conteúdo lógico sem imprimir linhas de negócio. Um resultado não íntegro ou com FK inválida retorna código diferente de zero.

## Pré-requisitos e comandos

.NET SDK 10 e acesso de leitura ao arquivo de origem. Para backup, o operador também precisa de permissão de escrita no diretório de destino. Os caminhos abaixo são exemplos e devem ser substituídos por caminhos absolutos confirmados no ambiente:

```sh
dotnet run --project Junina.DatabaseTools -- inspect "/srv/junina/itens.db"
dotnet run --project Junina.DatabaseTools -- verify "/srv/backup/junina/itens-backup.db"
dotnet run --project Junina.DatabaseTools -- backup "/srv/junina/itens.db" "/srv/backup/junina/itens-2026-12-23.db"
dotnet run --project Junina.DatabaseTools -- restore-test "/srv/backup/junina/itens-2026-12-23.db"
```

O CI compila a solução e o projeto DatabaseTools explicitamente em Release, executa a suíte com saída TRX, lista migrations EF, gera o script e verifica marcadores esperados.

## Resultados e códigos de saída

- `0`: inspect/verify aprovados, backup concluído e verificado, ou restore-test equivalente.
- `1`: caminho inválido/inexistente, acesso negado, SQLite corrompido, integrity/FK inválida, tabelas ausentes, destino existente, origem igual ao destino ou divergência no backup/restauração.
- `2`: uso inválido por argumentos insuficientes.

Os erros são curtos e não incluem stack trace. Os relatórios podem conter caminhos, versão SQLite, metadados, nomes de tabelas, migrations, hashes e contagens; não incluem valores de linhas. Trate o caminho do ambiente e o SHA-256 como dados operacionais e armazene-os de acordo com a política local.

Exemplo ilustrativo de verify válido:

```json
{
  "Integrity": "ok",
  "ForeignKeyViolations": 0,
  "MissingTables": [],
  "SchemaHash": "…",
  "TableHashes": { "Itens": "…", "Venda": "…" }
}
```

O hash de backup é SHA-256 do arquivo final. Para conferência independente, compare-o com `sha256sum /absolute/path/to/backup.db` (Linux) ou `Get-FileHash -Algorithm SHA256 -LiteralPath 'C:\\absolute\\path\\backup.db'` (PowerShell).

## Estratégias de segurança e integridade

- Backup usa `SqliteConnection.BackupDatabase`, que lê uma visão consistente do SQLite e inclui transações confirmadas ainda presentes no WAL.
- O destino é reservado atomicamente por `FileMode.CreateNew`; nunca há sobrescrita concorrente. Em falha, a ferramenta remove apenas o destino que ela própria reservou. Caminhos sob repositório são recusados.
- Antes de concluir, a ferramenta verifica integridade e FKs da origem e do backup.
- `restore-test` cria diretório exclusivo em `Path.GetTempPath()`, executa o backup SQLite, compara hash do esquema, histórico de migrations, conjunto de tabelas e hash determinístico dos valores de todas as tabelas. Cada célula é codificada com tipo e comprimento; linhas são ordenadas por hash, então a ordem física não influencia o resultado. BLOB, NULL, texto e números são distinguidos. Só a pasta temporária criada pela execução é removida.
- A equivalência lógica não compara o arquivo SQLite byte a byte: ordenação/páginas/WAL podem diferir mesmo quando schema e registros são iguais. Arquivos `-shm` são estruturas de coordenação voláteis; testes WAL confirmam conteúdo lógico e preservação do arquivo principal/WAL, não exigem bytes de SHM constantes.

## Procedimento operacional de backup e validação

1. Identificar banco ativo com evidência do ambiente implantado: configuração efetiva, diretório do processo/container e mounts/volumes em execução. `Data Source=itens.db` sozinho não identifica o arquivo ativo.
2. Identificar responsável pelo banco e obter janela aprovada sem escritores.
3. Confirmar e registrar caminho absoluto e evidência ambiental.
4. Executar `inspect` e `verify` no arquivo identificado.
5. Criar backup em diretório seguro externo ao repositório, com nome novo.
6. Registrar saída, tamanho, timestamp e SHA-256; conferir o SHA com ferramenta independente.
7. Executar `verify` e `restore-test` sobre o backup.
8. Conferir tabelas, esquema, migrations, contagens e integridade.
9. Registrar plano de rollback e obter aprovação formal antes de qualquer migration futura.

### Checklist pré-migration

- [ ] Banco ativo identificado.
- [ ] Caminho absoluto confirmado.
- [ ] Responsável pelo banco identificado.
- [ ] Janela de manutenção aprovada.
- [ ] Backup realizado.
- [ ] SHA-256 registrado.
- [ ] `integrity_check` aprovado.
- [ ] `foreign_key_check` aprovado.
- [ ] Restore-test aprovado.
- [ ] Estrutura e contagens conferidas.
- [ ] Plano de rollback documentado.
- [ ] Aprovação formal para executar migration.

A ferramenta não identifica o banco ativo, não autoriza migrations e não comprova por si só a existência de backup operacional. O operador autorizado ainda precisa localizar o arquivo ativo e executar o procedimento com evidências. Esta rodada usa somente bancos sintéticos temporários e não acessa banco operacional.

## Cobertura automatizada

Os testes executam o CLI como processo real contra bancos em diretórios temporários exclusivos. Cobrem: origem inexistente nos quatro comandos; arquivo inválido/corrompido; integridade referencial inválida; tabelas ausentes; inspect/verify sem alteração observável; backup e hash; recusa de destino existente, origem igual e destino no repositório; concorrência na reserva; WAL com transação confirmada; equivalência lógica do restore-test; preservação do banco de origem e limpeza confinada à pasta do teste. A suíte também valida saída/códigos e continua incluindo os testes existentes.

## Limitações e pendências

Não há injeção portátil de falha física de disco no teste multiplataforma; testes não substituem ensaio de restauração operacional. O warning `CS8602` em `Application/AtualizarItem.cs` ocorre porque `ObterPorId` pode retornar nulo embora o fluxo o trate como não nulo. Alterar esse fluxo exige definir o comportamento comercial para item inexistente, por isso permanece documentado e visível. Nenhum warning é suprimido por esta fase.
