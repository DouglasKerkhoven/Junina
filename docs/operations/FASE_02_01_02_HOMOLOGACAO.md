# Homologação de tenant

O workflow OIDC homologation prepara um Keycloak descartável e sujeitos reais. prepare.py cria o ambiente isolado e configure_grants.py provisiona vínculos sintéticos a partir dos subjects obtidos no servidor. O arquivo .work/tenant/memberships.json é montado somente leitura na API.

| Usuário | Vínculo esperado |
|---|---|
| a | operador A |
| b | operador B |
| c | administrador A |
| d | A e B |
| e | nenhum |
| f | suspenso |
| g | revogado |
| h | tenant suspenso |

A suíte tenant_tests.py realiza login OIDC real, valida seleções permitidas e negadas, concorrência, versão, revogação e falha da fonte. O teste de navegador verifica seleção e aviso de dados globais. Alterações de fixture são feitas apenas pelo processo do laboratório com substituição atômica e restauração em finally.

Os resultados sanitizados ficam nos artefatos do workflow. As suítes anteriores permanecem obrigatórias. A limpeza remove apenas recursos descartáveis identificados pelo projeto de homologação. O aceite manual permanece pendente.

