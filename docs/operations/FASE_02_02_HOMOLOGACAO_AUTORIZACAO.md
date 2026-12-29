# Fase 2.0.2 — Homologação de autorização

## Evidências

O commit [fe09409](https://github.com/DouglasKerkhoven/Junina/commit/fe09409412502af103ae687be79c522555cc0fde) concluiu a [homologação OIDC](https://github.com/DouglasKerkhoven/Junina/actions/runs/52554252166) com sucesso. O [CI backend](https://github.com/DouglasKerkhoven/Junina/actions/runs/52554252420) aprovou 92 testes. O frontend fixado em [835cd53](https://github.com/DouglasKerkhoven/Junina_Front/commit/835cd533fc7fd28578564f7e62374ce64bd5ee41) aprovou 48 testes no [CI frontend](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/52532685610).

| Verificação | Aprovados | Falhos | Não executados |
|---|---:|---:|---:|
| Smoke de login | 2 | 0 | 0 |
| Autorização com tokens reais | 11 | 0 | 0 |
| Navegador | 15 | 0 | 0 |
| OIDC e API | 15 | 0 | 0 |
| Categorias de auditoria de logs | 4 | 0 | 0 |

O workflow confirmou limpeza do projeto Compose e do diretório temporário. O CI backend executou restore, build Release, testes, listagem de migrations com `--no-connect` e geração e validação do script SQL. Nenhuma migration foi aplicada. O SHA acima identifica a versão funcional homologada. O commit de documentação posterior repete a validação.

## Cenários e ambiente

Keycloak 26.6.4, HTTPS com CA temporária, usuários fictícios e SQLite sintético em volume isolado. O operador, supervisor e administrador receberam concessões da API. Um quarto usuário ficou sem concessões. Foram verificados login, catálogo efetivo, leitura, cadastro, alteração, desativação, vendas, baixa legada, relatórios, negação sem efeitos, replay entre identidades, revogação e recuperação da mesma chave.

O navegador verificou menus, URL direta, sessões simultâneas, troca de operador, recuperação de tentativa e falhas de serviços. O OIDC verificou assinatura, emissor, audiência, expiração, rotação de chaves e indisponibilidade do provedor. Os logs foram auditados para JWT, códigos de autorização, chaves privadas e segredos gerados. Os resultados sanitizados ficam nos artefatos dos workflows.

## Problemas e correções

A ausência do mapper de `sub` nos access tokens impedia a resolução de identidade. O ambiente de homologação passou a incluir o mapper oficial. A preparação provisiona as concessões pelos sujeitos reais do provedor. O teste de rotação renova o token de curta duração durante a espera de atualização das chaves. Uma asserção frontend passou a aceitar a exceção específica de sessão expirada.

## Limitações

O resolvedor de configuração é exclusivo de desenvolvimento e homologação. Não há persistência definitiva de memberships nem isolamento multiempresa. A API deve permanecer restrita. Tentativas idempotentes antigas sem vínculo de identidade exigem reconciliação manual. Não houve acesso a produção, execução de migrations ou deploy.
