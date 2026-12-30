# SQLite Edge experimental

EdgeTenantFile abre somente arquivo absoluto existente, sem pooling, com foreign_keys habilitado. A tabela de identidade do arquivo deve conter exatamente o tenant da atribuição confiável. A abertura divergente falha. O teste cria dois arquivos exclusivos e valida abertura, FKs e rollback.

As FKs compostas impedem relacionamentos inconsistentes e a camada EF limita comandos e valida escrita. SQLite não oferece RLS equivalente à do SQL Server. Acesso direto ao arquivo ou comprometimento do host permite ler e alterar dados e a identidade do arquivo. Proteger o host e o arquivo e validar a atribuição a cada abertura. Criptografia, reprovisionamento e sincronização permanecem fora do escopo.

A identidade Edge deve ser obtida do registro e da atribuição validados. O contrato ITenantOperationScope não autentica dispositivos por si só. A API experimental usa apenas identidade humana.
