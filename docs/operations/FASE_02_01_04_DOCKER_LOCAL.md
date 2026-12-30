# Docker local

Criar um projeto Compose exclusivo com os scripts de homologação existentes. O provisionamento gera credenciais temporárias e arquivos em .work. Não reutilizar projetos ou volumes existentes. O SQL Server do workflow de persistência usa container e volume descartáveis exclusivos.

A configuração AuthorizationLab:Enabled exige Homologation e TenantLab habilitado. AuthorizationLab:SeedDatabase cria somente um arquivo novo em diretório temporário com nome aleatório. O arquivo de concessões é montado somente para leitura. A execução integrada usa SQLite e Keycloak reais. A suíte SQL usa identidade de aplicação limitada e RLS.

Não habilitar esses recursos em produção. Não aplicar migrations comerciais. A limpeza do Compose remove apenas os recursos identificados pelo nome exclusivo do projeto.
