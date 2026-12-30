# Modelo de ameaças

| Ameaça | Controle | Limite |
|---|---|---|
| Header ou corpo adulterado | Tenant revalidado e corpo estrito; propriedade lida do banco | O cliente pode selecionar qualquer ID, sujeito à validação |
| Acesso a empresa irmã | Comparação com ancestrais reais e FKs compostas | SQL arbitrário com credencial comprometida permanece fora da fronteira da RLS |
| Token Edge ou sessão offline | Esquema humano, audiência e cliente validados | Integração futura exige atribuição e grants assinados próprios |
| Fonte indisponível ou revogada | Releitura sem cache positivo | Uma revogação após a última verificação pode ocorrer antes do commit |
| Resposta atrasada no circuito | Cancelamento e geração por componente | A UI pode ficar desatualizada até revalidação |
| Auditoria adulterada | Catálogo existente e pseudonimização | Gravação volátil e não transacional |

A fonte JSON é um arquivo de laboratório controlado pelo servidor. Seu acesso e integridade dependem da proteção do host. A administração definitiva de concessões e a persistência transacional da auditoria estão pendentes.
