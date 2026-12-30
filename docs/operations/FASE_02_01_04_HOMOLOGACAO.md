# Homologação da autorização granular

O workflow OIDC homologation provisiona identidades Keycloak, vínculos e concessões sintéticas. A API cria um arquivo SQLite temporário exclusivo no container. O workflow de persistência executa os testes de autorização contra SQL Server descartável com JWT de teste assinado. O frontend fixado é validado no workflow dedicado.

Executar granular_tests.py somente no laboratório preparado por prepare.py e configure_grants.py. O script altera temporariamente apenas a fixture de autorização do laboratório e a restaura em finally. A validação de escrita reabre a fonte antes do commit. A revogação posterior à última leitura ainda pode ocorrer antes da confirmação.

## Infraestrutura

O upload inclui explicitamente arquivos JSON sanitizados de .work, com include-hidden-files habilitado. validate_evidence.py exige todos os arquivos obrigatórios, valida formatos e procura padrões de segredos antes do upload. A limpeza ocorre depois da publicação. Em falha com evidências incompletas, o passo de validação falha e o upload é omitido.

A instrumentação de diagnóstico do seletor permanece restrita ao build descartável. A coalescência de consultas de vínculo simultâneas evita cancelar a consulta inicial por navegação. A causa histórica dos timeouts ainda exige observação em execuções reais.
