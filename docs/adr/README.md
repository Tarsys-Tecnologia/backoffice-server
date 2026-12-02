# ADRs — Architecture Decision Records

Template: [0000-template.md](0000-template.md). Contexto completo das decisões: [visão e arquitetura](../produto/visao-e-arquitetura.md).

Status **Proposta** = decisão do Claude (ou do pacote de entrada), aceita por padrão até o Lucas contestar. Dentro de cada ADR, cada ponto está marcado **[Lucas]**, **[Proposta]** ou **[Builder]**.

## Decisões do Backoffice

| # | Decisão | Status |
|---|---|---|
| 0001 | [Monólito modular com os módulos Identidade e Gestao e banco próprio](0001-monolito-modular-identidade-e-gestao.md) | Aceita |
| 0002 | [Login único próprio com ASP.NET Core Identity + OpenIddict](0002-login-unico-com-identity-e-openiddict.md) | Aceita |
| 0003 | [Tela de login separada, no mesmo endereço do emissor, com OpenIddict em passthrough](0003-tela-de-login-separada-no-host-do-emissor.md) | Aceita |
| 0004 | [Token de 10 minutos validado pelos produtos e evento `AcessoRevogado`](0004-token-curto-e-evento-acesso-revogado.md) | Aceita |
| 0005 | [Login por código da empresa + usuário, com Pessoa separada de Acesso](0005-login-por-codigo-da-empresa-e-pessoa-separada-de-acesso.md) | Proposta |
| 0006 | [2FA por código no e-mail, obrigatório para cargos privilegiados](0006-2fa-por-codigo-no-email.md) | Aceita |
| 0007 | [Envio de e-mail por interface, com Gmail em desenvolvimento e Brevo em produção](0007-envio-de-email-por-interface.md) | Aceita |
| 0008 | [A empresa nasce no Backoffice, e o id dela é o `TenantId` dos produtos](0008-empresa-nasce-no-backoffice.md) | Proposta |
| 0009 | [Serviços chamam o Backoffice e uns aos outros com client credentials](0009-client-credentials-entre-servicos.md) | Proposta |
| 0010 | [Tempos de sessão e regras de segurança como parâmetros](0010-tempos-de-sessao-como-parametros.md) | Aceita |
| 0011 | [Modo suporte do staff com sessão de suporte e claim `act`](0011-modo-suporte-do-staff-com-claim-act.md) | Proposta |
| 0013 | [Ambiente de homologação (Staging) no Render, plano gratuito](0013-homologacao-no-render.md) | Aceita |
| 0014 | [Do ASP.NET Core Identity, só o hash e a validação de senha](0014-hash-do-identity-sem-usermanager.md) | Aceita (altera a 0002) |

## Decisões herdadas do Tarsys CRM

A documentação do CRM e do Bot ainda está incompleta e muda com frequência. **[Lucas, 26/11]** Por isso, as decisões herdadas não são copiadas: uma única ADR aponta para as do `crm-server` (CQRS com Controllers, dispatcher, outbox com webhook HMAC, Spec Kit, quality gates) e registra só o que o Backoffice faz a mais. Quando o CRM muda um desses padrões, o Backoffice segue; uma divergência precisa de ADR própria aqui.

| # | Decisão | Status |
|---|---|---|
| 0012 | [Segue os padrões técnicos e de processo do Tarsys CRM](0012-segue-os-padroes-do-crm.md) | Aceita |

## Pendências em outros repositórios

- **`crm-server`:** ADR nova "Login único pelo Backoffice", que substitui a ADR-0007 (JWT próprio com refresh em cookie). Ver [visão §12](../produto/visao-e-arquitetura.md).
- **`tarsysbot-server`:** registrar que usuários e staff vêm do token do Backoffice (feature 001).
