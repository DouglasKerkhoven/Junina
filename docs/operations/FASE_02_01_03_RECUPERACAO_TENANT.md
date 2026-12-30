# Recuperação seletiva em laboratório

SelectiveRecovery cria dois tenants sintéticos, gera backup SQL Server COPY_ONLY com CHECKSUM, altera A após o backup e restaura em banco de nome exclusivo. O teste compara hash determinístico dos registros de A e B, reconcilia A em transação na ordem das dependências e confirma que B permanece inalterado.

O laboratório substitui deliberadamente o conjunto de A pelo estado do backup e descarta as alterações posteriores de A. Em produção isso exigiria decisão explícita de conflito, tratamento de registros novos, exclusões e dependências, além de revisão financeira. A operação não é uma ferramenta de restauração de produção.

O backup fica no volume descartável do SQL Server. O banco restaurado é removido pelo teste e o volume exclusivo é removido pela rotina do laboratório. RPO corresponde ao instante do backup; RTO depende do volume e da infraestrutura. Não há metas de produção comprovadas.

## Resultado local observado

O teste real em SQL Server validou os hashes de A e B, a restauração de A e a preservação de B. Com dois tenants sintéticos, o backup levou 96 ms, a etapa de restauração e preparação levou 516 ms e a reconciliação levou 256 ms. O tempo total medido foi 936 ms. A etapa de restauração inclui alterações e inspeções intermediárias. O ponto recuperado é o snapshot do backup e as alterações posteriores de A foram descartadas deliberadamente. Esses tempos não constituem objetivos de produção.
