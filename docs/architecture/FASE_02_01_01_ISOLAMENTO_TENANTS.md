# Fronteiras de isolamento propostas

## Contexto confiável

A API valida JWT humano e obtém issuer e subject. O cliente pode solicitar um tenant por rota ou header. O servidor resolve o vínculo ativo em fonte persistente confiável e verifica estado do tenant. Sem vínculo, contexto ausente ou falha do resolvedor, negar. O contexto é imutável por operação e inclui identidade, tenant, escopo solicitado, versão de autorização e correlação. A seleção não concede acesso.

```mermaid
sequenceDiagram
    participant F as Blazor
    participant A as API
    participant M as Vínculos
    participant P as Política
    participant R as Repositório
    F->>A: Bearer e tenant solicitado
    A->>A: Validar token e identidade
    A->>M: Resolver vínculo ativo
    M-->>A: Vínculo e versão
    A->>P: Autorizar ação e recurso
    P->>R: Consultar recurso com tenant
    R-->>P: Recurso pertencente ao escopo
    P-->>A: Permitir ou negar
    A-->>F: Resultado sem dados de outros tenants
```

A autorização do recurso verifica também empresa, estabelecimento, evento e caixa quando aplicáveis. Concessões explícitas podem cobrir descendentes somente por regra declarada. Respostas a recursos de outro tenant usam 404 para evitar enumeração. A falta de autenticação produz 401 e falta de concessão válida produz 403.

## Persistência

Toda tabela de cliente tem TenantId obrigatório. Chaves alternativas únicas incluem TenantId e IDs de referência. FKs compostas impedem relações cruzadas. Estabelecimento referencia a empresa do mesmo tenant. A venda referencia estabelecimento, caixa, produto e sessão consistentes. Restrições de unicidade incluem escopo, por exemplo TenantId, CompanyId e SKU. Uma FK opcional de evento precisa validar o estabelecimento correspondente.

Filtros globais do EF Core são proteção adicional de leitura. Não confiar exclusivamente neles. IgnoreQueryFilters, SQL direto e acessos administrativos exigem revisão explícita. SaveChanges valida inserções e alterações de propriedade. ExecuteUpdate e ExecuteDelete exigem predicados de tenant e inspeção das linhas afetadas. SQL bruto exige parâmetros e escopo. Não permitir alteração de TenantId em registros existentes. FKs e constraints protegem contra relações indevidas. RLS pode adicionar proteção no SQL Server com política de filtro e bloqueio validada.

Contexto de sessão no SQL Server deve ser definido e verificado em cada abertura de conexão. Testar pooling, reutilização, erros e limpeza. Ausência de contexto deve negar. Evitar compartilhar DbContext entre usuários e operações Blazor. Usar contexto por operação, com fábrica adequadamente escopada.

## Superfícies adicionais

| Superfície | Controle proposto |
|---|---|
| Cache | Chave inclui tenant, escopo, identidade ou versão de concessão quando necessário |
| Blazor e SignalR | Circuito por usuário; revalidar ao trocar tenant e antes de cada operação; grupos por escopo autorizado |
| Relatórios e exportações | Filtrar antes de agregar; autorizar download e expirar links; arquivos segregados |
| Jobs e filas | Mensagem contém tenant autenticado na origem, correlação e operação; consumidor revalida estado e propriedade |
| Auditoria | Tenant derivado do servidor, acesso segregado; administração da plataforma em trilha própria |
| Edge | Identidade técnica valida registro e atribuição vigente; concessão assinada vincula tenant, dispositivo e escopo |
| Sincronização futura | Lote vinculado a tenant e atribuição; rejeitar destino divergente, replay e versão revogada |
| Arquivos | Caminhos e metadados por tenant; autorizar leitura e escrita no servidor, com validação de proprietário |
| Idempotência | Tenant, identidade, operação e chave únicos; hash canônico inclui escopo e conteúdo |

## Edge

Um dispositivo pode atender vários caixas ou eventos somente com atribuições explícitas e limites aprovados. A proposta inicial permite um tenant por dispositivo durante uma atribuição e múltiplos caixas autorizados do mesmo estabelecimento. Separar armazenamento por tenant e escopo de atribuição. Transferência exige revogação, reconciliação das pendências, encerramento da atribuição e reprovisionamento. Nunca reaproveitar dados locais de outro tenant. Revogação desconhecida durante desconexão permanece risco. Não habilitar vendas offline nesta fase.

## Auditoria

Registrar ator validado, tenant e escopo, recurso, resultado e correlação gerada pelo servidor. Separar eventos administrativos de plataforma. Propor outbox na mesma transação comercial e entrega idempotente, checkpoints autenticados externos e retenção por finalidade. A cadeia atual em memória não garante durabilidade ou imutabilidade.

## Referências técnicas

- [EF Core e multitenancy](https://learn.microsoft.com/ef/core/miscellaneous/multitenancy)
- [Filtros globais do EF Core](https://learn.microsoft.com/ef/core/querying/filters)
- [ExecuteUpdate e ExecuteDelete](https://learn.microsoft.com/ef/core/saving/execute-insert-update-delete)
- [Row-Level Security no SQL Server](https://learn.microsoft.com/sql/relational-databases/security/row-level-security)

