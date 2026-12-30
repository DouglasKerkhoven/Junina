# Checklist de aceite da Fase 2.0.6

## Evidência automatizada

- [ ] Conferir SHAs de backend e frontend no workflow final.
- [ ] Conferir restore, build Release e testes de ambos os repositórios.
- [ ] Conferir gate NuGet, auditoria Python e scanner de segredos.
- [ ] Conferir OIDC, autorização, Edge, Playwright, smoke, offline e auditoria integrada.
- [ ] Conferir reinício do Edge desconectado e perda de sessão e confiança.
- [ ] Conferir limpeza do projeto descartável e ausência de etapas ignoradas.
- [ ] Revisar artefatos sanitizados e inventário de componentes.

## Aceite manual pelo responsável

- [ ] Revisar código, matriz de rastreabilidade e riscos residuais.
- [ ] Reproduzir o laboratório isolado no ambiente autorizado, se necessário.
- [ ] Confirmar os bloqueadores de produção e responsáveis pelos tratamentos.
- [ ] Registrar decisão explícita de aceite técnico e autorização separada para o próximo ciclo.

O CI não comprova aceite manual, operação de 72 horas reais ou prontidão de produção. Não executar deploy, migrations operacionais ou vendas offline reais nesta fase.
