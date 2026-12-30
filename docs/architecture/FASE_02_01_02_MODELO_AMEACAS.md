# Modelo de ameaças

| Ameaça | Controle experimental | Risco residual |
|---|---|---|
| Troca de header e acesso a outro tenant | vínculo consultado por issuer e subject | endpoints comerciais ainda globais |
| Confusão de identidade Edge ou offline | esquema humano e validação JWT existentes | configuração do provedor deve ser revisada |
| Revogação após seleção | leitura por operação e negação sem fonte | operações já iniciadas podem terminar |
| Resposta atrasada no circuito | cancelamento e geração local | cancelamento não desfaz operações remotas |
| Vazamento em auditoria | ator pseudonimizado e tenant apenas após validação | auditoria experimental sem persistência definitiva |
| Manipulação da fonte | arquivo montado somente leitura na API | operador do laboratório controla o arquivo |

```mermaid
flowchart LR
    Browser[Seleção não confiável] --> API[Autenticação humana]
    API --> Policy[Política de tenant]
    Policy --> Store[Fonte controlada pelo servidor]
    Store --> Policy
    Policy --> Context[Contexto por requisição]
```

Nenhuma associação solicitada é registrada como autorizada antes da validação. Não há cache de autorização. O laboratório carece de persistência, gestão de concorrência e controles operacionais de produção.

