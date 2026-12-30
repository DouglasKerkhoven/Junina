# Homologação

O workflow tenant-persistence restaura e compila o projeto de testes, executa SQLite e SQL Server reais e publica métricas agregadas. Os workflows existentes preservam validações de segurança e migrations comerciais apenas como script. O SHA do frontend permanece fixado na baseline aprovada.

Os testes SQL criam bancos e logins de nomes aleatórios na instância descartável. SQL_LAB_ADMIN é configurado somente pelo script. A aplicação usa login separado sem permissão administrativa. Testes SQL ficam explicitamente ignorados na suíte comum quando a instância não está configurada. O workflow dedicado exige o laboratório SQL.

A suíte de navegador anterior mantém instrumentação de timeout. Revisar os logs sanitizados se houver reincidência. Não habilitar deploy, migration comercial ou acesso a bancos operacionais.
