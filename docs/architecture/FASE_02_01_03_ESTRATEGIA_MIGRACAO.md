# Estratégia futura de migração

1. Inventariar tabelas, origens, contagens, valores e vínculos em cópia autorizada. Identificar registros órfãos e duplicidades.
2. Obter atribuição explícita de tenant, empresa e estabelecimento com evidência de origem. Colocar registros sem proprietário em quarentena.
3. Preservar IDs históricos e criar mapeamentos por origem e escopo. Reconciliar vendas, quantidades, pagamentos e totais financeiros.
4. Projetar conversão idempotente de chaves e respostas antigas, com política de retenção e revisão de conflitos.
5. Validar FKs, contagens, hashes e totais por proprietário. Testar backup e restauração em ambiente isolado.
6. Aprovar janela de manutenção, plano de retorno e critérios de interrupção. Só então autorizar execução separada.

Nenhuma migration comercial foi criada ou aplicada nesta fase. A prova usa criação de schema em bancos sintéticos exclusivos. Não atribuir dados a um tenant padrão automaticamente.
