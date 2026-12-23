# Fase 1.3 — Idempotência de vendas

## Estado

A implementação permanece na branch `feature/fase-00-baseline`. A API e o serviço de vendas suportam idempotência. Esta correção não altera código ou schema do backend. Não houve deploy nem aplicação de migration em banco de produção.

## Contrato da API

O POST `/api/vendas` recebe a chave UUID no header `Idempotency-Key`. A chave não faz parte do JSON. O backend calcula hash do conteúdo normalizado (itens ordenados por ItemId), registra a tentativa, baixa estoque e grava vendas na mesma transação SQLite. Repetir chave e conteúdo retorna o status e o corpo originalmente persistidos. Reutilizar chave com conteúdo diferente responde conflito. Falhas de bloqueio sem resultado conhecido retornam indisponibilidade para permitir reenvio seguro.

GETs e relatórios existentes permanecem. O endpoint legado de baixa individual não recebe esse contrato nesta mudança; consumidores desse endpoint continuam fora do fluxo de idempotência.

## Persistência e migration

A migration aditiva `20261223170000_AddIdempotencyRecords` cria `IdempotencyRecords` e índice único sobre `IdempotencyKey`. O rollback dessa migration remove somente a tabela nova. Nenhum banco real foi aberto ou alterado. A aplicação não deve executar a migration automaticamente em produção: confirmar backup restaurável, aplicar em ambiente de homologação, validar consultas e somente então planejar janela operacional. Não remover migrations existentes.

## Cliente

O cliente envia UUID estável por tentativa e deve persistir a chave e o snapshot imutável do corpo antes do POST. Em timeout ou erro de rede, conserva ambos e reenvia exatamente a mesma tentativa. Respostas 400, 404 e 409 são tratadas como rejeição definitiva; outros erros HTTP e problemas de transporte são incertos. A cesta só é limpa após confirmação HTTP de sucesso. O estado em sessionStorage é limitado à sessão e ao navegador; não fornece sincronização entre dispositivos nem armazenamento durável após limpeza dos dados do site.

## Validação

A migration foi exercitada em SQLite isolado por teste automatizado, sem tocar `itens.db`. Backend CI run 44 concluiu restore, build Release e todos os testes com sucesso: [workflow 44](https://github.com/DouglasKerkhoven/Junina/actions/runs/51385308295). Frontend CI run 33 também concluiu restore, build Release e 8 testes com sucesso: [workflow 33](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/51386117112). Na correção final do frontend, o botão da venda individual passou a permitir reenvio quando há tentativa recuperável; as novas execuções dos pipelines após essa correção devem ser acompanhadas separadamente.

## Limitações de armazenamento

A chave e o snapshot da requisição ficam no `sessionStorage`, limitado à sessão/aba e ao navegador. O estado não sincroniza dispositivos e pode ser removido ao limpar os dados do site ou encerrar a sessão. Não é uma fila offline durável.

## Operação e riscos

- Antes de disponibilizar o POST idempotente em produção, realizar backup verificado e aplicar a migration de forma controlada.
- Monitorar respostas 503/indisponibilidade e orientar operadores a reenviarem a tentativa original.
- Não limpar ou recriar uma tentativa com resultado incerto.
- O endpoint legado `PATCH /api/item/baixa` não foi tornado idempotente.
- Não há autenticação ou isolamento multiempresa estabelecido por esta fase.
