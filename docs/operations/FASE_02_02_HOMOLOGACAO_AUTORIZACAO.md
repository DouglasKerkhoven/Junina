# Fase 2.0.2 — Homologação de autorização

## Ambiente e execução

O workflow OIDC homologation reutiliza Keycloak 26.6.4, HTTPS com certificados temporários, SQLite sintético e recursos Docker descartáveis. O frontend é fixado por commit. Os sujeitos fictícios recebem concessões explícitas da configuração da API. O quarto usuário não recebe concessões.

Executar os workflows CI dos dois repositórios e OIDC homologation no backend. A homologação executa smoke de login, navegador, autorização com tokens reais, OIDC e auditoria de logs. O passo final remove os recursos descartáveis. Os resultados sanitizados são enviados como artefato do workflow.

## Cenários

Validar leitura, cadastro, alteração, desativação, venda, rota legada, relatórios, acesso direto, identidade sem concessão e tentativa de replay por outro sujeito. Verificar estoque e histórico após recusas. O cenário de revogação recria somente a API descartável com uma concessão temporariamente removida e verifica a recuperação com a mesma chave após restauração da concessão.

## Evidências

Os resultados e links de execução devem ser consultados nos workflows do commit final. A aprovação depende de CI e homologação concluídos com sucesso. Nenhum banco operacional participa desta execução.
