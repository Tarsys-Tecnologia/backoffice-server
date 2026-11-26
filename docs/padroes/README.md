# Padrões de código

O Backoffice segue os padrões do Tarsys CRM **por link, sem cópia** ([ADR-0012](../adr/0012-segue-os-padroes-do-crm.md)). [Lucas, 26/11]

| Padrão | Onde está |
|---|---|
| CQRS e controllers | [`crm-server/docs/padroes/cqrs-e-controllers.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/cqrs-e-controllers.md>) |
| Estrutura de pastas | [`crm-server/docs/padroes/estrutura-de-pastas.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/estrutura-de-pastas.md>) |
| Migrações | [`crm-server/docs/padroes/migracoes.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/migracoes.md>) |
| Multi-tenancy | [`crm-server/docs/padroes/multi-tenancy.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/multi-tenancy.md>) |
| Testes | [`crm-server/docs/padroes/testes.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/testes.md>) |

## O que o Backoffice faz diferente

Só o que muda em relação ao CRM. A feature 001 (fundação) completa esta lista.

- **Módulos:** dois módulos de negócio, `Identidade` e `Gestao`, mais `Comum` (auditoria e outbox), cada um com seu schema e seu contexto de banco, sem FK entre schemas ([ADR-0001](../adr/0001-monolito-modular-identidade-e-gestao.md)). As pastas de feature ficam dentro do módulo: `<Projeto>/<Modulo>/Features/<Recurso>/<CasoDeUso>/`. Nomes exatos: **[Spec 001]**.
- **Tenant:** no Backoffice o tenant é a `Empresa` (`EmpresaId`), lida só da claim `tenant_id`. A API do staff é administrativa (`[AdministrativeAccess]`), sem filtro por empresa, e toda ação é auditada (Art. II).
- **Endpoints OIDC:** os controllers de `/connect/*` seguem o modelo do OpenIddict (passthrough). A regra (quem entra em qual produto, quais claims saem) fica em handlers testáveis, como em qualquer outro caso de uso (ADR-0012).
- **Fluxos para o front:** todo endpoint usado por um front tem o fluxo em [`docs/front/`](../front/README.md), no mesmo PR (Art. VII).
