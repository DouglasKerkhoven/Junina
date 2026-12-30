# Fase 2.0 — Plano de segurança e identidade

## Estado e limites

A Fase 1.11 formaliza diretrizes aprovadas pelo produto. Este plano propõe a sequência de implementação. Nenhuma subfase foi iniciada. A execução exige autorização explícita, definição do provedor e avaliação dos consumidores existentes.

A API atual usa `UseAuthorization` sem configuração efetiva de autenticação e sem políticas aplicadas aos controllers. Tratar a API como desprotegida. A infraestrutura deve avaliar contenção de rede com os responsáveis e os consumidores antes de restringir acesso. Não há evidência do ambiente implantado nesta fase.

## Sequência e dependências

| Subfase | Entregas propostas | Dependências e condições de aceite |
|---|---|---|
| 2.0.1 — Fundação de autenticação | Avaliar provedores, integrar OIDC/OAuth 2.0, validar access tokens, configurar acesso autenticado por padrão e testes locais. | Aprovação do provedor e do escopo de transição. Rejeitar tokens inválidos e identificar consumidores afetados. Plano detalhado no [documento da subfase](FASE_02_01_PLANO_IMPLEMENTACAO.md). |
| 2.0.2 — Autorização e permissões | Policies, roles e permissions, contexto do usuário, contratos de escopo e proteção de endpoints. | Depende de identidade validada. O domínio multi-tenant ainda não existe. Definir contratos e negar por padrão. Liberar dados por tenant somente após memberships, relações e testes de isolamento na fase de domínio. |
| 2.0.3 — Identidade Edge | Registro, ativação, identidade individual, credenciais rotacionáveis, revogação e escopo do dispositivo. | Depende de identidade e modelo de estabelecimento/evento. Se o domínio e o registro Edge ainda não existirem, executar a parte operacional após a fase Edge. Testar dispositivo revogado e credencial antiga. |
| 2.0.4 — Segurança offline | Concessões assinadas com validade limitada, autenticação local, expiração, reconexão e tratamento de relógio. | Depende de Edge, autoridade de emissão, políticas de tolerância e licenciamento aprovadas. Revogação não chega imediatamente a um Edge desconectado. Testar relógio alterado e expiração. |
| 2.0.5 — Auditoria | Eventos de autenticação, falhas de autorização, alterações de permissões e acesso de suporte. | Instrumentar desde 2.0.1. Completar após definição de identidade e domínio. Validar acesso aos logs, minimização e integridade. |
| 2.0.6 — Homologação | Testes de integração e negativos, revisão de configuração, evidências de isolamento e documentação operacional. | Depende das subfases e dos controles de domínio/Edge aplicáveis. Exposição pública exige revisão de segurança e aceite operacional explícitos. |

## Posicionamento no roadmap

A autenticação pode avançar com emissores de teste locais e contratos estáveis. A autorização por tenant exige que a API resolva memberships e escopo de recursos a partir de dados confiáveis. Não atribuir tenant padrão a todos os usuários para contornar a ausência do domínio. Até existir esse controle, manter as operações restritas ao ambiente de teste ou a uma política de transição formalmente aprovada.

A identidade de dispositivo depende do registro e propriedade do Edge. A concessão offline depende de política de expiração, revogação, continuidade e licença. Planejar as interfaces agora e executar os controles que dependem de infraestrutura somente quando houver dados e fluxos reais para validar.

## Controles e evidências

- Validar assinatura, emissor, audiência e expiração de access tokens, além de rotação de chaves e falha segura quando a validação não for possível.
- Negar acesso por padrão. Inventariar exceções públicas necessárias e revisar cada uma.
- Usar MFA para administradores no provedor escolhido. Manter segredos fora do código e dos logs.
- Separar permissões de usuários e dispositivos. Acesso de suporte deve ter escopo, prazo e auditoria.
- Definir testes negativos de acesso cruzado para endpoints, relatórios, tarefas e sincronização quando o domínio existir.
- Registrar evidências de testes e revisão de configuração sem armazenar tokens ou dados pessoais desnecessários.

## Critérios de exposição pública

Antes de exposição pública, exigir autenticação efetiva, autorização por escopo, isolamento validado, gestão de segredos, monitoramento, resposta a incidentes e validação dos consumidores. As exceções públicas precisam de justificativa e revisão. A segurança offline exige aceite próprio. A aprovação desta documentação não libera exposição nem implantação.
