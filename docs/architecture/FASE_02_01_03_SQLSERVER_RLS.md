# SQL Server e RLS

O laboratório usa SQL Server 2022 Developer em Linux com imagem fixada por digest. O provisionador cria banco e login exclusivos, schema lab, função com SCHEMABINDING e política em tenantsec. A aplicação recebe somente SELECT, INSERT, UPDATE e DELETE no schema lab. O login não é db_owner ou sysadmin e não pode alterar a política.

A política aplica FILTER e BLOCK AFTER INSERT e AFTER UPDATE a todas as tabelas do laboratório. Sem SESSION_CONTEXT a função não retorna linhas. UPDATE e DELETE de linhas invisíveis afetam zero linhas. A conexão configurada com read_only impede alteração da chave nessa sessão.

```mermaid
sequenceDiagram
    participant C as DbContext
    participant I as Interceptor
    participant S as SQL Server
    C->>I: abrir conexão
    I->>S: set_session_context read_only
    I->>S: verificar valor
    I-->>C: liberar comandos
    C->>S: consulta com filtro EF e RLS
```

Pooling e MARS ficam desabilitados na configuração suportada. Cada abertura configura e verifica a sessão. Uma falha fecha a conexão e impede a operação. O teste de pool separado observa reutilização física e reset do driver, sem habilitar pooling na aplicação.

## Fronteira de confiança

Uma credencial capaz de abrir conexão e executar SQL arbitrário pode escolher outro tenant antes de fixar a sessão. O teste demonstra esse limite. RLS protege contra erros de consulta sob sessão corretamente configurada e contra alteração da política por login de aplicação. Ela não protege contra comprometimento total da credencial. Restringir acesso à rede, separar identidades, proteger segredos e avaliar procedimentos assinados ou credenciais segregadas antes de produção.

O SQL do laboratório é executado apenas pelo provisionador de testes. A API não cria bancos nem aplica migrations.
