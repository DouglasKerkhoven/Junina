# Fase 1.1 — Serviço transacional de vendas

Branch: `feature/fase-00-baseline`. Commit base consultado antes da alteração: `63baadd19544a8d55485e239874c2c9a1ef1d9ec`. O estado do branch remoto foi verificado; esta sessão não tem checkout local, portanto não permite executar `git status` de uma working tree local. Nenhum commit foi feito em `main`.

## Implementação

- `RegistrarVendaCommand` recebe `FormaId` e lista de pares `ItemId` / `Quantidade`; não recebe preço nem total do cliente.
- O enum central `FormaPagamento` define 1 Dinheiro, 2 Pix, 3 Débito e 4 Crédito. Valor omitido (0), negativo ou fora do enum retorna 400.
- `RegistrarVendaService` valida lista, IDs, quantidades e duplicidades; lê os preços do banco; inicia transação EF Core/SQLite; atualiza cada estoque com condição `Quantidade >= solicitada`; confere uma linha afetada; adiciona as linhas de venda com o preço × quantidade no momento; chama um único `SaveChangesAsync` para vendas e confirma a transação.
- Qualquer falha lança erro controlado e desfaz a transação. Falha de concorrência/SQLite ocupado é reportada como HTTP 409. Falta de item retorna 404; entrada inválida retorna 400.
- Endpoint novo: `POST /api/vendas`, resposta 200 com as linhas criadas.
- Compatibilidade temporária: `PATCH /api/item/baixa` continua disponível, mas delega ao mesmo serviço e rejeita FormaId inválido; não há lógica de venda duplicada.
- Uma cesta com ItemId repetido é rejeitada (400); o cliente deve consolidar a quantidade numa única linha.
- Não foram alteradas entidades, tabela, migrations ou dados. O total gravado preserva o valor praticado, mesmo se `Item.Valor` mudar depois.

## Testes

Os seis testes de caracterização foram mantidos. Foram adicionados casos que verificam persistência em SQLite, venda individual e cesta, pagamento inválido/omitido, quantidade inválida, falta de estoque, item ausente, duplicidades, atomicidade/rollback, ausência de gravação parcial, valor calculado no backend, FormaId persistido e concorrência com dois contextos SQLite em banco temporário. Nenhum teste usa `itens.db`.

Resultado real: GitHub Actions run [51361748862](https://github.com/DouglasKerkhoven/Junina/actions/runs/51361748862), commit `1bb9a7bdd88f5d978b0bbc1985018062ffa91097`, concluiu restore e build Release com sucesso e executou **20 testes: 20 aprovados, 0 falhos e 0 ignorados**. O build registra um warning CS8602 preexistente em `Application/AtualizarItem.cs:27`; os warnings dos novos testes foram corrigidos. Uma execução intermediária falhou por falta do using de Application em `Program.cs`; o erro foi corrigido e a execução final acima passou. A execução anterior à Fase 1.1 tinha 6/6 testes aprovados; isso não foi contabilizado como resultado dos novos testes.

## Compatibilidade de telas

O frontend não foi alterado. A tela de cesta ainda envia baixas individuais. A tela de baixa individual envia atualmente `FormaId = 0` e, por isso, recebe HTTP 400; isso é a rejeição esperada até a Fase 1.2. As telas devem migrar para o endpoint `POST /api/vendas`. Esta fase não alterou nem escondeu erros HTTP no frontend.

## Concorrência SQLite

A proteção principal não depende apenas de leitura prévia: cada redução usa `UPDATE ... WHERE Quantidade >= quantidade solicitada` pelo EF Core e verifica linhas afetadas dentro da transação. SQLite serializa escritores; bloqueios `busy/locked` são traduzidos a conflito 409. O teste concorrente usa duas conexões/contextos e arquivo temporário isolado. Isso valida o comportamento no provider SQLite, mas não equivale a teste de carga em produção.

## Próximas etapas e riscos conhecidos

- Idempotência não está implementada nem garantida. A Fase 1.3 deve definir e persistir identificador único da operação para suportar retries sem duplicar vendas.
- A exclusão atual de Item permanece. A FK requerida de Venda pode usar cascata por convenção do EF; a exclusão do item pode remover o histórico de venda. A próxima etapa deve impedir exclusão física de itens com vendas e adotar estratégia de arquivamento/retenção.
- O frontend pode receber 400 na tela individual até sua adaptação na Fase 1.2.
- A API continua sem autenticação/autorização efetivas conforme auditoria da Fase 0.2. O endpoint novo não deve ser exposto publicamente sem contenção de infraestrutura; esta implementação não altera rede/deploy.
