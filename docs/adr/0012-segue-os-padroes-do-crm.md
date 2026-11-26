# ADR-0012: Segue os padrões técnicos e de processo do Tarsys CRM

## Status
Aceita

## Data
2026-11-26

## Contexto
O Backoffice segue o padrão técnico do Tarsys CRM **[Lucas]** ([visão §3](../produto/visao-e-arquitetura.md)). A documentação do CRM ainda está incompleta e muda com frequência **[Lucas, 26/11]**. Copiar cada ADR de lá criaria cópias desatualizadas, então o Backoffice aponta para as de lá. **[Lucas, 26/11]**

## Decisão
O Backoffice adota as ADRs abaixo do repositório `crm-server` (pasta `Tarsys CRM/crm-server/docs/adr/` no workspace), **na versão vigente lá**:

| ADR do CRM | Assunto |
|---|---|
| [ADR-0004](<../../../../Tarsys CRM/crm-server/docs/adr/0004-controllers-com-cqrs.md>) | Controllers com CQRS em vez de Minimal APIs |
| [ADR-0005](<../../../../Tarsys CRM/crm-server/docs/adr/0005-dispatcher-cqrs-proprio.md>) | Dispatcher CQRS próprio em vez de MediatR (Proposta no CRM) |
| [ADR-0006](<../../../../Tarsys CRM/crm-server/docs/adr/0006-outbox-com-webhook-hmac.md>) | Outbox com entrega por webhook assinado (HMAC) |
| [ADR-0010](<../../../../Tarsys CRM/crm-server/docs/adr/0010-spec-kit-como-fluxo-de-desenvolvimento.md>) | GitHub Spec Kit como fluxo oficial por feature |
| [ADR-0011](<../../../../Tarsys CRM/crm-server/docs/adr/0011-quality-gates-e-revisao-por-agentes.md>) | Quality gates G1–G7 com revisão por agentes e humana |

Onde o Backoffice precisa de algo diferente ou a mais, vale o que está aqui:
- **Endpoints OIDC (`/connect/*`):** seguem o modelo do OpenIddict (passthrough em controllers). As regras deles (quem entra em qual produto, quais claims saem) ficam em handlers testáveis. **[Proposta]**
- **Dispatcher:** o código é copiado do CRM, não compartilhado por pacote NuGet interno, até existir motivo para uma biblioteca comum. **[Proposta]**
- **Outbox:** fica no schema `comum`. Os destinos ficam em `gestao.DestinoWebhook` (um por produto no MVP), com o segredo como referência a um secret de ambiente. **[Proposta]**
- **Revisão:** todo PR que toca o módulo Identidade tem revisão humana com checklist de segurança (Art. XI). **[Proposta]**

Quando o CRM muda um desses padrões, o Backoffice segue a mudança automaticamente. Se a mudança não servir ao Backoffice, a divergência precisa de uma ADR própria aqui.

## Alternativas consideradas
- **Copiar cada ADR do CRM para cá:** o repositório fica completo sozinho, mas as cópias ficam desatualizadas enquanto o CRM muda.

## Consequências
- (+) Uma só fonte para cada decisão compartilhada, sem cópias desatualizadas.
- (−) Quem trabalha no Backoffice precisa do `crm-server` ao lado para ler essas decisões.
- (−) Uma mudança numa dessas ADRs do CRM vale aqui automaticamente, por isso precisa ser conferida contra o Backoffice no PR do CRM.
- (−) Os links são caminhos relativos entre os dois repositórios no workspace (`Tarsys Tecnologia/`) e só funcionam com o `crm-server` clonado ao lado.

## Artigos da constituição relacionados
Art. V, VII, IX, X, XII
