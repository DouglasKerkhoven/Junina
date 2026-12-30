# Inventário da persistência atual

O snapshot de JuninaDbContext contém três entidades persistidas. Os nomes abaixo correspondem às tabelas SQLite existentes no modelo, sem acesso ao banco operacional.

| Entidade | Chaves, índices e constraints | Propriedade futura e migração |
|---|---|---|
| Item / Itens | PK Id inteiro, Ativo obrigatório com default true, demais campos Descricao, Valor e Quantidade | Catálogo por empresa, estoque por estabelecimento. Identificar origem e separar quantidade antes de migrar. Risco alto de mistura de catálogo. |
| Venda | PK Id inteiro, FK ItemId para Itens com Restrict, índice ItemId, data, quantidade, valor e FormaId | Tenant, empresa e estabelecimento explícitos. Preservar cada linha histórica e seu ID com mapeamento de origem. Risco alto de atribuição incorreta. |
| IdempotencyRecord / IdempotencyRecords | PK Id inteiro, índice único global IdempotencyKey, hash obrigatório até 64 caracteres, resposta obrigatória | Registro dependente do escopo de operação. Preservar chaves e respostas conforme política de retenção. Risco de replay cruzado. |

FormaPagamento é enum e FormaId é inteiro sem FK para tabela de formas. Estoque é classe de domínio não mapeada pelo DbContext. A quantidade atual está em Item. Não existem tabelas independentes de itens de venda, pagamentos, empresa, estabelecimento ou evento no modelo comercial. Os relatórios consultam Venda com Item via repositório e agregam dados globais. Não há filtro global de tenant.

O futuro catálogo requer identificação por empresa e o estoque requer estabelecimento. Forma de pagamento pode permanecer catálogo global sujeito a regras fiscais futuras. Auditoria, identidade e vínculos experimentais atuais têm armazenamento próprio ou volátil e não são tabelas do contexto comercial.

## Dependências

Item é referenciado por Venda com exclusão restrita. O índice único de idempotência atual tem escopo global. Não se deve atribuir automaticamente os registros existentes a um tenant. Inventariar origem e obter confirmação do proprietário antes de qualquer conversão.
